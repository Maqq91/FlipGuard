using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;

namespace FlipGuard.Core.Diagnosis;

public enum VerdictLevel
{
    /// <summary>No game is running.</summary>
    Idle,

    /// <summary>No game is running, and the next one could not be measured until the user installs something.</summary>
    NotReady,

    /// <summary>No game is running, but a watched setting is no longer the way the user wants it.</summary>
    Drifted,

    /// <summary>The game runs but another window has focus, so its presentation mode means nothing.</summary>
    Paused,

    /// <summary>The first seconds after gaining focus, when Windows is still switching modes.</summary>
    Measuring,

    /// <summary>Something prevents the measurement. Never shown as a good result.</summary>
    NoData,

    /// <summary>Frames go straight to the display and nothing extra is active.</summary>
    Clear,

    /// <summary>Frames go straight to the display, but an overlay or another GPU client is active.</summary>
    Caution,

    /// <summary>Frames are copied or composed by DWM.</summary>
    Detour,
}

/// <summary>Why a verdict has its level. The app turns it into a sentence in the language of the user.</summary>
public enum VerdictReason
{
    WaitingForGame,
    ToolMissing,
    SettingsDrifted,
    GameInBackground,
    CollectingFrames,

    SensorFailed,
    NoFrames,
    NothingDisplayed,
    UnknownMode,

    /// <summary>Direct, and every library of the game was checked.</summary>
    Direct,

    /// <summary>Direct, but the game started before FlipGuard, so its early libraries are unknown.</summary>
    DirectStartedEarlier,

    /// <summary>Direct, but libraries cannot be checked at all.</summary>
    DirectLibrariesUnknown,

    DirectNextToOthers,

    /// <summary>Most frames go straight to the display, some do not.</summary>
    PartlyComposed,

    Composed,
}

public enum CauseKind
{
    /// <summary>Nothing was found. Comes alone and stands for a general hint.</summary>
    Unknown,
    WindowAbove,
    MultiplaneOverlayDisabled,
    Windowed,
    SpansMonitors,
    VulkanOrOpenGl,
    Direct3D9,
    WindowedOptimizationsOff,
    WindowedOptimizationsHadNoEffect,
}

/// <param name="Overlay">The window to blame, for <see cref="CauseKind.WindowAbove"/>.</param>
/// <param name="Monitors">How many monitors one window fills, for <see cref="CauseKind.SpansMonitors"/>.</param>
public sealed record Cause(CauseKind Kind, OverlayFinding? Overlay = null, int Monitors = 0);

public sealed record Verdict(VerdictLevel Level, VerdictReason Reason)
{
    /// <summary>The dominant presentation mode once frames were seen.</summary>
    public PresentMode Mode { get; init; }

    /// <summary>Share of displayed frames that were copied or composed.</summary>
    public double DirtyShare { get; init; }

    /// <summary>What is active next to the game, for <see cref="VerdictLevel.Caution"/>.</summary>
    public IReadOnlyList<OverlayFinding> Overlays { get; init; } = [];

    /// <summary>Ids of the settings that were switched back on, for <see cref="VerdictLevel.Drifted"/>.</summary>
    public IReadOnlyList<string> Settings { get; init; } = [];

    /// <summary>What has to be installed first, for <see cref="VerdictLevel.NotReady"/>.</summary>
    public string? MissingTool { get; init; }

    /// <summary>The sensor that failed, for <see cref="VerdictReason.SensorFailed"/>.</summary>
    public SensorStatus? Sensor { get; init; }

    /// <summary>What forces a detour, or a single <see cref="CauseKind.Unknown"/>.</summary>
    public IReadOnlyList<Cause> Causes { get; init; } = [];

    public bool IsExplained => Causes.All(cause => cause.Kind != CauseKind.Unknown);
}
