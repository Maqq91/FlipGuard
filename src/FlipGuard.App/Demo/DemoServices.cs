using System.Globalization;
using FlipGuard.App.Localization;
using FlipGuard.App.Logs;
using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;
using FlipGuard.Windows.Platform;

namespace FlipGuard.App.Demo;

internal enum DemoScene
{
    Waiting,
    Clear,
    Caution,
    Detour,
}

/// <summary>
/// Runs the real engine on simulated sensors and walks through every state, a few seconds each. Frames are made up as
/// PresentMon lines, so they take the same way as real ones. The games and the widget do not exist.
/// </summary>
internal sealed class DemoServices : IAppServices, IDesktopSource, IPresentCapture, IModuleWatcher, IVrrProbe, ISystemProbe
{
    public const string Game = "Nightlap";

    private const int GameId = 1000;
    private const double UsualFrame = 1000.0 / 320;
    private const string Header =
        "Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,VidPnSourceId,LayerIndex,AllowsTearing,PresentMode,"
        + "TimeInMs,MsBetweenSimulationStart,MsBetweenPresents,MsBetweenDisplayChange,MsInPresentAPI,MsRenderPresentLatency,MsUntilDisplayed,"
        + "CPUStartTimeInMs,MsBetweenAppStart,MsCPUBusy,MsCPUWait,MsAnimationError,AnimationTime,MsFlipDelay,PresentId";

    private static readonly TimeSpan SceneLength = TimeSpan.FromSeconds(12);
    private static readonly ScreenRect Main = new(0, 0, 2560, 1440);

    private readonly string _folder = Directory.CreateTempSubdirectory("FlipGuard-demo").FullName;
    private readonly CancellationTokenSource _stop = new();
    private readonly PresentMonCsvReader _reader = new();
    private readonly PresentTelemetry _telemetry;
    private readonly GameLog _games;
    private readonly TimeProvider _time;
    private readonly AlertSounds? _sounds;

    /// <summary>A fixed seed, so that screenshots come out the same every time.</summary>
    private readonly Random _noise = new(7);

    private Task _loop = Task.CompletedTask;
    private double _clock;
    private int _frame;

    public DemoServices()
        : this(TimeProvider.System, OperatingSystem.IsWindows() ? new AlertSounds() : null)
    {
    }

    internal DemoServices(TimeProvider time, AlertSounds? sounds)
    {
        _time = time;
        _sounds = sounds;
        _telemetry = new PresentTelemetry(time);
        Settings = new SettingsStore(Path.Combine(_folder, "settings.json"));
        Settings.Update(settings => settings with { WatchedSettings = [GuardInspector.NvidiaOverlay, GuardInspector.Chrome, GuardInspector.Spotify] });
        Sessions = new SessionStore(Path.Combine(_folder, "sessions"));
        _games = new GameLog(Sessions, Path.Combine(_folder, "games"));
        Recording = new FrameRecording(time, Path.Combine(_folder, "recordings"));
        Recording.OnHeader(Header);
        _reader.TryRead(Header, out _);
        Engine = new MonitorEngine(
            this, _telemetry, this, this, this, new GuardInspector(this), Settings, Sessions, Recording, time, Environment.ProcessId);
        Engine.AlertRaised += PlaySound;
        Tracker.OnProcessStarted(GameId);
        Tracker.OnImageLoaded(GameId, $@"D:\Games\{Game}\{Game}.exe");
    }

    public DemoScene Scene { get; set; }

    public bool IsGameFocused { get; set; } = true;

    public MonitorEngine Engine { get; }

    public SettingsStore Settings { get; }

    public SessionStore Sessions { get; }

    public FrameRecording Recording { get; }

    public string? MissingTool => null;

    public bool? IsAutostartOn => null;

    public ModuleTracker Tracker { get; } = new();

    public TimeSpan ProcessorTime => TimeSpan.Zero;

    SensorStatus IPresentCapture.Status { get; } = new(SensorState.Running, SensorNote.Simulated);

    SensorStatus IModuleWatcher.Status { get; } = new(SensorState.Running, SensorNote.Simulated);

    SensorStatus IVrrProbe.Status { get; } = new(SensorState.Running, SensorNote.Simulated);

    public void Start() => _loop = Task.Run(async () =>
    {
        using var timer = new PeriodicTimer(MonitorEngine.TickInterval, _time);
        long started = _time.GetTimestamp();
        try
        {
            do
            {
                Scene = (DemoScene)((int)(_time.GetElapsedTime(started) / SceneLength) % 4);
                Step();
            }
            while (await timer.WaitForNextTickAsync(_stop.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // The demo window was closed.
        }
    });

    /// <summary>Produces the frames of one tick and evaluates them.</summary>
    internal EngineSnapshot Step()
    {
        for (int i = 0; Scene != DemoScene.Waiting && i < 160; i++, _frame++)
        {
            AddGameFrame();
            if (Scene == DemoScene.Caution && i % 5 == 0)
            {
                Add("chrome.exe", 2000, "Composed: Flip", 16.7, 8);
            }
        }

        return Engine.Tick();
    }

    private void AddGameFrame()
    {
        bool isComposed = Scene == DemoScene.Detour;

        // Composed frames wait for the next refresh of the screen, so their lengths jump between whole refresh cycles.
        double length = isComposed
            ? (_noise.Next(5) == 0 ? 2 : 1) * 1000.0 / 360
            : UsualFrame + ((_noise.NextDouble() - 0.5) * 0.3);
        if (_frame % (isComposed ? 700 : 4100) == 600)
        {
            length *= 3 + (_noise.NextDouble() * 3);
        }

        Add($"{Game}.exe", GameId, isComposed ? "Composed: Flip" : "Hardware: Independent Flip", length, isComposed ? 7.4 : 2.1);
    }

    private void Add(string process, int processId, string mode, double length, double latency)
    {
        _clock += process.StartsWith(Game, StringComparison.Ordinal) ? length : 0;
        string line = string.Create(CultureInfo.InvariantCulture,
            $"{process},{processId},0x{processId:X},DXGI,0,512,0,0,1,{mode},{_clock:0.0000},NA,{length:0.0000},{length:0.0000},0.0500,0.4000,{latency - 1:0.0000},{_clock - 1:0.0000},{length:0.0000},1.0000,{length - 1:0.0000},0.0000,{_clock:0.0000},NA,{_frame}");
        if (_reader.TryRead(line, out var sample))
        {
            _telemetry.Add(sample);
            Recording.OnFrame(line, processId);
        }
    }

    public DesktopSnapshot Capture()
    {
        var windows = new List<WindowInfo>();
        if (Scene == DemoScene.Detour)
        {
            windows.Add(new WindowInfo(10, 3000, "StatsWidget.exe", "Stats", "WidgetWindow", new ScreenRect(40, 40, 480, 260), true, true, 255));
        }

        if (Scene == DemoScene.Waiting)
        {
            windows.Add(new WindowInfo(13, 5000, "Moonpatch.exe", "Moonpatch: a quiet farm", "GameWindow", new ScreenRect(300, 200, 1580, 920), false, false, 255, IsBorderless: false));
            windows.Add(new WindowInfo(11, 4000, "explorer.exe", "Desktop", "Progman", Main, false, false, 255));
        }
        else
        {
            windows.Add(new WindowInfo(12, GameId, $"{Game}.exe", Game, "GameWindow", Main, false, false, 255));
        }

        return new DesktopSnapshot(
            windows,
            IsGameFocused ? windows[^1].Handle : 0,
            IsGameFocused ? windows[^1].ProcessId : 0,
            [new MonitorInfo(@"\\.\DISPLAY1", "Demo 27Q", Main, 360, "DisplayPort 1")],
            windows.Select(window => window.ProcessId).ToHashSet());
    }

    public IReadOnlySet<string> ReadProcessNames() => new HashSet<string>();

    void IPresentCapture.Start()
    {
        // Frames come from Step.
    }

    void IPresentCapture.Stop()
    {
        // Frames come from Step.
    }

    public VrrReading? Read(string deviceName) => new(IsActive: Scene != DemoScene.Detour, IsRequested: true, IsPossible: true);

    public IReadOnlyList<string> ReadTextFiles(string path) => path switch
    {
        _ when path.Contains("Chrome", StringComparison.Ordinal) => ["""{"hardware_acceleration_mode":{"enabled":false}}"""],
        _ when path.Contains("Spotify", StringComparison.Ordinal) => ["ui.hardware_acceleration=false"],
        _ when path.Contains("discord", StringComparison.Ordinal) => ["""{"enableHardwareAcceleration":true}"""],
        _ => [],
    };

    public object? ReadRegistryValue(RegistryRoot root, string key, string name) => name switch
    {
        "DirectXUserGlobalSettings" => "SwapEffectUpgradeEnable=1;VRROptimizeEnable=0;",
        "HwSchMode" => 2,
        _ => null,
    };

    public IReadOnlyDictionary<string, object> ReadRegistryValues(RegistryRoot root, string key) =>
        new Dictionary<string, object> { ["GPUAccelWebViewsV3"] = 1 };

    public bool IsProcessRunning(string name) => false;

    public void UpdateLog(Texts text) => _games.Update(text);

    public string LogOf(SessionRecord? session = null) => _games.PathOf(session);

    public Task DownloadCaptureToolAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SetAutostartAsync(bool enabled) => Task.CompletedTask;

    public bool UpdateAutostartCopy() => false;

    public void PlaySound(AlertKind kind) => _sounds?.Play(kind);

    public string SaveReport(EngineSnapshot? snapshot)
    {
        string path = Path.Combine(_folder, "diagnostics.txt");
        File.WriteAllText(path, DiagnosticReport.Build(snapshot, Capture(), [], Tracker, ""));
        return path;
    }

    public void Open(string target)
    {
        // The files of the demo disappear with it.
    }

    public void Reveal(string file)
    {
        // The files of the demo disappear with it.
    }

    public void Dispose()
    {
        _stop.Cancel();
        _loop.Wait(TimeSpan.FromSeconds(2));
        Engine.Dispose();
        _stop.Dispose();
        Directory.Delete(_folder, recursive: true);
    }
}
