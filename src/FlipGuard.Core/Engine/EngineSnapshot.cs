using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

namespace FlipGuard.Core.Engine;

/// <param name="IsActive">The display is in VRR mode right now.</param>
public sealed record VrrReading(bool IsActive, bool IsRequested, bool IsPossible);

public interface IVrrProbe
{
    SensorStatus Status { get; }

    /// <summary>Null when the driver has no answer for this display.</summary>
    VrrReading? Read(string deviceName);
}

/// <summary>Feeds <see cref="PresentTelemetry"/> with frames of every process. Start and stop are idempotent.</summary>
public interface IPresentCapture
{
    SensorStatus Status { get; }

    /// <summary>Name and version of the program that has to be installed first, or null when everything is in place.</summary>
    string? MissingTool { get; }

    /// <summary>CPU time used by the capture process so far, for the cost display.</summary>
    TimeSpan ProcessorTime { get; }

    void Start();

    void Stop();
}

public interface IModuleWatcher
{
    SensorStatus Status { get; }

    ModuleTracker Tracker { get; }
}

public enum AlertKind
{
    Detour,
    Caution,
    Recovered,
    RecordingStarted,
    RecordingEnded,
}

/// <param name="Pacing">Null until enough frames were measured.</param>
/// <param name="Pulse">Frame times of the last minute, oldest first.</param>
public sealed record SessionProgress(
    DateTimeOffset StartedAt,
    double Elapsed,
    IReadOnlyList<TimelineSegment> Timeline,
    IReadOnlyList<SessionEvent> Events,
    FrameSummary? Pacing,
    IReadOnlyList<FramePulse> Pulse);

public sealed record SensorReport(SensorStatus Frames, SensorStatus Modules, SensorStatus Vrr, string? MissingTool, double? CpuPercent);

/// <summary>Everything the UI needs, produced once per tick.</summary>
/// <param name="OpenPrograms">What the user can pick as a game in a window. Empty while a game runs.</param>
public sealed record EngineSnapshot(
    Verdict Verdict,
    ActiveGame? Game,
    SwapChainView? Frames,
    IReadOnlyList<OverlayFinding> Overlays,
    RefreshAssessment? Refresh,
    VrrReading? Vrr,
    IReadOnlyList<MonitorInfo> Monitors,
    IReadOnlyList<GuardResult> Guards,
    IReadOnlyList<SystemFact> Facts,
    SensorReport Sensors,
    SessionProgress? Session,
    RecordingProgress Recording,
    IReadOnlyList<OpenProgram> OpenPrograms);
