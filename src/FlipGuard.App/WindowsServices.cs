using System.Diagnostics;
using FlipGuard.App.Localization;
using FlipGuard.App.Logs;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;
using FlipGuard.Windows.Capture;
using FlipGuard.Windows.Desktop;
using FlipGuard.Windows.Nvidia;
using FlipGuard.Windows.Platform;

namespace FlipGuard.App;

internal sealed class WindowsServices : IAppServices
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Win32DesktopSource _desktop = new(TimeProvider.System);
    private readonly PresentMonBinary _binary = new(Path.Combine(AppContext.BaseDirectory, "tools"));
    private readonly PresentMonCapture _capture;
    private readonly EtwModuleWatcher _modules = new();
    private readonly NvApiVrrProbe _vrr = new();
    private readonly AlertSounds _sounds = new();
    private readonly AppLog _log;
    private readonly GameLog _games;
    private readonly string _folder;
    private Task _loop = Task.CompletedTask;
    private Task _logging = Task.CompletedTask;

    public WindowsServices()
    {
        _folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FlipGuard");
        _log = new AppLog(Path.Combine(_folder, "flipguard.log"));
        Settings = new SettingsStore(Path.Combine(_folder, "settings.json"));
        Sessions = new SessionStore(Path.Combine(_folder, "sessions"));
        _games = new GameLog(Sessions, Path.Combine(_folder, "games"));
        Recording = new FrameRecording(TimeProvider.System, Path.Combine(_folder, "recordings"));

        var telemetry = new PresentTelemetry(TimeProvider.System);
        _capture = new PresentMonCapture(_binary, telemetry, Recording);
        Engine = new MonitorEngine(
            _desktop,
            telemetry,
            _capture,
            _modules,
            _vrr,
            new GuardInspector(new WindowsSystemProbe()),
            Settings,
            Sessions,
            Recording,
            TimeProvider.System,
            Environment.ProcessId);
        Engine.AlertRaised += PlaySound;
    }

    public MonitorEngine Engine { get; }

    public SettingsStore Settings { get; }

    public SessionStore Sessions { get; }

    public FrameRecording Recording { get; }

    public bool? IsAutostartOn => Elevation.IsElevated ? Autostart.IsInstalled : null;

    public void Start()
    {
        using (var self = Process.GetCurrentProcess())
        {
            ProcessTuning.RunQuietly(self);
        }

        _modules.Start();
        _loop = Task.Run(() => Engine.RunAsync(exception => _log.Write(exception.ToString()), _stop.Token));
    }

    /// <summary>Runs in the background, one update after the other. A failure must not end the app, but it has to be on record.</summary>
    public void UpdateLog(Texts text) => _logging = _logging.ContinueWith(
        _ =>
        {
            try
            {
                _games.Update(text);
            }
            catch (IOException exception)
            {
                // Most likely the table is open in Excel. The next game or the next start writes it.
                _log.Write("Game log: " + exception.Message);
            }
            catch (Exception exception)
            {
                _log.Write("Game log: " + exception);
            }
        },
        TaskScheduler.Default);

    public string LogOf(SessionRecord? session = null) => _games.PathOf(session);

    public async Task DownloadCaptureToolAsync(CancellationToken cancellationToken)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        await _binary.DownloadAsync(client, cancellationToken).ConfigureAwait(false);
        _capture.Restart();
    }

    public Task SetAutostartAsync(bool enabled) => Task.Run(() =>
    {
        if (enabled)
        {
            Autostart.Install();
        }
        else
        {
            Autostart.Remove();
        }
    });

    public bool UpdateAutostartCopy() => Autostart.UpdateCopy();

    public void PlaySound(AlertKind kind) => _sounds.Play(kind);

    public string SaveReport(EngineSnapshot? snapshot)
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "diagnostics.txt");
        File.WriteAllText(path, DiagnosticReport.Build(snapshot, _desktop.Capture(), _capture.RecentOutput, _modules.Tracker, _log.FilePath));
        Reveal(path);
        return path;
    }

    public void Open(string target) => RunExplorer($"\"{target}\"");

    public void Reveal(string file) => RunExplorer($"/select,\"{file}\"");

    /// <summary>
    /// Explorer runs with the normal rights of the user. Opening a page or a file directly would start the browser or the
    /// editor as administrator.
    /// </summary>
    private static void RunExplorer(string argument)
    {
        using var explorer = Process.Start(new ProcessStartInfo(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), argument));
    }

    public void Dispose()
    {
        _stop.Cancel();
        _loop.Wait(TimeSpan.FromSeconds(2));
        Engine.Dispose();
        UpdateLog(Texts.For(Settings.Current.Language));
        _logging.Wait(TimeSpan.FromSeconds(5));
        _capture.Dispose();
        _modules.Dispose();
        _vrr.Dispose();
        _stop.Dispose();
    }
}
