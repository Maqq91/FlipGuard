using FlipGuard.Core.Desktop;

namespace FlipGuard.Core.Sessions;

/// <summary>Several sessions as one, every number weighted by measured time. Null means that no session has it.</summary>
public sealed record SessionNumbers(
    int Sessions,
    double Seconds,
    double Fps,
    double DirectShare,
    double? VrrShare,
    double? OnePercentLow,
    double? PointOnePercentLow,
    double? JitterMs,
    double? LatencyMs,
    double? HitchesPerHour)
{
    public static SessionNumbers Of(IReadOnlyList<SessionRecord> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        double? Average(Func<SessionRecord, double?> read)
        {
            var known = sessions.Where(session => read(session) is not null).ToList();
            double seconds = known.Sum(session => session.MeasuredSeconds);
            return seconds > 0 ? known.Sum(session => read(session)!.Value * session.MeasuredSeconds) / seconds : null;
        }

        return new SessionNumbers(
            sessions.Count,
            sessions.Sum(session => session.MeasuredSeconds),
            Average(session => session.AverageFps) ?? 0,
            Average(session => session.DirectShare) ?? 0,
            Average(session => session.VrrShare),
            Average(session => session.Pacing?.OnePercentLow),
            Average(session => session.Pacing?.PointOnePercentLow),
            Average(session => session.Pacing?.JitterMs),
            Average(session => session.Pacing?.LatencyMs),
            Average(session => session.Pacing is { } pacing ? pacing.Hitches * 3600 / session.MeasuredSeconds : null));
    }
}

/// <summary>Sessions of one game with and without one overlay, side by side.</summary>
public sealed record OverlayContrast(string Game, string Overlay, SessionNumbers With, SessionNumbers Without)
{
    /// <summary>Less than this is a few rounds in a menu, not a measurement.</summary>
    public const double FewestSeconds = 180;

    private const int MaximumContrasts = 3;
    private const double MostOfTheTime = 0.8;

    /// <summary>
    /// Finds overlays that ran in some sessions of a game and not in others. Only sessions at the same resolution and
    /// refresh rate are put next to each other. Different matches are no lab test, so the app says how much was played.
    /// </summary>
    public static IReadOnlyList<OverlayContrast> Find(IReadOnlyList<SessionRecord> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        return [.. sessions
            .GroupBy(session => (Game: session.Game.ToUpperInvariant(), session.Display?.Width, session.Display?.Height, session.Display?.RefreshHz))
            .SelectMany(group => ContrastsIn([.. group]))
            .OrderByDescending(contrast => Math.Min(contrast.With.Seconds, contrast.Without.Seconds))
            .ThenBy(contrast => contrast.Overlay, StringComparer.Ordinal)
            .Take(MaximumContrasts)];
    }

    private static IEnumerable<OverlayContrast> ContrastsIn(List<SessionRecord> sessions) => sessions
        .SelectMany(session => session.Overlays.Select(overlay => overlay.Name))
        .Distinct(ProcessNames.Comparer)
        .Select(name => new OverlayContrast(
            sessions[0].Game,
            name,
            SessionNumbers.Of([.. sessions.Where(session => ShareOf(session, name) >= MostOfTheTime)]),
            SessionNumbers.Of([.. sessions.Where(session => ShareOf(session, name) == 0)])))
        .Where(contrast => contrast.With.Seconds >= FewestSeconds && contrast.Without.Seconds >= FewestSeconds);

    private static double ShareOf(SessionRecord session, string overlay) => session.Overlays
        .Where(seen => ProcessNames.Comparer.Equals(seen.Name, overlay))
        .Select(seen => seen.Seconds / session.MeasuredSeconds)
        .DefaultIfEmpty(0)
        .Max();
}
