using System.Globalization;
using System.Text;
using FlipGuard.App.Localization;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App.Logs;

/// <summary>All games as one table, a line per game with the newest first.</summary>
internal static class GameTable
{
    /// <param name="regional">
    /// The regional settings of Windows. Excel splits columns and reads numbers the way they say, so a table with commas
    /// would end up in a single column on a Polish or German PC.
    /// </param>
    public static string Build(IEnumerable<SessionRecord> sessions, Texts text, CultureInfo regional)
    {
        ArgumentNullException.ThrowIfNull(regional);
        string separator = regional.TextInfo.ListSeparator;
        var table = new StringBuilder();
        void Row(IEnumerable<string> cells) => table.AppendJoin(separator, cells.Select(cell => Escape(cell, separator))).AppendLine();

        Row(text.TableColumns);
        foreach (var session in sessions)
        {
            Row(CellsOf(session, text, regional));
        }

        return table.ToString();
    }

    private static string[] CellsOf(SessionRecord session, Texts text, CultureInfo regional)
    {
        string Number(double? value, string format) => value?.ToString(format, regional) ?? "";
        string Percent(double? share) => Number(share is { } value ? Math.Floor(value * 1000) / 10 : null, "0.0");
        var (start, pacing, display) = (session.StartedAt.ToLocalTime(), session.Pacing, session.Display);
        return
        [
            start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            start.ToString("HH:mm", CultureInfo.InvariantCulture),
            session.Game,
            Number(session.MeasuredSeconds / 60, "0.0"),
            Number(pacing?.AverageFps ?? session.AverageFps, "0.0"),
            Number(pacing?.OnePercentLow, "0.0"),
            Number(pacing?.PointOnePercentLow, "0.0"),
            Number(pacing?.LongestMs, "0.0"),
            Number(pacing?.JitterMs, "0.00"),
            Number(pacing?.LatencyMs, "0.0"),
            Number(pacing?.Hitches, "0"),
            text.ModeLabel(session.MainMode),
            Percent(session.DirectShare),
            Percent(session.VrrShare),
            text.OverlayNames(session),
            display?.Name ?? "",
            display is null ? "" : $"{display.Width} × {display.Height}",
            Number(display?.RefreshHz, "0"),
            session.Rating switch
            {
                ImageRating.Sharp => text.Sharp,
                ImageRating.Bad => text.Bad,
                _ => "",
            },
        ];
    }

    private static string Escape(string cell, string separator)
    {
        // A cell that starts like a formula would be run by Excel, and program names are not under our control.
        string safe = cell.Length > 0 && cell[0] is '=' or '+' or '-' or '@' ? "'" + cell : cell;
        return safe.Contains(separator, StringComparison.Ordinal) || safe.AsSpan().IndexOfAny('"', '\n', '\r') >= 0
            ? $"\"{safe.Replace("\"", "\"\"", StringComparison.Ordinal)}\""
            : safe;
    }
}
