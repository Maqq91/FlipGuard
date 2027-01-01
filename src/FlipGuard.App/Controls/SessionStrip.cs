using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using FlipGuard.App.Localization;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App.Controls;

/// <summary>
/// A session as a two-lane strip: the upper lane while frames went straight to the display, the lower one while they went
/// through DWM, nothing while the game was in the background. Position carries the state, colour only underlines it.
/// </summary>
internal sealed class SessionStrip : Control
{
    public static readonly StyledProperty<IReadOnlyList<TimelineSegment>> TimelineProperty =
        AvaloniaProperty.Register<SessionStrip, IReadOnlyList<TimelineSegment>>(nameof(Timeline), []);

    public static readonly StyledProperty<double> DurationProperty = AvaloniaProperty.Register<SessionStrip, double>(nameof(Duration));
    public static readonly StyledProperty<DateTimeOffset> StartProperty = AvaloniaProperty.Register<SessionStrip, DateTimeOffset>(nameof(Start));
    public static readonly StyledProperty<Texts> TextProperty = AvaloniaProperty.Register<SessionStrip, Texts>(nameof(Text), Texts.English);
    public static readonly StyledProperty<bool> IsCompactProperty = AvaloniaProperty.Register<SessionStrip, bool>(nameof(IsCompact));
    public static readonly StyledProperty<IBrush?> DirectBrushProperty = AvaloniaProperty.Register<SessionStrip, IBrush?>(nameof(DirectBrush));
    public static readonly StyledProperty<IBrush?> DetourBrushProperty = AvaloniaProperty.Register<SessionStrip, IBrush?>(nameof(DetourBrush));
    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<SessionStrip, IBrush?>(nameof(TextBrush));
    public static readonly StyledProperty<FontFamily> FontFamilyProperty = AvaloniaProperty.Register<SessionStrip, FontFamily>(nameof(FontFamily), FontFamily.Default);

    private const double LabelWidth = 84;
    private const double Bar = 10;
    private const double CompactBar = 5;

    /// <summary>A detour of one second in a three-hour session still has to be visible.</summary>
    private const double NarrowestDetour = 3;

    static SessionStrip()
    {
        AffectsRender<SessionStrip>(TimelineProperty, DurationProperty, StartProperty, TextProperty, DirectBrushProperty, DetourBrushProperty, TextBrushProperty);
        AffectsMeasure<SessionStrip>(IsCompactProperty);
    }

    public IReadOnlyList<TimelineSegment> Timeline
    {
        get => GetValue(TimelineProperty);
        set => SetValue(TimelineProperty, value);
    }

    public double Duration
    {
        get => GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    public DateTimeOffset Start
    {
        get => GetValue(StartProperty);
        set => SetValue(StartProperty, value);
    }

    public Texts Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    /// <summary>Without lane names and times, for the session list.</summary>
    public bool IsCompact
    {
        get => GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    public IBrush? DirectBrush
    {
        get => GetValue(DirectBrushProperty);
        set => SetValue(DirectBrushProperty, value);
    }

    public IBrush? DetourBrush
    {
        get => GetValue(DetourBrushProperty);
        set => SetValue(DetourBrushProperty, value);
    }

    public IBrush? TextBrush
    {
        get => GetValue(TextBrushProperty);
        set => SetValue(TextBrushProperty, value);
    }

    public FontFamily FontFamily
    {
        get => GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    private double PlotLeft => IsCompact ? 0 : LabelWidth;

    private double PlotWidth => Math.Max(1, Bounds.Width - PlotLeft);

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width, IsCompact ? 14 : 62);

    public override void Render(DrawingContext context)
    {
        // Transparent fill makes the whole strip, not only the bars, react to the pointer.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        double bar = IsCompact ? CompactBar : Bar;
        double upper = IsCompact ? 1 : 4, lower = IsCompact ? 8 : 24;

        if (!IsCompact)
        {
            DrawLabel(context, Text.RouteStraight, 0, upper + (bar / 2));
            DrawLabel(context, Text.RouteThroughDwm, 0, lower + (bar / 2));
        }

        if (Duration <= 0)
        {
            return;
        }

        foreach (var segment in Timeline)
        {
            double x = PlotLeft + (segment.Start / Duration * PlotWidth);
            double width = segment.Length / Duration * PlotWidth;
            if (segment.Route == Route.Direct)
            {
                context.FillRectangle(DirectBrush ?? Brushes.Gray, new Rect(x, upper, Math.Max(1, width), bar), 2);
            }
            else if (segment.Route == Route.Detour)
            {
                context.FillRectangle(DetourBrush ?? Brushes.Red, new Rect(x, lower, Math.Max(NarrowestDetour, width), bar), 2);
            }
        }

        if (!IsCompact)
        {
            DrawLabel(context, Start.ToString("HH:mm", CultureInfo.InvariantCulture), PlotLeft, 51);
            var end = Label(Start.AddSeconds(Duration).ToString("HH:mm", CultureInfo.InvariantCulture));
            context.DrawText(end, new Point(Bounds.Width - end.Width, 51 - (end.Height / 2)));
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        double at = (e.GetPosition(this).X - PlotLeft) / PlotWidth * Duration;
        var segment = Timeline.FirstOrDefault(candidate => at >= candidate.Start && at <= candidate.End);
        ToolTip.SetTip(this, segment is null ? null : DescribeSegment(segment));
    }

    private string DescribeSegment(TimelineSegment segment)
    {
        var length = TimeSpan.FromSeconds(segment.Length);
        string duration = length.TotalMinutes >= 1 ? $"{(int)length.TotalMinutes} min {length.Seconds} s" : $"{Math.Max(1, length.Seconds)} s";
        return $"{Start.AddSeconds(segment.Start):HH:mm:ss}, {Text.Describe(segment.Route)}, {duration}";
    }

    private void DrawLabel(DrawingContext context, string text, double x, double centerY)
    {
        var label = Label(text);
        context.DrawText(label, new Point(x, centerY - (label.Height / 2)));
    }

    private FormattedText Label(string text) => new(
        text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily), 13, TextBrush);
}
