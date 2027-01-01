using System.Globalization;
using System.Text;
using FlipGuard.App.Localization;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App.Logs;

/// <summary>One game as a text file: the frame rates first, details below, and every minute of the game at the end.</summary>
internal static class GameReport
{
    private const string Margin = "  ";

    public static string Build(SessionRecord session, Texts text)
    {
        var start = session.StartedAt.ToLocalTime();
        var report = new Report();
        report.Text(session.Game);
        report.Text(text.LogPeriod(start, session.EndedAt.ToLocalTime(), session.MeasuredSeconds));

        string Number(double value, string format) => value.ToString(format, text.Culture);
        report.Section(text.LogFps);
        report.Line(text.LogAverage, Number(session.Pacing?.AverageFps ?? session.AverageFps, "0.0"));
        if (session.Pacing is { } pacing)
        {
            report.Line(text.LowFps, Number(pacing.OnePercentLow, "0.0"), text.LowFpsHint);
            if (pacing.PointOnePercentLow is { } lowest)
            {
                report.Line(text.LowestFps, Number(lowest, "0.0"), text.LowestFpsHint);
            }

            report.Section(text.LogFrames);
            report.Line(text.LogLongest, Number(pacing.LongestMs, "0.0 ms"));
            report.Line(text.Hitches, Number(pacing.Hitches, "N0"), text.HitchesHint(null));
            report.Line(text.Jitter, Number(pacing.JitterMs, "0.00 ms"), text.JitterHint);
            if (pacing.LatencyMs is { } latency)
            {
                report.Line(text.Latency, Number(latency, "0.0 ms"), text.LatencyHint);
            }
        }
        else
        {
            report.Text(Margin + text.LogNotMeasured);
        }

        report.Section(text.LogWay);
        report.Line(text.LogMode, text.ModeLabel(session.MainMode));
        report.Line(text.StraightShare, text.Percent(session.DirectShare));
        if (session.VrrShare is { } vrr)
        {
            report.Line(text.VrrShare, text.LogShare(vrr));
        }

        if (session.InRefreshRangeShare is { } inside)
        {
            report.Line(text.LogInsideRange, text.LogShare(inside));
        }

        if (session.Display is { } display)
        {
            report.Line(text.LogMonitor, $"{display.Name}, {display.Width} × {display.Height}, {Number(display.RefreshHz, "0")} Hz, {display.Connection}");
        }

        if (session.Rating is { } rating)
        {
            report.Line(text.LogRating, rating == ImageRating.Sharp ? text.Sharp : text.Bad);
        }

        report.Section(text.NextToTheGame);
        foreach (var overlay in session.Overlays.OrderByDescending(overlay => overlay.Seconds))
        {
            // Long names would push every value to the right, so these lines stay out of the columns.
            string what = text.Describe(new SessionTrait(TraitOf(overlay.Kind), overlay.Name));
            report.Text($"{Margin}{what}, {text.LogShare(Math.Min(1, overlay.Seconds / session.MeasuredSeconds))}");
        }

        if (session.Overlays.Count == 0)
        {
            report.Text(Margin + text.NoOverlays);
        }

        if (session.Events.Count > 0)
        {
            report.Section(text.LogHappened);
            foreach (var entry in session.Events)
            {
                report.Text($"{Margin}{start.AddSeconds(entry.At):HH:mm:ss}  {text.Describe(entry)}");
            }
        }

        if (session.Minutes.Count > 1)
        {
            report.Section(text.LogMinutes);
            string[] titles = [text.LogTime, text.LogAverage, text.LowFps, text.LowestFps, text.LogLongest, text.Hitches];
            void Row(string[] cells) => report.Text(Margin + string.Join("  ", cells.Select((cell, i) => cell.PadLeft(Math.Max(6, titles[i].Length)))));
            Row(titles);
            foreach (var (at, minute) in session.Minutes)
            {
                Row(
                [
                    start.AddSeconds(at).ToString("HH:mm", CultureInfo.InvariantCulture),
                    Number(minute.AverageFps, "0.0"),
                    Number(minute.OnePercentLow, "0.0"),
                    minute.PointOnePercentLow is { } low ? Number(low, "0.0") : "",
                    Number(minute.LongestMs, "0.0 ms"),
                    Number(minute.Hitches, "N0"),
                ]);
            }
        }

        return report.Build();
    }

    internal static TraitKind TraitOf(OverlayKind kind) => kind switch
    {
        OverlayKind.WindowAbove => TraitKind.WindowAbove,
        OverlayKind.LoadedIntoGame => TraitKind.LoadedIntoGame,
        OverlayKind.DrawsOnGpu => TraitKind.DrawsOnGpu,
        _ => TraitKind.RunsInBackground,
    };

    /// <summary>Lines up names, values and explanations in columns, whatever the length of the translated names.</summary>
    private sealed class Report
    {
        private readonly List<(string Name, string? Value, string Note)> _lines = [];

        public void Text(string line) => _lines.Add((line, null, ""));

        public void Section(string title)
        {
            Text("");
            Text(title);
        }

        public void Line(string name, string value, string note = "") => _lines.Add((Margin + name, value, note));

        public string Build()
        {
            int names = _lines.Where(line => line.Value is not null).Max(line => line.Name.Length) + 3;
            int values = _lines.Where(line => line.Note.Length > 0).Select(line => line.Value!.Length).DefaultIfEmpty(0).Max() + 3;
            var text = new StringBuilder();
            foreach (var (name, value, note) in _lines)
            {
                text.AppendLine(value is null ? name : (name.PadRight(names) + value.PadRight(values) + note).TrimEnd());
            }

            return text.ToString();
        }
    }
}
