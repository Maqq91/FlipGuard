using Avalonia;
using Avalonia.Controls;
using FlipGuard.Windows.Platform;

namespace FlipGuard.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] arguments)
    {
        var options = StartOptions.Parse(arguments);
        if (options.IsDemo)
        {
            return Run(options, null);
        }

        // Frame capture and library tracking read kernel events, which Windows allows only to administrators.
        if (!options.KeepsRights && !Elevation.IsElevated && Elevation.TryRelaunch(arguments))
        {
            return 0;
        }

        using var instance = SingleInstance.TryAcquire("FlipGuard");
        return instance is null ? 0 : Run(options, instance);
    }

    /// <summary>
    /// Software rendering into a plain GDI window. The default backend presents through the GPU and DirectComposition,
    /// which would make FlipGuard one of the programs it warns about.
    /// </summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .With(new Win32PlatformOptions
        {
            RenderingMode = [Win32RenderingMode.Software],
            CompositionMode = [Win32CompositionMode.RedirectionSurface],
        });

    private static int Run(StartOptions options, SingleInstance? instance)
    {
        App.Options = options;
        App.Instance = instance;
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime([], ShutdownMode.OnExplicitShutdown);
    }
}
