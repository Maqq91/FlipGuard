using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;

namespace FlipGuard.Tests;

/// <summary>A clock that moves only when a test says so.</summary>
internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override DateTimeOffset GetUtcNow() => _now;

    public override long GetTimestamp() => _now.Ticks;

    public void Advance(double seconds) => _now += TimeSpan.FromSeconds(seconds);
}

internal static class Make
{
    public const int GameId = 4242;
    public const int OwnId = 77;

    public static readonly ScreenRect Main = new(0, 0, 2560, 1440);
    public static readonly ScreenRect Second = new(2560, 0, 5120, 1440);

    public static MonitorInfo Pulsar { get; } = new(@"\\.\DISPLAY1", "XB273U F5", Main, 360, "DisplayPort 1");

    public static MonitorInfo Side { get; } = new(@"\\.\DISPLAY2", "Side", Second, 165, "DisplayPort 2");

    public static WindowInfo Window(
        int processId, string process, ScreenRect? bounds = null, nint handle = 0, string title = "", string className = "", byte opacity = 255) =>
        new(handle == 0 ? processId : handle, processId, process, title, className, bounds ?? Main, false, false, opacity);

    public static WindowInfo GameWindow(ScreenRect? bounds = null, string name = "cs2.exe") => Window(GameId, name, bounds);

    /// <param name="foreground">Defaults to the last window in the list: the game under its overlays.</param>
    public static DesktopSnapshot Desktop(IReadOnlyList<WindowInfo> windows, WindowInfo? foreground = null)
    {
        var focused = foreground ?? windows[^1];
        return new DesktopSnapshot(
            windows, focused.Handle, focused.ProcessId, [Pulsar, Side], windows.Select(w => w.ProcessId).ToHashSet());
    }

    public static ActiveGame Game(ScreenRect? bounds = null, bool focused = true, int filled = 1) =>
        new(GameId, "cs2.exe", GameId, bounds ?? Main, Pulsar, filled, focused);

    public static PresentSample Frame(
        PresentMode mode = PresentMode.HardwareIndependentFlip,
        int processId = GameId,
        string process = "cs2.exe",
        bool displayed = true,
        double ms = 2.5,
        ulong swapChain = 1,
        PresentRuntime runtime = PresentRuntime.Dxgi) =>
        new(process, processId, swapChain, runtime, mode, displayed, 0, true, ms, null, displayed ? ms : null, displayed ? 4 : null);

    public static SwapChainView Frames(PresentMode mode, double cleanShare, PresentRuntime runtime = PresentRuntime.Dxgi, int displayed = 800) =>
        new("cs2.exe", GameId, 1, runtime, 400, displayed, mode, cleanShare, 0, true, null);

    public static OverlayFinding Overlay(
        OverlayKind kind = OverlayKind.WindowAbove, string name = "Discord", bool minor = false, bool accepted = false) =>
        new(OverlayFinding.KeyOf(kind, name), name, kind, null, new ProcessEvidence(name), minor, accepted);
}

internal sealed class FakeProbe : ISystemProbe
{
    public Dictionary<string, string> Files { get; } = [];

    public Dictionary<(RegistryRoot, string, string), object> Registry { get; } = [];

    public HashSet<string> Processes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> ReadTextFiles(string path) => Files.TryGetValue(path, out string? text) ? [text] : [];

    public object? ReadRegistryValue(RegistryRoot root, string key, string name) => Registry.GetValueOrDefault((root, key, name));

    public IReadOnlyDictionary<string, object> ReadRegistryValues(RegistryRoot root, string key) => Registry
        .Where(pair => pair.Key.Item1 == root && pair.Key.Item2 == key)
        .ToDictionary(pair => pair.Key.Item3, pair => pair.Value);

    public bool IsProcessRunning(string name) => Processes.Contains(name);
}

internal sealed class FakeDesktop : IDesktopSource
{
    public DesktopSnapshot Current { get; set; } = DesktopSnapshot.Empty;

    public HashSet<string> Processes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public DesktopSnapshot Capture() => Current;

    public IReadOnlySet<string> ReadProcessNames() => Processes;
}

internal sealed class FakeCapture : IPresentCapture
{
    public SensorStatus Status { get; set; } = SensorStatus.Off;

    public string? MissingTool { get; set; }

    public TimeSpan ProcessorTime => TimeSpan.Zero;

    public bool IsStarted { get; private set; }

    public bool Fails { get; init; }

    public void Start()
    {
        IsStarted = true;
        Status = Fails ? SensorStatus.Failed(SensorNote.NeedsAdministrator) : new SensorStatus(SensorState.Running, SensorNote.MeasuringFrames, "test");
    }

    public void Stop()
    {
        IsStarted = false;
        Status = SensorStatus.Off;
    }
}

internal sealed class FakeModules : IModuleWatcher
{
    public SensorStatus Status { get; } = new(SensorState.Running, SensorNote.Simulated);

    public ModuleTracker Tracker { get; } = new();
}

internal sealed class FakeVrr : IVrrProbe
{
    public SensorStatus Status { get; } = new(SensorState.Running, SensorNote.Simulated);

    public VrrReading? Reading { get; set; } = new(true, true, true);

    public VrrReading? Read(string deviceName) => Reading;
}
