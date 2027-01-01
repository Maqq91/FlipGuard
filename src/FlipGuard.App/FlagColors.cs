using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using FlipGuard.Core.Diagnosis;

namespace FlipGuard.App;

/// <summary>
/// Track flags: green for a clear track, yellow for something beside it, red when frames are stopped and sent through DWM.
/// The green is dark on purpose. It is the normal state and shines next to a game all evening; the others have to stand out.
/// </summary>
internal static class FlagColors
{
    private static readonly ImmutableSolidColorBrush Green = new(Color.Parse("#1B6B45"));
    private static readonly ImmutableSolidColorBrush Yellow = new(Color.Parse("#F0B429"));
    private static readonly ImmutableSolidColorBrush Red = new(Color.Parse("#C8372B"));
    private static readonly ImmutableSolidColorBrush Slate = new(Color.Parse("#474D52"));
    private static readonly ImmutableSolidColorBrush LightInk = new(Color.Parse("#FFFFFF"));
    private static readonly ImmutableSolidColorBrush DarkInk = new(Color.Parse("#1A1C1E"));

    public static IValueConverter Field { get; } = new FuncValueConverter<VerdictLevel, IBrush>(FieldOf);

    public static IValueConverter Ink { get; } = new FuncValueConverter<VerdictLevel, IBrush>(InkOf);

    public static IImmutableSolidColorBrush FieldOf(VerdictLevel level) => level switch
    {
        VerdictLevel.Clear => Green,
        VerdictLevel.Caution or VerdictLevel.Drifted or VerdictLevel.NoData or VerdictLevel.NotReady => Yellow,
        VerdictLevel.Detour => Red,
        _ => Slate,
    };

    public static IImmutableSolidColorBrush InkOf(VerdictLevel level) =>
        ReferenceEquals(FieldOf(level), Yellow) ? DarkInk : LightInk;
}
