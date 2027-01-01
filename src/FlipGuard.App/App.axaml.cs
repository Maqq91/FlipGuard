using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using FlipGuard.App.Demo;
using FlipGuard.App.ViewModels;
using FlipGuard.App.Views;
using FlipGuard.Windows.Platform;

namespace FlipGuard.App;

internal sealed partial class App : Application
{
    public static StartOptions Options { get; set; } = new(false, false, false);

    public static SingleInstance? Instance { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Compose(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void Compose(IClassicDesktopStyleApplicationLifetime desktop)
    {
        IAppServices services = Options.IsDemo ? new DemoServices() : new WindowsServices();
        var model = new MainViewModel(services, action => Dispatcher.UIThread.Post(action));
        var window = new MainWindow { DataContext = model };
        bool isQuitting = false;

        void Quit()
        {
            isQuitting = true;
            desktop.Shutdown();
        }

        void ShowWindow()
        {
            window.Show();
            window.WindowState = WindowState.Normal;
            window.Activate();
        }

        var tray = new TrayController(this, model, ShowWindow, Quit);

        window.PropertyChanged += (_, change) =>
        {
            if (change.Property == Visual.IsVisibleProperty || change.Property == Window.WindowStateProperty)
            {
                model.IsVisible = window.IsVisible && window.WindowState != WindowState.Minimized;
            }
        };
        window.Closing += (_, closing) =>
        {
            // Closing the window keeps the watch running in the notification area.
            if (!isQuitting && closing.CloseReason == WindowCloseReason.WindowClosing)
            {
                closing.Cancel = true;
                window.Hide();
            }
        };
        desktop.Exit += (_, _) =>
        {
            tray.Dispose();
            services.Dispose();
        };
        Instance?.OnShowRequested(() => Dispatcher.UIThread.Post(ShowWindow));
        Instance?.OnQuitRequested(() => Dispatcher.UIThread.Post(Quit));

        model.IsVisible = !Options.IsMinimized;
        services.Start();
        if (!Options.IsMinimized)
        {
            window.Show();
        }
    }
}
