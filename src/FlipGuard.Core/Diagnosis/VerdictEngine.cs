using FlipGuard.Core.Desktop;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;

namespace FlipGuard.Core.Diagnosis;

/// <summary>Windows switches that change what the presentation mode can be.</summary>
/// <param name="MultiplaneOverlayDisabled">MPO was switched off in the registry.</param>
/// <param name="WindowedGameOptimizations">Null when the setting was never touched and Windows decides.</param>
public sealed record SystemSwitches(bool MultiplaneOverlayDisabled, bool? WindowedGameOptimizations)
{
    public static SystemSwitches Unknown { get; } = new(false, null);
}

/// <param name="Frames">The busiest swap chain of the game in the last seconds, or null when no frame was seen.</param>
/// <param name="DriftedSettings">Ids of the watched settings that are on again.</param>
/// <param name="MissingTool">What has to be installed before anything can be measured, or null.</param>
public sealed record DiagnosisInput(
    ActiveGame? Game,
    SwapChainView? Frames,
    IReadOnlyList<OverlayFinding> Overlays,
    SensorStatus FrameSensor,
    ModuleCoverage ModuleCoverage,
    SystemSwitches Switches,
    IReadOnlyList<string> DriftedSettings,
    string? MissingTool = null);

public static class VerdictEngine
{
    /// <summary>A few composed frames per second appear on every mode switch; more than this is a real detour.</summary>
    private const double ToleratedDirtyShare = 0.05;

    public static Verdict Measuring { get; } = new(VerdictLevel.Measuring, VerdictReason.CollectingFrames);

    public static Verdict Evaluate(DiagnosisInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return input switch
        {
            { Game: null } => Idle(input),
            { FrameSensor.State: SensorState.Failed } => new Verdict(VerdictLevel.NoData, VerdictReason.SensorFailed) { Sensor = input.FrameSensor },
            { Game.IsFocused: false } => new Verdict(VerdictLevel.Paused, VerdictReason.GameInBackground),
            { FrameSensor.State: not SensorState.Running } => Measuring,
            { Frames: null } => new Verdict(VerdictLevel.NoData, VerdictReason.NoFrames),
            { Frames.DisplayedFrames: 0 } => new Verdict(VerdictLevel.NoData, VerdictReason.NothingDisplayed),
            { Frames.Mode: PresentMode.Unknown } => new Verdict(VerdictLevel.NoData, VerdictReason.UnknownMode),
            _ when 1 - input.Frames!.CleanShare > ToleratedDirtyShare => Detour(input, input.Game!, input.Frames),
            _ => Direct(input, input.Frames),
        };
    }

    private static Verdict Idle(DiagnosisInput input) => input switch
    {
        { MissingTool: { } tool } => new Verdict(VerdictLevel.NotReady, VerdictReason.ToolMissing) { MissingTool = tool },
        { DriftedSettings: { Count: > 0 } settings } => new Verdict(VerdictLevel.Drifted, VerdictReason.SettingsDrifted) { Settings = settings },
        _ => new Verdict(VerdictLevel.Idle, VerdictReason.WaitingForGame),
    };

    private static Verdict Direct(DiagnosisInput input, SwapChainView frames)
    {
        var cautions = input.Overlays.Where(overlay => overlay.RaisesCaution).ToList();
        if (cautions.Count > 0)
        {
            return new Verdict(VerdictLevel.Caution, VerdictReason.DirectNextToOthers) { Mode = frames.Mode, Overlays = cautions };
        }

        var reason = input.ModuleCoverage switch
        {
            ModuleCoverage.Full => VerdictReason.Direct,
            ModuleCoverage.Partial => VerdictReason.DirectStartedEarlier,
            _ => VerdictReason.DirectLibrariesUnknown,
        };
        return new Verdict(VerdictLevel.Clear, reason) { Mode = frames.Mode };
    }

    private static Verdict Detour(DiagnosisInput input, ActiveGame game, SwapChainView frames)
    {
        // During a switch the dominant mode can still be a clean one; name the problem, not the majority.
        var mode = PresentModes.Describe(frames.Mode);
        var causes = FindCauses(input, game, frames, mode);
        return new Verdict(VerdictLevel.Detour, mode.IsClean ? VerdictReason.PartlyComposed : VerdictReason.Composed)
        {
            Mode = frames.Mode,
            DirtyShare = 1 - frames.CleanShare,
            Causes = causes.Count > 0 ? causes : [new Cause(CauseKind.Unknown)],
        };
    }

    private static List<Cause> FindCauses(DiagnosisInput input, ActiveGame game, SwapChainView frames, PresentModeInfo mode)
    {
        // An accepted window counts too: the user may tolerate it, Windows still has to compose it. Shell windows come
        // and go all the time, so they are blamed only when nothing else lies above the game.
        var windows = input.Overlays.Where(overlay => overlay.Kind == OverlayKind.WindowAbove).ToList();
        bool onlyShell = windows.All(window => window.IsMinor);
        var causes = windows
            .Where(window => onlyShell || !window.IsMinor)
            .Select(window => new Cause(CauseKind.WindowAbove, window))
            .ToList();

        if (causes.Count > 0 && input.Switches.MultiplaneOverlayDisabled)
        {
            causes.Add(new Cause(CauseKind.MultiplaneOverlayDisabled));
        }

        if (game.FilledMonitors == 0)
        {
            causes.Add(new Cause(CauseKind.Windowed));
        }
        else if (game.FilledMonitors > 1)
        {
            causes.Add(new Cause(CauseKind.SpansMonitors, Monitors: game.FilledMonitors));
        }

        if (mode.Model == PresentModel.Blt)
        {
            causes.Add(new Cause((frames.Runtime, input.Switches.WindowedGameOptimizations) switch
            {
                (PresentRuntime.Other, _) => CauseKind.VulkanOrOpenGl,
                (PresentRuntime.D3D9, _) => CauseKind.Direct3D9,
                (_, not true) => CauseKind.WindowedOptimizationsOff,
                _ => CauseKind.WindowedOptimizationsHadNoEffect,
            }));
        }

        return causes;
    }
}
