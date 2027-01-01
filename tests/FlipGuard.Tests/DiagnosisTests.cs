using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;

namespace FlipGuard.Tests;

public sealed class VerdictEngineTests
{
    private static readonly SensorStatus Running = new(SensorState.Running, SensorNote.MeasuringFrames);

    private static DiagnosisInput Input(
        SwapChainView? frames,
        ActiveGame? game = null,
        IReadOnlyList<OverlayFinding>? overlays = null,
        SensorStatus? sensor = null,
        ModuleCoverage coverage = ModuleCoverage.Full,
        SystemSwitches? switches = null) =>
        new(game ?? Make.Game(), frames, overlays ?? [], sensor ?? Running, coverage, switches ?? new SystemSwitches(false, true), []);

    private static CauseKind[] CausesOf(DiagnosisInput input) => [.. VerdictEngine.Evaluate(input).Causes.Select(cause => cause.Kind)];

    [Theory]
    [InlineData(PresentMode.HardwareIndependentFlip)]
    [InlineData(PresentMode.HardwareComposedIndependentFlip)]
    [InlineData(PresentMode.HardwareLegacyFlip)]
    public void Direct_modes_are_clear(PresentMode mode) =>
        Assert.Equal(VerdictLevel.Clear, VerdictEngine.Evaluate(Input(Make.Frames(mode, 1))).Level);

    [Theory]
    [InlineData(PresentMode.HardwareLegacyCopy)]
    [InlineData(PresentMode.ComposedFlip)]
    [InlineData(PresentMode.ComposedCopyGpu)]
    [InlineData(PresentMode.ComposedCopyCpu)]
    public void Composed_and_copied_modes_are_a_detour_with_a_cause(PresentMode mode)
    {
        var verdict = VerdictEngine.Evaluate(Input(Make.Frames(mode, 0)));
        Assert.Equal((VerdictLevel.Detour, VerdictReason.Composed, mode), (verdict.Level, verdict.Reason, verdict.Mode));
        Assert.NotEmpty(verdict.Causes);
    }

    [Fact]
    public void A_few_composed_frames_are_tolerated_but_a_tenth_is_not()
    {
        Assert.Equal(VerdictLevel.Clear, VerdictEngine.Evaluate(Input(Make.Frames(PresentMode.HardwareIndependentFlip, 0.97))).Level);
        var partial = VerdictEngine.Evaluate(Input(Make.Frames(PresentMode.HardwareIndependentFlip, 0.9)));
        Assert.Equal(VerdictLevel.Detour, partial.Level);
        Assert.Equal(VerdictReason.PartlyComposed, partial.Reason);
        Assert.Equal(0.1, partial.DirtyShare, 3);
    }

    [Fact]
    public void No_measurement_is_never_shown_as_clean()
    {
        var failed = SensorStatus.Failed(SensorNote.NeedsAdministrator);
        Assert.Equal(VerdictLevel.NoData, VerdictEngine.Evaluate(Input(null, sensor: failed)).Level);
        Assert.Equal(failed, VerdictEngine.Evaluate(Input(null, sensor: failed)).Sensor);
        Assert.Equal(VerdictReason.NoFrames, VerdictEngine.Evaluate(Input(null)).Reason);
        Assert.Equal(VerdictReason.NothingDisplayed, VerdictEngine.Evaluate(Input(Make.Frames(PresentMode.HardwareIndependentFlip, 0, displayed: 0))).Reason);
        Assert.Equal(VerdictReason.UnknownMode, VerdictEngine.Evaluate(Input(Make.Frames(PresentMode.Unknown, 0))).Reason);
        Assert.Equal(VerdictLevel.Measuring, VerdictEngine.Evaluate(Input(null, sensor: new SensorStatus(SensorState.Starting, SensorNote.Starting))).Level);
    }

    [Fact]
    public void Unfocused_game_is_paused() =>
        Assert.Equal(VerdictLevel.Paused, VerdictEngine.Evaluate(Input(Make.Frames(PresentMode.ComposedFlip, 0), Make.Game(focused: false))).Level);

    [Fact]
    public void Overlay_on_a_direct_path_is_a_caution_unless_accepted_or_minor()
    {
        var frames = Make.Frames(PresentMode.HardwareIndependentFlip, 1);
        var caution = VerdictEngine.Evaluate(Input(frames, overlays: [Make.Overlay(), Make.Overlay(name: "Shell", minor: true)]));
        Assert.Equal(VerdictLevel.Caution, caution.Level);
        Assert.Equal("Discord", Assert.Single(caution.Overlays).Name);
        Assert.Equal(VerdictLevel.Clear, VerdictEngine.Evaluate(Input(frames, overlays: [Make.Overlay(accepted: true), Make.Overlay(minor: true)])).Level);
    }

    [Fact]
    public void Detour_names_the_window_even_when_it_was_accepted()
    {
        var verdict = VerdictEngine.Evaluate(Input(
            Make.Frames(PresentMode.ComposedFlip, 0),
            overlays: [Make.Overlay(accepted: true)],
            switches: new SystemSwitches(MultiplaneOverlayDisabled: true, true)));
        Assert.Equal("Discord", verdict.Causes[0].Overlay?.Name);
        Assert.Equal([CauseKind.WindowAbove, CauseKind.MultiplaneOverlayDisabled], verdict.Causes.Select(cause => cause.Kind));
    }

    [Fact]
    public void Shell_window_is_blamed_only_when_nothing_else_is_there()
    {
        var shell = Make.Overlay(name: "Windows (explorer)", minor: true);
        string[] Blamed(params OverlayFinding[] overlays) =>
            [.. VerdictEngine.Evaluate(Input(Make.Frames(PresentMode.ComposedFlip, 0), overlays: overlays)).Causes.Select(cause => cause.Overlay!.Name)];

        Assert.Equal(["Windows (explorer)"], Blamed(shell));
        Assert.Equal(["Discord"], Blamed(shell, Make.Overlay()));
    }

    [Fact]
    public void Causes_follow_the_window_shape_and_the_runtime()
    {
        var composed = Make.Frames(PresentMode.ComposedFlip, 0);
        Assert.Equal([CauseKind.Windowed], CausesOf(Input(composed, Make.Game(filled: 0))));
        Assert.Equal([CauseKind.SpansMonitors], CausesOf(Input(composed, Make.Game(filled: 3))));
        Assert.Equal([CauseKind.Unknown], CausesOf(Input(composed)));

        var copied = Make.Frames(PresentMode.ComposedCopyGpu, 0);
        Assert.Equal([CauseKind.WindowedOptimizationsOff], CausesOf(Input(copied, switches: new SystemSwitches(false, null))));
        Assert.Equal([CauseKind.WindowedOptimizationsHadNoEffect], CausesOf(Input(copied)));
        Assert.Equal([CauseKind.VulkanOrOpenGl], CausesOf(Input(Make.Frames(PresentMode.ComposedCopyGpu, 0, PresentRuntime.Other))));
        Assert.Equal([CauseKind.Direct3D9], CausesOf(Input(Make.Frames(PresentMode.ComposedCopyGpu, 0, PresentRuntime.D3D9))));
    }

    [Theory]
    [InlineData(ModuleCoverage.Full, VerdictReason.Direct)]
    [InlineData(ModuleCoverage.Partial, VerdictReason.DirectStartedEarlier)]
    [InlineData(ModuleCoverage.None, VerdictReason.DirectLibrariesUnknown)]
    public void Clear_admits_what_was_not_checked(ModuleCoverage coverage, VerdictReason reason) =>
        Assert.Equal(reason, VerdictEngine.Evaluate(Input(Make.Frames(PresentMode.HardwareIndependentFlip, 1), coverage: coverage)).Reason);

    [Fact]
    public void Drifted_settings_warn_before_the_game()
    {
        var verdict = VerdictEngine.Evaluate(new DiagnosisInput(null, null, [], Running, ModuleCoverage.None, SystemSwitches.Unknown, [GuardInspector.Chrome]));
        Assert.Equal(VerdictLevel.Drifted, verdict.Level);
        Assert.Equal([GuardInspector.Chrome], verdict.Settings);
    }
}

public sealed class VerdictSmootherTests
{
    private static readonly Verdict Clear = new(VerdictLevel.Clear, VerdictReason.Direct);
    private static readonly Verdict Detour = new(VerdictLevel.Detour, VerdictReason.Composed);
    private static readonly Verdict Paused = new(VerdictLevel.Paused, VerdictReason.GameInBackground);

    private readonly ManualTime _time = new();
    private readonly VerdictSmoother _smoother;

    public VerdictSmootherTests() => _smoother = new VerdictSmoother(_time);

    private VerdictLevel After(double seconds, Verdict raw)
    {
        _time.Advance(seconds);
        return _smoother.Apply(raw).Level;
    }

    [Fact]
    public void Settles_after_focus_then_reports()
    {
        Assert.Equal(VerdictLevel.Measuring, After(0, Detour));
        Assert.Equal(VerdictLevel.Measuring, After(2, Detour));
        Assert.Equal(VerdictLevel.Clear, After(1.5, Clear));
        Assert.Equal(VerdictLevel.Paused, After(1, Paused));
        Assert.Equal(VerdictLevel.Measuring, After(1, Detour));
    }

    [Fact]
    public void Remembers_the_cause_while_the_detour_fades_out()
    {
        var named = Detour with { Causes = [new Cause(CauseKind.WindowAbove, Make.Overlay())] };
        var unexplained = Detour with { Causes = [new Cause(CauseKind.Unknown)] };
        After(0, named);
        Assert.Equal(VerdictLevel.Detour, After(4, named));

        _time.Advance(2);
        Assert.Equal(CauseKind.WindowAbove, _smoother.Apply(unexplained).Causes[0].Kind);
        _time.Advance(4);
        Assert.Equal(CauseKind.Unknown, _smoother.Apply(unexplained).Causes[0].Kind);
    }

    [Fact]
    public void Short_flicker_is_ignored_but_a_lasting_change_is_reported()
    {
        After(0, Clear);
        Assert.Equal(VerdictLevel.Clear, After(4, Clear));
        Assert.Equal(VerdictLevel.Clear, After(0.5, Detour));
        Assert.Equal(VerdictLevel.Clear, After(0.5, Clear));
        Assert.Equal(VerdictLevel.Clear, After(0.5, Detour));
        Assert.Equal(VerdictLevel.Clear, After(1, Detour));
        Assert.Equal(VerdictLevel.Detour, After(0.5, Detour));
    }
}

public sealed class RefreshAssessmentTests
{
    private static readonly AppSettings Settings = new();

    private static RefreshRange? Range(double fps, MonitorInfo monitor, AppSettings? settings = null) =>
        RefreshAssessment.For(fps, monitor, settings ?? Settings)?.Range;

    [Theory]
    [InlineData(60, RefreshRange.BelowPulsar)]
    [InlineData(90, RefreshRange.BelowPulsar)]
    [InlineData(91, RefreshRange.InsidePulsar)]
    [InlineData(360, RefreshRange.InsidePulsar)]
    [InlineData(365, RefreshRange.InsidePulsar)]
    [InlineData(700, RefreshRange.AboveRefreshRate)]
    public void Pulsar_works_above_90_FPS_up_to_the_refresh_rate(double fps, RefreshRange expected) =>
        Assert.Equal(expected, Range(fps, Make.Pulsar));

    [Theory]
    [InlineData(75, RefreshRange.BelowPulsar)]
    [InlineData(80, RefreshRange.InsidePulsar)]
    public void Pulsar_range_follows_the_limit_set_on_the_monitor(double fps, RefreshRange expected) =>
        Assert.Equal(expected, Range(fps, Make.Pulsar, Settings with { PulsarLowFps = 75 }));

    [Fact]
    public void Other_monitors_have_no_lower_limit()
    {
        Assert.Equal(RefreshRange.Inside, Range(45, Make.Side));
        Assert.Equal(RefreshRange.AboveRefreshRate, Range(200, Make.Side));
    }

    [Fact]
    public void Users_know_their_monitor_better_than_the_list()
    {
        Assert.Equal(RefreshRange.BelowPulsar, Range(60, Make.Side, Settings with { HasPulsar = true }));
        Assert.Equal(RefreshRange.Inside, Range(60, Make.Pulsar, Settings with { HasPulsar = false }));
    }

    [Theory]
    [InlineData("Acer XB273UF5", true)]
    [InlineData("XB273U F5", true)]
    [InlineData("XG27AQNGV", true)]
    [InlineData("XG27AQDMG", false)]
    public void Pulsar_monitors_are_known_by_name(string name, bool isKnown) => Assert.Equal(isKnown, PulsarMonitors.IsKnown(name));
}
