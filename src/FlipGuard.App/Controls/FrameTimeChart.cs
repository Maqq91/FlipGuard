using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using FlipGuard.App.Localization;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App.Controls;

/// <summary>
/// Frame times of the last minute. The line is a typical frame, the bars reach up to the longest frame of each half
/// second. An even game draws a flat line with short bars.
/// </summary>
internal sealed class FrameTimeChart : Control
{
    public static readonly StyledProperty<IReadOnlyList<FramePulse>> PulseProperty =
        AvaloniaProperty.Register<FrameTimeChart, IReadOnlyList<FramePulse>>(nameof(Pulse), []);

    public static readonly StyledProperty<double> NowProperty = AvaloniaProperty.Register<FrameTimeChart, double>(nameof(Now));
    public static readonly StyledProperty<Texts> TextProperty = AvaloniaProperty.Register<FrameTimeChart, Texts>(nameof(Text), Texts.English);
    public static readonly StyledProperty<IBrush?> LineBrushProperty = AvaloniaProperty.Register<FrameTimeChart, IBrush?>(nameof(LineBrush));
    public static readonly StyledProperty<IBrush?> BarBrushProperty = AvaloniaProperty.Register<FrameTimeChart, IBrush?>(nameof(BarBrush));
    public static readonly StyledProperty<IBrush?> HitchBrushProperty = AvaloniaProperty.Register<FrameTimeChart, IBrush?>(nameof(HitchBrush));
    public static readonly StyledProperty<IBrush?> GridBrushProperty = AvaloniaProperty.Register<FrameTimeChart, IBrush?>(nameof(GridBrush));
    public static readonly StyledProperty<IBrush?> TextBrushProperty = AvaloniaProperty.Register<FrameTimeChart, IBrush?>(nameof(TextBrush));
    public static readonly StyledProperty<FontFamily> FontFamilyProperty = AvaloniaProperty.Register<FrameTimeChart, FontFamily>(nameof(FontFamily), FontFamily.Default);

    private const double LabelWidth = 84;
    private const double PlotTop = 8;
    private const double PlotHeight = 96;
    private const double AxisHeight = 24;
    private const int MostGridLines = 4;

    /// <summary>Half-second ticks are never exactly half a second apart. A longer distance is a pause.</summary>
    private const double LongestGap = 1.2;

    private static readonly double[] GridSteps = [0.5, 1, 2, 5, 10, 20, 50, 100, 200, 500];
    private static readonly double Length = SessionRecorder.PulseLength.TotalSeconds;

    static FrameTimeChart() => AffectsRender<FrameTimeChart>(
        PulseProperty, NowProperty, TextProperty, LineBrushProperty, BarBrushProperty, HitchBrushProperty, GridBrushProperty, TextBrushProperty);

    public IReadOnlyList<FramePulse> Pulse
    {
        get => GetValue(PulseProperty);
        set => SetValue(PulseProperty, value);
    }

    /// <summary>Right edge of the chart, in seconds since the session started.</summary>
    public double Now
    {
        get => GetValue(NowProperty);
        set => SetValue(NowProperty, value);
    }

    public Texts Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public IBrush? LineBrush
    {
        get => GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    public IBrush? BarBrush
    {
        get => GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    public IBrush? HitchBrush
    {
        get => GetValue(HitchBrushProperty);
        set => SetValue(HitchBrushProperty, value);
    }

    public IBrush? GridBrush
    {
        get => GetValue(GridBrushProperty);
        set => SetValue(GridBrushProperty, value);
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

    private double PlotWidth => Math.Max(1, Bounds.Width - LabelWidth);

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 300 : availableSize.Width, PlotTop + PlotHeight + AxisHeight);

    public override void Render(DrawingContext context)
    {
        // Transparent fill makes the whole chart, not only the bars, react to the pointer.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        double highest = Pulse.Count == 0 ? 1 : Pulse.Max(point => point.LongestMs);
        double step = GridSteps.FirstOrDefault(candidate => highest / candidate <= MostGridLines, GridSteps[^1]);
        double top = Math.Max(1, Math.Ceiling(highest / step)) * step;

        var grid = new Pen(GridBrush, 1);
        for (double value = 0; value <= top; value += step)
        {
            double y = Y(value, top);
            context.DrawLine(grid, new Point(LabelWidth, y), new Point(Bounds.Width, y));
            DrawLabel(context, value.ToString("0.# ms", Text.Culture), y);
        }

        double axis = PlotTop + PlotHeight + (AxisHeight / 2) + 2;
        context.DrawText(Label(Text.SecondsAgo((int)Length)), new Point(LabelWidth, axis - 8));
        var now = Label(Text.JustNow);
        context.DrawText(now, new Point(Bounds.Width - now.Width, axis - 8));

        foreach (var point in Pulse)
        {
            var bar = new Pen(point.IsHitch ? HitchBrush : BarBrush, 3);
            context.DrawLine(bar, new Point(X(point.At), Y(point.UsualMs, top)), new Point(X(point.At), Y(point.LongestMs, top)));
        }

        DrawLine(context, top);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        double x = e.GetPosition(this).X;
        var nearest = Pulse.MinBy(point => Math.Abs(X(point.At) - x));
        ToolTip.SetTip(this, nearest is null ? null : Text.FrameTimePoint(nearest));
    }

    private void DrawLine(DrawingContext context, double top)
    {
        var line = new StreamGeometry();
        using (var figure = line.Open())
        {
            for (int i = 0; i < Pulse.Count; i++)
            {
                var point = new Point(X(Pulse[i].At), Y(Pulse[i].UsualMs, top));
                if (i > 0 && Pulse[i].At - Pulse[i - 1].At <= LongestGap)
                {
                    figure.LineTo(point);
                    continue;
                }

                if (i > 0)
                {
                    figure.EndFigure(isClosed: false);
                }

                // The line to itself makes a dot of a point that has no neighbors. Otherwise it would not be drawn at all.
                figure.BeginFigure(point, isFilled: false);
                figure.LineTo(point);
            }

            if (Pulse.Count > 0)
            {
                figure.EndFigure(isClosed: false);
            }
        }

        context.DrawGeometry(null, new Pen(LineBrush, 2, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), line);
    }

    private double X(double at) => LabelWidth + ((1 - ((Now - at) / Length)) * PlotWidth);

    private static double Y(double milliseconds, double top) => PlotTop + ((1 - (milliseconds / top)) * PlotHeight);

    private void DrawLabel(DrawingContext context, string text, double centerY)
    {
        var label = Label(text);
        context.DrawText(label, new Point(0, centerY - (label.Height / 2)));
    }

    private FormattedText Label(string text) => new(
        text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily), 13, TextBrush);
}
