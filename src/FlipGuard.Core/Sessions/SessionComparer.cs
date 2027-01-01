using System.Globalization;
using FlipGuard.Core.Overlays;

namespace FlipGuard.Core.Sessions;

public enum TraitKind
{
    PresentMode,
    SomeFramesComposed,
    WindowAbove,
    LoadedIntoGame,
    DrawsOnGpu,
    RunsInBackground,
    SettingOn,
    VrrOn,
    VrrPartlyOff,
    InsideRefreshRange,
    OutsideRefreshRange,
    Connection,
    Resolution,
}

/// <summary>Something that was true for a session, for example "Chrome drew through the GPU".</summary>
public readonly record struct SessionTrait(TraitKind Kind, string Subject = "");

/// <summary>A trait with how often it occurred in bad and in sharp sessions.</summary>
public sealed record SessionFactor(SessionTrait Trait, int BadWith, int BadTotal, int SharpWith, int SharpTotal)
{
    public double Contrast => ((double)BadWith / BadTotal) - ((double)SharpWith / SharpTotal);
}

/// <summary>
/// Compares sessions rated as bad with sessions rated as sharp and lists what is more common in the bad ones. This is a
/// hint where to look, not a proof: with a handful of sessions a coincidence looks the same as a cause.
/// </summary>
public static class SessionComparer
{
    private const double MinimumContrast = 0.34;
    private const int MaximumFactors = 6;

    public static IReadOnlyList<SessionFactor> Compare(IReadOnlyList<SessionRecord> sessions)
    {
        ArgumentNullException.ThrowIfNull(sessions);
        var bad = sessions.Where(session => session.Rating == ImageRating.Bad).Select(TraitsOf).ToList();
        var sharp = sessions.Where(session => session.Rating == ImageRating.Sharp).Select(TraitsOf).ToList();
        if (bad.Count == 0 || sharp.Count == 0)
        {
            return [];
        }

        return [.. bad.Concat(sharp)
            .SelectMany(traits => traits)
            .Distinct()
            .Select(trait => new SessionFactor(
                trait,
                bad.Count(traits => traits.Contains(trait)),
                bad.Count,
                sharp.Count(traits => traits.Contains(trait)),
                sharp.Count))
            .Where(factor => factor.Contrast >= MinimumContrast)
            .OrderByDescending(factor => factor.Contrast)
            .ThenBy(factor => factor.Trait.Kind)
            .ThenBy(factor => factor.Trait.Subject, StringComparer.Ordinal)
            .Take(MaximumFactors)];
    }

    private static HashSet<SessionTrait> TraitsOf(SessionRecord session)
    {
        var traits = new HashSet<SessionTrait> { new(TraitKind.PresentMode, session.MainMode.ToString()) };
        if (session.DirectShare < 0.99)
        {
            traits.Add(new(TraitKind.SomeFramesComposed));
        }

        foreach (var overlay in session.Overlays.Where(o => o.Seconds >= 10 || o.Seconds >= session.MeasuredSeconds * 0.05))
        {
            traits.Add(new(
                overlay.Kind switch
                {
                    OverlayKind.WindowAbove => TraitKind.WindowAbove,
                    OverlayKind.LoadedIntoGame => TraitKind.LoadedIntoGame,
                    OverlayKind.DrawsOnGpu => TraitKind.DrawsOnGpu,
                    _ => TraitKind.RunsInBackground,
                },
                overlay.Name));
        }

        traits.UnionWith(session.DriftedSettings.Select(setting => new SessionTrait(TraitKind.SettingOn, setting)));
        if (session.VrrShare is { } vrr)
        {
            traits.Add(new(vrr >= 0.9 ? TraitKind.VrrOn : TraitKind.VrrPartlyOff));
        }

        if (session.InRefreshRangeShare is { } inRange)
        {
            traits.Add(new(inRange >= 0.9 ? TraitKind.InsideRefreshRange : TraitKind.OutsideRefreshRange));
        }

        if (session.Display is { } display)
        {
            traits.Add(new(TraitKind.Connection, $"{display.Name}, {display.Connection}"));
            traits.Add(new(TraitKind.Resolution, string.Create(CultureInfo.InvariantCulture, $"{display.Width} × {display.Height}, {display.RefreshHz:0} Hz")));
        }

        return traits;
    }
}
