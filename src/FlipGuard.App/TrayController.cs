using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using FlipGuard.App.ViewModels;
using FlipGuard.Core.Diagnosis;

namespace FlipGuard.App;

/// <summary>The notification-area icon. Its colour follows the verdict, so one glance is enough with the window closed.</summary>
internal sealed class TrayController : IDisposable
{
    private readonly MainViewModel _model;
    private readonly TrayIcon _icon;
    private readonly NativeMenuItem _open = new(), _quit = new();
    private readonly Dictionary<Color, WindowIcon> _icons = [];

    public TrayController(Application application, MainViewModel model, Action show, Action quit)
    {
        _model = model;
        _open.Click += (_, _) => show();
        _quit.Click += (_, _) => quit();
        Translate();

        _icon = new TrayIcon { Menu = [_open, new NativeMenuItemSeparator(), _quit] };
        _icon.Clicked += (_, _) => show();
        TrayIcon.SetIcons(application, [_icon]);
        model.LevelChanged += Update;
        model.PropertyChanged += OnModelChanged;
        Update();
        _icon.IsVisible = true;
    }

    public void Dispose()
    {
        _model.LevelChanged -= Update;
        _model.PropertyChanged -= OnModelChanged;
        _icon.Dispose();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName == nameof(MainViewModel.Text))
        {
            Translate();
        }
        else if (change.PropertyName == nameof(MainViewModel.Summary))
        {
            _icon.ToolTipText = _model.Summary;
        }
    }

    private void Translate()
    {
        _open.Header = _model.Text.TrayOpen;
        _quit.Header = _model.Text.TrayQuit;
    }

    private void Update()
    {
        _icon.Icon = IconFor(_model.Level);
        _icon.ToolTipText = _model.Summary;
    }

    private WindowIcon IconFor(VerdictLevel level)
    {
        var field = FlagColors.FieldOf(level);
        if (_icons.TryGetValue(field.Color, out var known))
        {
            return known;
        }

        var bitmap = new RenderTargetBitmap(new PixelSize(32, 32));
        using (var context = bitmap.CreateDrawingContext())
        {
            var ink = FlagColors.InkOf(level);
            context.DrawRectangle(field, null, new Rect(0, 0, 32, 32), 7, 7);
            context.DrawLine(new Pen(ink, 5, lineCap: PenLineCap.Round), new Point(7, 16), new Point(25, 16));
            context.DrawEllipse(ink, null, new Point(7, 16), 4, 4);
            context.DrawEllipse(ink, null, new Point(25, 16), 4, 4);
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        stream.Position = 0;
        return _icons[field.Color] = new WindowIcon(stream);
    }
}
