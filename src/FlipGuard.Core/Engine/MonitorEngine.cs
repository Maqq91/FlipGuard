using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

namespace FlipGuard.Core.Engine;

/// <summary>
/// Joins the sensors into one verdict per tick, records sessions and raises alerts. All state changes happen inside
/// <see cref="Tick"/>, which must not be called concurrently.
/// </summary>
public sealed class MonitorEngine : IDisposable
{
    public static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan FrameWindow = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan CaptureLinger = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan GuardInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan VrrInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ProcessInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan CostInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan AlertCooldown = TimeSpan.FromSeconds(30);

    private const double GameFps = 15;
    private const int GameFrames = 10;

    private readonly IDesktopSource _desktop;
    private readonly PresentTelemetry _telemetry;
    private readonly IPresentCapture _capture;
    private readonly IModuleWatcher _modules;
    private readonly IVrrProbe _vrr;
    private readonly GuardInspector _guard;
    private readonly SettingsStore _settings;
    private readonly SessionStore _sessions;
    private readonly FrameRecording _recording;
    private readonly TimeProvider _time;
    private readonly int _ownProcessId;
    private readonly GameDetector _detector;
    private readonly VerdictSmoother _smoother;
    private readonly Dictionary<AlertKind, long> _alertedAt = [];

    private IReadOnlyList<GuardResult> _guards = [];
    private IReadOnlyList<SystemFact> _facts = [];
    private SystemSwitches _switches = SystemSwitches.Unknown;
    private IReadOnlySet<string> _processes = new HashSet<string>();
    private long? _guardReadAt, _vrrReadAt, _processesReadAt, _captureWantedAt, _costReadAt;
    private volatile bool _guardRefreshRequested;
    private VrrReading? _vrrReading;
    private TimeSpan _costBase;
    private double? _cpuPercent;
    private SessionRecorder? _recorder;
    private DateTimeOffset _recorderStartedAt;
    private int _recordedProcessId;
    private VerdictLevel _lastLevel = VerdictLevel.Idle;
    private RecordingPhase _lastRecordingPhase;

    public MonitorEngine(
        IDesktopSource desktop,
        PresentTelemetry telemetry,
        IPresentCapture capture,
        IModuleWatcher modules,
        IVrrProbe vrr,
        GuardInspector guard,
        SettingsStore settings,
        SessionStore sessions,
        FrameRecording recording,
        TimeProvider time,
        int ownProcessId)
    {
        _desktop = desktop;
        _telemetry = telemetry;
        _capture = capture;
        _modules = modules;
        _vrr = vrr;
        _guard = guard;
        _settings = settings;
        _sessions = sessions;
        _recording = recording;
        _time = time;
        _ownProcessId = ownProcessId;
        _detector = new GameDetector(time);
        _smoother = new VerdictSmoother(time);
    }

    public event Action<EngineSnapshot>? SnapshotReady;

    public event Action<SessionRecord>? SessionFinished;

    public event Action<AlertKind>? AlertRaised;

    /// <summary>Reads the watched settings again on the next tick instead of waiting for the interval.</summary>
    public void RequestGuardRefresh() => _guardRefreshRequested = true;

    public EngineSnapshot Tick()
    {
        var settings = _settings.Current;
        var desktop = _desktop.Capture();
        var chains = _telemetry.Snapshot(FrameWindow);

        var knownGames = ProcessNames.ToSet(settings.Games);
        var detection = _detector.Update(
            desktop,
            knownGames,
            ProcessNames.ToSet(settings.NeverGames),
            processId => chains.Any(chain => chain.ProcessId == processId && chain.Fps >= GameFps && chain.DisplayedFrames >= GameFrames));

        // When frames cannot be measured, say so for a fullscreen app instead of pretending that no game is running.
        var game = detection.Game;
        if (game is null && detection.Candidate is { } candidate && _capture.Status.State == SensorState.Failed)
        {
            game = _detector.Confirm(candidate, desktop);
        }

        ControlCapture(wanted: game is not null || detection.Candidate is not null);
        RefreshGuards(settings, isGameRunning: game is not null);
        SwitchSession(game);

        var frames = game is null ? null : chains
            .Where(chain => chain.ProcessId == game.ProcessId)
            .OrderByDescending(chain => chain.DisplayedFrames)
            .ThenByDescending(chain => chain.Fps)
            .FirstOrDefault();
        var overlays = game is null ? [] : FindOverlays(game, desktop, chains, settings);
        var refresh = frames is null ? null : RefreshAssessment.For(frames.Fps, game!.Monitor, settings);
        ReadVrr(game);

        var raw = VerdictEngine.Evaluate(new DiagnosisInput(
            game,
            frames,
            overlays,
            _capture.Status,
            game is null ? ModuleCoverage.None : _modules.Tracker.CoverageOf(game.ProcessId),
            _switches,
            DriftedSettings(),
            _capture.MissingTool));
        var verdict = _smoother.Apply(raw);

        var batch = game is null ? new FrameBatch() : _telemetry.Drain(game.ProcessId, frames?.SwapChain);
        _recorder?.Tick(_time.GetUtcNow(), new SessionTick(
            verdict,
            batch,
            overlays,
            game?.Monitor,
            refresh?.IsInside,
            _vrrReading?.IsActive,
            desktop.ForegroundProcess));
        var recording = _recording.Update(
            game?.ProcessId,
            ProcessNames.Normalize(game?.ProcessName ?? ""),
            verdict.Level is VerdictLevel.Clear or VerdictLevel.Caution or VerdictLevel.Detour,
            batch.Stats);
        RaiseAlert(verdict.Level, settings);
        RaiseRecordingAlert(recording.Phase);

        var snapshot = new EngineSnapshot(
            verdict,
            game,
            frames,
            overlays,
            refresh,
            _vrrReading,
            desktop.Monitors,
            _guards,
            _facts,
            new SensorReport(_capture.Status, _modules.Status, _vrr.Status, _capture.MissingTool, MeasureCost()),
            _recorder is null
                ? null
                : new SessionProgress(
                    _recorderStartedAt,
                    (_time.GetUtcNow() - _recorderStartedAt).TotalSeconds,
                    [.. _recorder.Timeline],
                    [.. _recorder.Events],
                    _recorder.Pacing,
                    [.. _recorder.Pulse]),
            recording,
            game is null ? GameDetector.ListPrograms(desktop, knownGames) : []);
        SnapshotReady?.Invoke(snapshot);
        return snapshot;
    }

    public async Task RunAsync(Action<Exception> onError, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onError);
        using var timer = new PeriodicTimer(TickInterval, _time);
        try
        {
            do
            {
                try
                {
                    Tick();
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // One failed tick, for example a window that vanished mid-scan, must not end the monitoring.
                    onError(exception);
                }
            }
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    public void Dispose()
    {
        FinishSession();
        _capture.Stop();
        _recording.Dispose();
    }

    private IReadOnlyList<string> DriftedSettings() => [.. _guards.Where(guard => guard.HasDrifted).Select(guard => guard.Id)];

    private List<OverlayFinding> FindOverlays(
        ActiveGame game, DesktopSnapshot desktop, IReadOnlyList<SwapChainView> chains, AppSettings settings)
    {
        // The driver keeps nvspcap64.dll in games even with the overlay off; alone it is a leftover, not an overlay.
        bool nvidiaOverlayOff = _guards.Any(guard => guard is { Id: GuardInspector.NvidiaOverlay, Status: GuardStatus.Good });
        string nvidiaModule = OverlayFinding.KeyOf(OverlayKind.LoadedIntoGame, GuardInspector.NvidiaOverlay);

        List<OverlayFinding> found =
        [
            .. OverlayScanner.FindWindowsAbove(game, desktop, _ownProcessId),
            .. _modules.Tracker.FindingsOf(game.ProcessId)
                .Select(finding => finding.Key == nvidiaModule && nvidiaOverlayOff && finding.Evidence is LibraryEvidence library
                    ? finding with { IsMinor = true, Evidence = library with { IsLeftover = true } }
                    : finding),
            .. OverlayScanner.FindGpuPresenters(game, chains, _ownProcessId),
        ];
        found.AddRange(OverlayScanner.FindRunning(ReadProcesses(), found));

        return [.. found
            .Select(finding => settings.AcceptedOverlays.Contains(finding.Key) ? finding with { IsAccepted = true } : finding)
            .OrderBy(finding => finding.IsAccepted)
            .ThenBy(finding => finding.IsMinor)];
    }

    private IReadOnlySet<string> ReadProcesses()
    {
        if (_processesReadAt is not { } at || _time.GetElapsedTime(at) >= ProcessInterval)
        {
            _processesReadAt = _time.GetTimestamp();
            _processes = _desktop.ReadProcessNames();
        }

        return _processes;
    }

    private void ControlCapture(bool wanted)
    {
        long now = _time.GetTimestamp();
        if (wanted)
        {
            _captureWantedAt = now;
            _capture.Start();
        }
        else if (_captureWantedAt is { } at && _time.GetElapsedTime(at, now) > CaptureLinger)
        {
            _captureWantedAt = null;
            _capture.Stop();
            _telemetry.Reset();
        }
    }

    private void RefreshGuards(AppSettings settings, bool isGameRunning)
    {
        // Files of other programs are left alone while a game runs.
        bool due = _guardReadAt is not { } at || (!isGameRunning && _time.GetElapsedTime(at) >= GuardInterval);
        if (!due && !_guardRefreshRequested)
        {
            return;
        }

        _guardRefreshRequested = false;
        _guardReadAt = _time.GetTimestamp();
        _guards = _guard.Inspect(settings.WatchedSettings.ToHashSet(StringComparer.Ordinal));
        _facts = _guard.ReadFacts();
        _switches = _guard.ReadSwitches();
    }

    private void ReadVrr(ActiveGame? game)
    {
        if (game is not { IsFocused: true, Monitor: { } monitor })
        {
            _vrrReading = null;
            _vrrReadAt = null;
        }
        else if (_vrrReadAt is not { } at || _time.GetElapsedTime(at) >= VrrInterval)
        {
            _vrrReadAt = _time.GetTimestamp();
            _vrrReading = _vrr.Read(monitor.DeviceName);
        }
    }

    private void SwitchSession(ActiveGame? game)
    {
        if (_recorder is not null && game?.ProcessId != _recordedProcessId)
        {
            FinishSession();
        }

        if (_recorder is null && game is not null)
        {
            _recordedProcessId = game.ProcessId;
            _recorderStartedAt = _time.GetUtcNow();
            _recorder = new SessionRecorder(
                ProcessNames.Normalize(game.ProcessName),
                _recorderStartedAt,
                DriftedSettings());
        }
    }

    private void FinishSession()
    {
        var finished = _recorder?.Finish(_time.GetUtcNow());
        _recorder = null;
        if (finished is not null)
        {
            _sessions.Save(finished);
            SessionFinished?.Invoke(finished);
        }
    }

    private void RaiseAlert(VerdictLevel level, AppSettings settings)
    {
        AlertKind? alert = (_lastLevel, level) switch
        {
            (not VerdictLevel.Detour, VerdictLevel.Detour) when settings.SoundOnDetour => AlertKind.Detour,
            (VerdictLevel.Detour, VerdictLevel.Clear or VerdictLevel.Caution) when settings.SoundOnDetour => AlertKind.Recovered,
            (VerdictLevel.Clear or VerdictLevel.Measuring, VerdictLevel.Caution) when settings.SoundOnCaution => AlertKind.Caution,
            _ => null,
        };
        _lastLevel = level;

        if (alert is { } kind && (!_alertedAt.TryGetValue(kind, out long at) || _time.GetElapsedTime(at) >= AlertCooldown))
        {
            _alertedAt[kind] = _time.GetTimestamp();
            AlertRaised?.Invoke(kind);
        }
    }

    /// <summary>The user is in the game and asked for the recording, so only a sound can tell when it begins and ends.</summary>
    private void RaiseRecordingAlert(RecordingPhase phase)
    {
        if (phase != _lastRecordingPhase)
        {
            if (phase == RecordingPhase.Running)
            {
                AlertRaised?.Invoke(AlertKind.RecordingStarted);
            }
            else if (_lastRecordingPhase == RecordingPhase.Running)
            {
                AlertRaised?.Invoke(AlertKind.RecordingEnded);
            }
        }

        _lastRecordingPhase = phase;
    }

    private double? MeasureCost()
    {
        var used = Environment.CpuUsage.TotalTime + _capture.ProcessorTime;
        if (_costReadAt is not { } at)
        {
            _costReadAt = _time.GetTimestamp();
            _costBase = used;
        }
        else if (_time.GetElapsedTime(at) is var elapsed && elapsed >= CostInterval)
        {
            // The capture process restarts from zero; a negative difference only means "start over".
            _cpuPercent = used >= _costBase ? 100 * (used - _costBase) / elapsed / Environment.ProcessorCount : _cpuPercent;
            _costReadAt = _time.GetTimestamp();
            _costBase = used;
        }

        return _cpuPercent;
    }
}
