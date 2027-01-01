using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using FlipGuard.Core.Diagnosis;

namespace FlipGuard.App.Controls;

/// <summary>
/// Draws the way of a frame from the game to the display like a race track: the straight, and the pit lane through DWM.
/// The lane in use is thick, the other one dashed. Whatever stands in the way is a cone on the straight.
/// </summary>
internal sealed class RouteView : Control
{
    public static readonly StyledProperty<VerdictLevel> LevelProperty = AvaloniaProperty.Register<RouteView, VerdictLevel>(nameof(Level));
    public static readonly StyledProperty<string> GameProperty = AvaloniaProperty.Register<RouteView, string>(nameof(Game), "");
    public static readonly StyledProperty<string> DisplayProperty = AvaloniaProperty.Register<RouteView, string>(nameof(Display), "");
    public static readonly StyledProperty<IReadOnlyList<string>> ObstaclesProperty = AvaloniaProperty.Register<RouteView, IReadOnlyList<string>>(nameof(Obstacles), []);
    public static readonly StyledProperty<IBrush?> InkProperty = AvaloniaProperty.Register<RouteView, IBrush?>(nameof(Ink));
    public static readonly StyledProperty<IBrush?> FieldProperty = AvaloniaProperty.Register<RouteView, IBrush?>(nameof(Field));
    public static readonly StyledProperty<FontFamily> FontFamilyProperty = AvaloniaProperty.Register<RouteView, FontFamily>(nameof(FontFamily), FontFamily.Default);

    private const double Straight = 46;
    private const double PitLane = 112;
    private const double Node = 11;
    private const double Lane = 9;

    static RouteView() => AffectsRender<RouteView>(LevelProperty, GameProperty, DisplayProperty, ObstaclesProperty, InkProperty, FieldProperty);

    public VerdictLevel Level
    {
        get => GetValue(LevelProperty);
        set => SetValue(LevelProperty, value);
    }

    public string Game
    {
        get => GetValue(GameProperty);
        set => SetValue(GameProperty, value);
    }

    public string Display
    {
        get => GetValue(DisplayProperty);
        set => SetValue(DisplayProperty, value);
    }

    public IReadOnlyList<string> Obstacles
    {
        get => GetValue(ObstaclesProperty);
        set => SetValue(ObstaclesProperty, value);
    }

    public IBrush? Ink
    {
        get => GetValue(InkProperty);
        set => SetValue(InkProperty, value);
    }

    /// <summary>The background behind the control, used to cut the lane where the DWM label sits.</summary>
    public IBrush? Field
    {
        get => GetValue(FieldProperty);
        set => SetValue(FieldProperty, value);
    }

    public FontFamily FontFamily
    {
        get => GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 600 : availableSize.Width, PitLane + 20);

    public override void Render(DrawingContext context)
    {
        if (Ink is not { } ink || Bounds.Width < 200)
        {
            return;
        }

        double left = Node, right = Bounds.Width - Node;
        double exit = Bounds.Width * 0.32, entry = Bounds.Width * 0.68;
        bool isDirect = Level is VerdictLevel.Clear or VerdictLevel.Caution;
        bool isDetour = Level == VerdictLevel.Detour;

        var driven = new Pen(ink, Lane, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var unused = new Pen(ink, 2, new DashStyle([3, 4], 0), PenLineCap.Flat);

        if (isDetour)
        {
            DrawLane(context, new LineGeometry(new Point(exit, Straight), new Point(entry, Straight)), isDriven: false, driven, unused);
            DrawLane(context, PitLaneShape(left, exit, entry, right), isDriven: true, driven, unused);
        }
        else
        {
            DrawLane(context, PitLaneShape(exit, exit, entry, entry), isDriven: false, driven, unused);
            DrawLane(context, new LineGeometry(new Point(left, Straight), new Point(right, Straight)), isDirect, driven, unused);
        }

        context.DrawEllipse(ink, null, new Point(left, Straight), Node, Node);
        context.DrawEllipse(ink, null, new Point(right, Straight), Node, Node);

        var gameLabel = Text(Game, 19, FontWeight.SemiBold, ink);
        gameLabel.MaxTextWidth = exit - 24;
        context.DrawText(gameLabel, new Point(0, Straight + 22));

        var displayLabel = Text(Display, 19, FontWeight.SemiBold, ink);
        context.DrawText(displayLabel, new Point(Bounds.Width - displayLabel.Width, Straight + 22));

        DrawPitLabel(context, (exit + entry) / 2, ink, isDetour);
        DrawObstacles(context, exit, entry, ink);
    }

    private static void DrawLane(DrawingContext context, Geometry lane, bool isDriven, Pen driven, Pen unused)
    {
        using var opacity = context.PushOpacity(isDriven ? 1 : 0.55);
        context.DrawGeometry(null, isDriven ? driven : unused, lane);
    }

    private void DrawPitLabel(DrawingContext context, double center, IBrush ink, bool isDriven)
    {
        var label = Text("DWM", 17, FontWeight.SemiBold, ink);
        var box = new Rect(center - (label.Width / 2) - 12, PitLane - 14, label.Width + 24, 28);
        context.DrawRectangle(Field, null, box);
        using var opacity = context.PushOpacity(isDriven ? 1 : 0.7);
        context.DrawText(label, new Point(center - (label.Width / 2), PitLane - (label.Height / 2)));
    }

    private void DrawObstacles(DrawingContext context, double from, double to, IBrush ink)
    {
        const double Height = 17, HalfBase = 9;
        double step = (to - from) / (Obstacles.Count + 1);
        for (int i = 0; i < Obstacles.Count; i++)
        {
            double x = from + (step * (i + 1));
            double ground = Straight - (Level == VerdictLevel.Detour ? 2 : Lane / 2) - 1;
            var cone = new StreamGeometry();
            using (var figure = cone.Open())
            {
                figure.BeginFigure(new Point(x - HalfBase, ground), isFilled: true);
                figure.LineTo(new Point(x, ground - Height));
                figure.LineTo(new Point(x + HalfBase, ground));
                figure.EndFigure(isClosed: true);
            }

            context.DrawGeometry(ink, null, cone);
            var name = Text(Obstacles[i], 14, FontWeight.Medium, ink);
            name.MaxTextWidth = Math.Max(60, step - 8);
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;
            context.DrawText(name, new Point(x - (name.Width / 2), ground - Height - name.Height - 1));
        }
    }

    /// <summary>The way through DWM. Start and finish equal exit and entry when only the unused pit lane is drawn.</summary>
    private static StreamGeometry PitLaneShape(double start, double exit, double entry, double finish)
    {
        const double Bend = 58;
        var shape = new StreamGeometry();
        using var figure = shape.Open();
        figure.BeginFigure(new Point(start, Straight), isFilled: false);
        if (start < exit)
        {
            figure.LineTo(new Point(exit, Straight));
        }

        figure.CubicBezierTo(new Point(exit + (Bend * 0.6), Straight), new Point(exit + (Bend * 0.4), PitLane), new Point(exit + Bend, PitLane));
        figure.LineTo(new Point(entry - Bend, PitLane));
        figure.CubicBezierTo(new Point(entry - (Bend * 0.4), PitLane), new Point(entry - (Bend * 0.6), Straight), new Point(entry, Straight));
        if (finish > entry)
        {
            figure.LineTo(new Point(finish, Straight));
        }

        figure.EndFigure(isClosed: false);
        return shape;
    }

    private FormattedText Text(string text, double size, FontWeight weight, IBrush ink) => new(
        text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(FontFamily, FontStyle.Normal, weight), size, ink);
}
