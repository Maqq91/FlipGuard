using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

namespace FlipGuard.Tests;

/// <summary>Plays whole evenings through the engine with simulated sensors.</summary>
public sealed class MonitorEngineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("flipguard-engine").FullName;
    private readonly ManualTime _time = new();
    private readonly FakeDesktop _desktop = new();
    private readonly FakeModules _modules = new();
    private readonly FakeProbe _probe = new();
    private readonly FakeVrr _vrr = new();
    private readonly PresentTelemetry _telemetry;
    private readonly FrameRecording _recording;
    private readonly SettingsStore _settings;
    private readonly SessionStore _sessions;
    private readonly List<AlertKind> _alerts = [];
    private readonly List<SessionRecord> _finished = [];

    private static readonly WindowInfo Explorer = Make.Window(5, "explorer.exe", Make.Second);
    private static readonly WindowInfo Discord = Make.Window(10, "Discord.exe", new ScreenRect(100, 100, 700, 500));

    public MonitorEngineTests()
    {
        _telemetry = new PresentTelemetry(_time);
        _recording = new FrameRecording(_time, Path.Combine(_folder, "recordings"));
        _settings = new SettingsStore(Path.Combine(_folder, "settings.json"));
        _sessions = new SessionStore(Path.Combine(_folder, "sessions"));
    }

    public void Dispose()
    {
        _recording.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private MonitorEngine Create(FakeCapture capture, IDesktopSource? desktop = null, TimeProvider? time = null)
    {
        var engine = new MonitorEngine(
            desktop ?? _desktop, _telemetry, capture, _modules, _vrr, new GuardInspector(_probe), _settings, _sessions, _recording, time ?? _time, Make.OwnId);
        engine.AlertRaised += _alerts.Add;
        engine.SessionFinished += _finished.Add;
        return engine;
    }

    private EngineSnapshot Run(MonitorEngine engine, double seconds, PresentMode? mode = null, double fps = 300, Func<int, PresentSample>? extra = null)
    {
        EngineSnapshot last = null!;
        for (double t = 0; t < seconds; t += 0.5)
        {
            for (int i = 0; i < fps / 2; i++)
            {
                _time.Advance(1 / fps);
                if (mode is { } value)
                {
                    _telemetry.Add(Make.Frame(value, ms: 1000 / fps));
                    _recording.OnFrame("frame", Make.GameId);
                }

                if (extra is not null && i % 5 == 0)
                {
                    _telemetry.Add(extra(i));
                }
            }

            last = engine.Tick();
        }

        return last;
    }

    [Fact]
    public void Evening_with_a_Discord_popup()
    {
        var capture = new FakeCapture();
        using var engine = Create(capture);

        _desktop.Current = Make.Desktop([Explorer]);
        Assert.Equal(VerdictLevel.Idle, Run(engine, 2).Verdict.Level);
        Assert.False(capture.IsStarted);

        _modules.Tracker.OnProcessStarted(Make.GameId);
        _modules.Tracker.OnImageLoaded(Make.GameId, @"D:\cs2.exe");
        _desktop.Current = Make.Desktop([Make.GameWindow()]);
        var clean = Run(engine, 30, PresentMode.HardwareIndependentFlip);
        Assert.True(capture.IsStarted);
        Assert.Equal(VerdictReason.Direct, clean.Verdict.Reason);
        Assert.Equal(RefreshRange.InsidePulsar, clean.Refresh?.Range);
        Assert.True(clean.Vrr?.IsActive);
        Assert.Equal(300, clean.Session!.Pacing!.OnePercentLow, 0.1);
        Assert.NotEmpty(clean.Session.Pulse);
        Assert.Empty(_alerts);

        _desktop.Current = Make.Desktop([Discord, Make.GameWindow()]);
        var detour = Run(engine, 8, PresentMode.ComposedFlip);
        Assert.Equal(VerdictLevel.Detour, detour.Verdict.Level);
        Assert.Equal("Discord", detour.Verdict.Causes[0].Overlay?.Name);
        Assert.Equal([AlertKind.Detour], _alerts);

        _desktop.Current = Make.Desktop([Make.GameWindow()]);
        Assert.Equal(VerdictLevel.Clear, Run(engine, 20, PresentMode.HardwareIndependentFlip).Verdict.Level);
        Assert.Equal([AlertKind.Detour, AlertKind.Recovered], _alerts);

        _desktop.Current = Make.Desktop([Explorer]);
        Assert.Equal(VerdictLevel.Idle, Run(engine, 7).Verdict.Level);
        Assert.True(capture.IsStarted);
        Run(engine, 30);
        Assert.False(capture.IsStarted);

        var session = Assert.Single(_finished);
        Assert.Equal("cs2", session.Game);
        Assert.InRange(session.DirectShare, 0.80, 0.95);
        Assert.Contains(session.Overlays, overlay => overlay.Name == "Discord");
        Assert.Contains(session.Events, e => e is { Kind: SessionEventKind.Detour, Cause: CauseKind.WindowAbove, Subject: "Discord" });
        Assert.Contains(session.Events, e => e.Kind == SessionEventKind.Recovered);
        Assert.Equal(300, session.Pacing!.PointOnePercentLow!.Value, 0.1);
        Assert.Equal(300, session.AverageFps, 0.1);
        Assert.Equal(session.Id, Assert.Single(_sessions.Load()).Id);
    }

    [Fact]
    public void CS2_at_700_FPS_with_dropped_frames_stays_clear()
    {
        using var engine = Create(new FakeCapture());
        _desktop.Current = Make.Desktop([Make.GameWindow()]);
        for (int tick = 0; tick < 20; tick++)
        {
            for (int i = 0; i < 350; i++)
            {
                _time.Advance(1.0 / 700);
                _telemetry.Add(i % 2 == 0
                    ? Make.Frame(PresentMode.HardwareIndependentFlip, ms: 1000.0 / 700)
                    : Make.Frame(PresentMode.ComposedFlip, displayed: false, ms: 1000.0 / 700));
            }

            engine.Tick();
        }

        var snapshot = Run(engine, 0.5, PresentMode.HardwareIndependentFlip, fps: 700);
        Assert.Equal(VerdictLevel.Clear, snapshot.Verdict.Level);
        Assert.Equal(RefreshRange.AboveRefreshRate, snapshot.Refresh?.Range);
        Assert.Empty(_alerts);
    }

    [Fact]
    public void Chrome_drawing_on_the_GPU_is_a_caution_until_accepted()
    {
        using var engine = Create(new FakeCapture());
        _desktop.Current = Make.Desktop([Make.GameWindow()]);
        PresentSample Chrome(int _) => Make.Frame(PresentMode.ComposedFlip, 20, "chrome.exe", ms: 16.6, swapChain: 9);

        var caution = Run(engine, 10, PresentMode.HardwareIndependentFlip, extra: Chrome);
        Assert.Equal(VerdictLevel.Caution, caution.Verdict.Level);
        Assert.Equal(("Chrome", OverlayKind.DrawsOnGpu), (caution.Verdict.Overlays[0].Name, caution.Verdict.Overlays[0].Kind));
        var logged = Assert.Single(caution.Session!.Events);
        Assert.Equal((SessionEventKind.Overlay, "Chrome"), (logged.Kind, logged.Subject));

        _settings.Update(settings => settings with { AcceptedOverlays = ["gpu:chrome"] });
        Assert.Equal(VerdictLevel.Clear, Run(engine, 5, PresentMode.HardwareIndependentFlip, extra: Chrome).Verdict.Level);
    }

    [Fact]
    public void Overlay_program_in_the_background_is_reported_once()
    {
        using var engine = Create(new FakeCapture());
        _desktop.Processes.UnionWith(["RTSS", "Discord", "explorer"]);
        _desktop.Current = Make.Desktop([Make.GameWindow()]);
        var running = Assert.Single(Run(engine, 6, PresentMode.HardwareIndependentFlip).Verdict.Overlays);
        Assert.Equal(("RivaTuner Statistics Server", OverlayKind.Running), (running.Name, running.Kind));

        _modules.Tracker.OnImageLoaded(Make.GameId, @"C:\RTSS\RTSSHooks64.dll");
        var loaded = Run(engine, 6, PresentMode.HardwareIndependentFlip);
        Assert.Equal(OverlayKind.LoadedIntoGame, Assert.Single(loaded.Overlays).Kind);
    }

    [Fact]
    public void Leftover_NVIDIA_module_is_minor_while_the_overlay_process_is_off()
    {
        using var engine = Create(new FakeCapture());
        _modules.Tracker.OnImageLoaded(Make.GameId, @"D:\cs2.exe");
        _modules.Tracker.OnImageLoaded(Make.GameId, @"C:\Windows\System32\nvspcap64.dll");
        _desktop.Current = Make.Desktop([Make.GameWindow()]);

        var off = Run(engine, 6, PresentMode.HardwareIndependentFlip);
        Assert.Equal(VerdictLevel.Clear, off.Verdict.Level);
        var leftover = Assert.Single(off.Overlays);
        Assert.True(leftover.IsMinor);
        Assert.True(Assert.IsType<LibraryEvidence>(leftover.Evidence).IsLeftover);

        _probe.Processes.Add("NVIDIA Overlay");
        engine.RequestGuardRefresh();
        Assert.Equal(VerdictLevel.Caution, Run(engine, 6, PresentMode.HardwareIndependentFlip).Verdict.Level);
    }

    [Fact]
    public void Broken_measurement_is_reported_for_any_fullscreen_app()
    {
        using var engine = Create(new FakeCapture { Fails = true });
        _desktop.Current = Make.Desktop([Make.GameWindow(name: "SomeGame.exe")]);
        var snapshot = Run(engine, 6);
        Assert.Equal(VerdictLevel.NoData, snapshot.Verdict.Level);
        Assert.Equal(SensorNote.NeedsAdministrator, snapshot.Verdict.Sensor?.Note);
    }

    [Fact]
    public void Missing_tool_is_reported_before_any_game_starts()
    {
        var capture = new FakeCapture { MissingTool = "PresentMon 2.6.1" };
        using var engine = Create(capture);
        _desktop.Current = Make.Desktop([Explorer]);
        var snapshot = Run(engine, 0.5);
        Assert.Equal(VerdictLevel.NotReady, snapshot.Verdict.Level);
        Assert.Equal("PresentMon 2.6.1", snapshot.Verdict.MissingTool);

        capture.MissingTool = null;
        Assert.Equal(VerdictLevel.Idle, Run(engine, 0.5).Verdict.Level);
    }

    [Fact]
    public void Alt_tab_pauses_without_an_alert_or_a_new_session()
    {
        using var engine = Create(new FakeCapture());
        _desktop.Current = Make.Desktop([Make.GameWindow()]);
        Run(engine, 25, PresentMode.HardwareIndependentFlip);

        var browser = Make.Window(20, "chrome.exe", Make.Main);
        _desktop.Current = Make.Desktop([browser, Make.GameWindow()], foreground: browser);
        var paused = Run(engine, 10, PresentMode.ComposedFlip);
        Assert.Equal(VerdictLevel.Paused, paused.Verdict.Level);
        Assert.Equal(new SessionEvent(paused.Session!.Events[^1].At, SessionEventKind.FocusLost, "chrome.exe"), paused.Session.Events[^1]);

        _desktop.Current = Make.Desktop([Make.GameWindow()]);
        Assert.Equal(VerdictLevel.Clear, Run(engine, 10, PresentMode.HardwareIndependentFlip).Verdict.Level);
        Assert.Empty(_alerts);
        Assert.Empty(_finished);
    }

    [Fact]
    public void Recording_starts_with_the_measurement_and_beeps_at_both_ends()
    {
        using var engine = Create(new FakeCapture());
        _recording.OnHeader("header");
        _recording.Request(TimeSpan.FromSeconds(10));
        _desktop.Current = Make.Desktop([Make.GameWindow()]);
        Assert.Equal(RecordingPhase.Waiting, Run(engine, 2, PresentMode.HardwareIndependentFlip).Recording.Phase);

        var done = Run(engine, 20, PresentMode.HardwareIndependentFlip).Recording;
        Assert.Equal(RecordingPhase.Finished, done.Phase);
        Assert.Equal(300, done.Summary!.AverageFps, 0.1);
        Assert.Equal(done.Frames + 1, File.ReadAllLines(done.Path!).Length);
        Assert.Equal([AlertKind.RecordingStarted, AlertKind.RecordingEnded], _alerts);
    }

    [Fact]
    public void Drift_warns_while_idle_and_is_stored_with_the_session()
    {
        _probe.Files[@"%LOCALAPPDATA%\Google\Chrome\User Data\Local State"] = "{}";
        var engine = Create(new FakeCapture());
        _desktop.Current = Make.Desktop([Explorer]);
        Assert.Equal(VerdictLevel.Idle, Run(engine, 1).Verdict.Level);

        _settings.Update(settings => settings with { WatchedSettings = [GuardInspector.Chrome] });
        engine.RequestGuardRefresh();
        Assert.Equal(VerdictLevel.Drifted, Run(engine, 1).Verdict.Level);

        _desktop.Current = Make.Desktop([Make.GameWindow()]);
        Run(engine, 30, PresentMode.HardwareIndependentFlip);
        engine.Dispose();
        Assert.Equal([GuardInspector.Chrome], Assert.Single(_finished).DriftedSettings);
    }

    [Fact]
    public async Task Failing_tick_does_not_stop_the_loop()
    {
        var errors = new List<Exception>();
        using var engine = Create(new FakeCapture(), new ThrowingDesktop(), TimeProvider.System);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var second = new TaskCompletionSource();
        engine.SnapshotReady += _ => second.TrySetResult();

        var loop = engine.RunAsync(errors.Add, stop.Token);
        await second.Task.WaitAsync(TimeSpan.FromSeconds(10), stop.Token);
        await stop.CancelAsync();
        await loop;
        Assert.IsType<InvalidOperationException>(Assert.Single(errors));
    }

    private sealed class ThrowingDesktop : IDesktopSource
    {
        private bool _thrown;

        public DesktopSnapshot Capture()
        {
            if (!_thrown)
            {
                _thrown = true;
                throw new InvalidOperationException("window vanished");
            }

            return DesktopSnapshot.Empty;
        }

        public IReadOnlySet<string> ReadProcessNames() => new HashSet<string>();
    }
}

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Directory.CreateTempSubdirectory("flipguard-settings").FullName, "settings.json");

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_path)!, recursive: true);

    [Fact]
    public void Saves_and_reloads()
    {
        new SettingsStore(_path).Update(settings => settings with { AcceptedOverlays = ["window:simhub"], SoundOnDetour = false, Language = UiLanguage.Polish });
        var reloaded = new SettingsStore(_path).Current;
        Assert.Equal(["window:simhub"], reloaded.AcceptedOverlays);
        Assert.False(reloaded.SoundOnDetour);
        Assert.Equal(UiLanguage.Polish, reloaded.Language);
        Assert.Contains("\"Polish\"", File.ReadAllText(_path), StringComparison.Ordinal);
    }

    [Fact]
    public void Broken_file_falls_back_to_defaults()
    {
        File.WriteAllText(_path, "{ nope");
        Assert.True(new SettingsStore(_path).Current.SoundOnDetour);
    }

    [Fact]
    public void Settings_of_version_1_0_are_kept()
    {
        File.WriteAllText(_path, """
            {
              "games": ["cs2", "acs"],
              "watchedSettings": ["nvidia-overlay", "chrome-gpu"],
              "soundOnCaution": true,
              "pulsarLowFps": 75,
              "pulsarMonitors": ["XB273U F5"]
            }
            """);
        var settings = new SettingsStore(_path).Current;
        Assert.Equal(["cs2", "acs"], settings.Games);
        Assert.Equal([GuardInspector.NvidiaOverlay, GuardInspector.Chrome], settings.WatchedSettings);
        Assert.True(settings.SoundOnCaution);
        Assert.Equal(75, settings.PulsarLowFps);
        Assert.Equal(UiLanguage.Automatic, settings.Language);
        Assert.Null(settings.HasPulsar);
    }
}
