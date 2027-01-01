using System.Text.Json.Serialization;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;

namespace FlipGuard.Core.Sessions;

public enum Route
{
    /// <summary>Frames went straight to the display.</summary>
    Direct,

    /// <summary>Frames were copied or composed by DWM.</summary>
    Detour,

    /// <summary>The game was in the background or not measurable.</summary>
    Gap,
}

public enum ImageRating
{
    Sharp,
    Bad,
}

/// <param name="Start">Seconds since the session started.</param>
public sealed record TimelineSegment(double Start, double End, Route Route)
{
    [JsonIgnore]
    public double Length => End - Start;
}

public enum SessionEventKind
{
    /// <summary>A sentence written by version 1.0, shown as it is.</summary>
    Text,

    /// <summary>An overlay or another GPU program appeared; <see cref="SessionEvent.Overlay"/> says how it was seen.</summary>
    Overlay,

    /// <summary>Frames started going through DWM.</summary>
    Detour,

    /// <summary>Frames go straight to the display again.</summary>
    Recovered,

    /// <summary>The measurement broke off while the game had focus.</summary>
    NoData,

    /// <summary>Another window took the focus.</summary>
    FocusLost,
}

/// <param name="At">Seconds since the session started.</param>
/// <param name="Subject">Name of the program involved.</param>
public sealed record SessionEvent(
    double At,
    SessionEventKind Kind = SessionEventKind.Text,
    string? Subject = null,
    OverlayKind? Overlay = null,
    CauseKind? Cause = null,
    string? Text = null);

/// <summary>The numbers of one minute, which show whether a low came from a loading screen or from the game.</summary>
/// <param name="At">Seconds since the session started.</param>
public sealed record SessionMinute(double At, FrameSummary Pacing);

/// <param name="Seconds">How long the overlay was present while the game was measured.</param>
public sealed record SessionOverlay(string Key, string Name, OverlayKind Kind, double Seconds);

public sealed record SessionDisplay(string Name, string Connection, int Width, int Height, double RefreshHz);

/// <summary>
/// One play session, stored as a small JSON file. The properties are written in this order: the numbers first, the long
/// timeline last. Lists are never null: reading a file of an older version sets null for what it does not contain.
/// </summary>
public sealed record SessionRecord
{
    public required string Id { get; init; }

    public required string Game { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public required DateTimeOffset EndedAt { get; init; }

    /// <summary>Time with the game focused and frames measured.</summary>
    public required double MeasuredSeconds { get; init; }

    public double AverageFps { get; init; }

    /// <summary>Null for sessions recorded by version 1.0, which did not measure this.</summary>
    public FrameSummary? Pacing { get; init; }

    public ImageRating? Rating { get; init; }

    /// <summary>Displayed frames by presentation mode.</summary>
    public required IReadOnlyDictionary<PresentMode, long> Frames { get; init; }

    /// <summary>Share of measured time with the display in VRR mode, or null when the driver could not be asked.</summary>
    public double? VrrShare { get; init; }

    /// <summary>Share of measured time with FPS inside the range where VRR and Pulsar work, or null when unknown.</summary>
    public double? InRefreshRangeShare { get; init; }

    public SessionDisplay? Display { get; init; }

    public IReadOnlyList<SessionOverlay> Overlays { get => field ?? []; init; } = [];

    /// <summary>Ids of watched settings that were on when the session started. Version 1.0 stored their names.</summary>
    public IReadOnlyList<string> DriftedSettings { get => field ?? []; init; } = [];

    public IReadOnlyList<SessionEvent> Events { get => field ?? []; init; } = [];

    /// <summary>Minutes with fewer than a hundred frames are missing.</summary>
    public IReadOnlyList<SessionMinute> Minutes { get => field ?? []; init; } = [];

    public IReadOnlyList<TimelineSegment> Timeline { get => field ?? []; init; } = [];

    [JsonIgnore]
    public long TotalFrames => Frames.Values.Sum();

    [JsonIgnore]
    public double DirectShare => TotalFrames == 0
        ? 0
        : (double)Frames.Where(pair => PresentModes.IsClean(pair.Key)).Sum(pair => pair.Value) / TotalFrames;

    [JsonIgnore]
    public PresentMode MainMode => Frames.Count == 0 ? PresentMode.Unknown : Frames.MaxBy(pair => pair.Value).Key;
}
