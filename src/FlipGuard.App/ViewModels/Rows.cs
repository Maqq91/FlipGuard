using FlipGuard.App.Localization;
using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App.ViewModels;

internal sealed record CauseRow(string Title, string Advice)
{
    public static CauseRow From(Cause cause, Texts text) =>
        new(text.CauseTitle(cause.Kind, cause.Overlay?.Name, cause.Monitors), text.CauseAdvice(cause));
}

internal sealed record OverlayRow(string Key, string Name, string Detail, string Advice, string ToggleText, bool IsAccepted, bool IsMinor)
{
    public bool NeedsAttention => !IsAccepted && !IsMinor;

    public bool CanToggle => !IsMinor;

    public static OverlayRow From(OverlayFinding finding, Texts text) => new(
        finding.Key,
        finding.Name,
        text.Describe(finding.Evidence),
        text.Advice(finding),
        finding.IsAccepted ? text.WarnAgain : text.Accept,
        finding.IsAccepted,
        finding.IsMinor);
}

internal sealed record GuardRow(string Id, string Name, string Current, string Hint, bool IsWatched, GuardStatus Status)
{
    public bool IsBad => Status == GuardStatus.Bad;

    public bool ShowsHint => Status is GuardStatus.Bad or GuardStatus.Unknown;

    public static GuardRow From(GuardResult result, Texts text) => new(
        result.Id,
        text.SettingName(result.Id),
        text.SettingState(result.Id, result.Reading),
        result.Status == GuardStatus.Unknown ? text.SwitchNotFoundHint : text.SettingAdvice(result.Id),
        result.IsWatched,
        result.Status);
}

internal sealed record FactRow(string Name, string Value, string Meaning)
{
    public static FactRow From(SystemFact fact, Texts text) => new(text.FactName(fact.Id), text.FactValue(fact), text.FactMeaning(fact.Id));
}

internal sealed record EventRow(string Time, string Text);

/// <summary>An entry of the list with open programs.</summary>
internal sealed record ProgramRow(string Process, string Name)
{
    public static ProgramRow From(OpenProgram program) => new(
        program.Process,
        program.Title.Length == 0 || ProcessNames.Same(program.Title, program.Process) ? program.Process : $"{program.Title} ({program.Process})");
}

internal sealed record FactorRow(string Description, string Bad, string Sharp)
{
    public static FactorRow From(SessionFactor factor, Texts text) => new(
        text.Describe(factor.Trait),
        text.CountOf(factor.BadWith, factor.BadTotal),
        text.CountOf(factor.SharpWith, factor.SharpTotal));
}

internal sealed record ContrastLine(string Name, string With, string Without);

/// <summary>One overlay in one game, as a small table. Lines without a number on either side are left out.</summary>
internal sealed record ContrastRow(string Title, string With, string Without, IReadOnlyList<ContrastLine> Lines)
{
    public static ContrastRow From(OverlayContrast contrast, Texts text)
    {
        var (with, without) = (contrast.With, contrast.Without);
        var lines = new List<ContrastLine>();
        void Add(string name, double? left, double? right, string format)
        {
            if (left is { } a && right is { } b)
            {
                lines.Add(new ContrastLine(name, a.ToString(format, text.Culture), b.ToString(format, text.Culture)));
            }
        }

        Add(text.FpsAverage, with.Fps, without.Fps, "0");
        Add(text.LowFps, with.OnePercentLow, without.OnePercentLow, "0");
        Add(text.LowestFps, with.PointOnePercentLow, without.PointOnePercentLow, "0");
        Add(text.Jitter, with.JitterMs, without.JitterMs, "0.00 ms");
        Add(text.Latency, with.LatencyMs, without.LatencyMs, "0.0 ms");
        Add(text.HitchesPerHour, with.HitchesPerHour, without.HitchesPerHour, "0");
        lines.Add(new ContrastLine(text.StraightShare, text.Percent(with.DirectShare), text.Percent(without.DirectShare)));
        if (with.VrrShare is { } vrr && without.VrrShare is { } otherVrr)
        {
            lines.Add(new ContrastLine(text.VrrShare, text.Percent(vrr), text.Percent(otherVrr)));
        }

        return new ContrastRow(text.ContrastTitle(contrast), text.With(with), text.Without(without), lines);
    }
}

internal sealed record SessionRow(SessionRecord Session, Texts Text)
{
    public string When => $"{Session.StartedAt.ToLocalTime().ToString("d MMM, HH:mm", Text.Culture)}, {Texts.Length(Session.MeasuredSeconds)}";

    public string Game => Session.Game;

    /// <summary>Sessions from version 1.0 have only the average.</summary>
    public string Rates => Session.Pacing is { } pacing ? Text.Rates(pacing) : Text.Average(Session.AverageFps);

    public string Evenness => Session.Pacing is { } pacing ? Text.Evenness(pacing) : "";

    public string Mode => $"{Text.ModeLabel(Session.MainMode)}, {Text.Straight(Session.DirectShare)}, {Text.OverlayNames(Session)}";

    public IReadOnlyList<TimelineSegment> Timeline => Session.Timeline;

    public double Duration => Session.Timeline.Count == 0 ? 0 : Session.Timeline[^1].End;

    public DateTimeOffset StartedAt => Session.StartedAt.ToLocalTime();

    public bool IsSharp => Session.Rating == ImageRating.Sharp;

    public bool IsBad => Session.Rating == ImageRating.Bad;

    public string Summary => Text.Summary(Session, AppVersion.Short);
}
