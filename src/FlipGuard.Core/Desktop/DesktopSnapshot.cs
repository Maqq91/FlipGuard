namespace FlipGuard.Core.Desktop;

public readonly record struct ScreenRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Math.Max(0, Right - Left);

    public int Height => Math.Max(0, Bottom - Top);

    public long Area => (long)Width * Height;

    public ScreenRect Intersect(ScreenRect other) => new(
        Math.Max(Left, other.Left),
        Math.Max(Top, other.Top),
        Math.Min(Right, other.Right),
        Math.Min(Bottom, other.Bottom));

    public bool Contains(ScreenRect other) =>
        Left <= other.Left && Top <= other.Top && Right >= other.Right && Bottom >= other.Bottom;
}

/// <summary>A visible, uncloaked top-level window.</summary>
/// <param name="IsBorderless">
/// No title bar, as fullscreen and borderless games have. A maximized editor also fills a monitor without a taskbar, but
/// keeps the title-bar style.
/// </param>
/// <param name="Opacity">Layered-window alpha, 255 when the window is not layered or does not use a constant alpha.</param>
public sealed record WindowInfo(
    nint Handle,
    int ProcessId,
    string ProcessName,
    string Title,
    string ClassName,
    ScreenRect Bounds,
    bool IsTopmost,
    bool IsClickThrough,
    byte Opacity,
    bool IsBorderless = true);

/// <param name="DeviceName">GDI name, for example \\.\DISPLAY1.</param>
/// <param name="Connection">Connector and its index on the GPU, for example "DisplayPort 2".</param>
public sealed record MonitorInfo(
    string DeviceName,
    string Name,
    ScreenRect Bounds,
    double RefreshHz,
    string Connection);

/// <param name="Windows">Visible windows, topmost first.</param>
/// <param name="ProcessesWithWindows">Every process that owns a top-level window, minimized and cloaked ones included.</param>
public sealed record DesktopSnapshot(
    IReadOnlyList<WindowInfo> Windows,
    nint ForegroundWindow,
    int ForegroundProcessId,
    IReadOnlyList<MonitorInfo> Monitors,
    IReadOnlySet<int> ProcessesWithWindows)
{
    public static DesktopSnapshot Empty { get; } = new([], 0, 0, [], new HashSet<int>());

    /// <summary>Name of the process with the focus, or null when it has no visible window.</summary>
    public string? ForegroundProcess => Windows.FirstOrDefault(window => window.ProcessId == ForegroundProcessId)?.ProcessName;

    public int CountMonitorsFilledBy(ScreenRect bounds) => Monitors.Count(monitor => bounds.Contains(monitor.Bounds));

    /// <summary>The monitor that shows the largest part of the rectangle.</summary>
    public MonitorInfo? MonitorOf(ScreenRect bounds) => Monitors
        .Select(monitor => (monitor, overlap: monitor.Bounds.Intersect(bounds).Area))
        .Where(pair => pair.overlap > 0)
        .OrderByDescending(pair => pair.overlap)
        .Select(pair => pair.monitor)
        .FirstOrDefault();
}

public interface IDesktopSource
{
    DesktopSnapshot Capture();

    /// <summary>Normalized names of all running processes, compared without case.</summary>
    IReadOnlySet<string> ReadProcessNames();
}
