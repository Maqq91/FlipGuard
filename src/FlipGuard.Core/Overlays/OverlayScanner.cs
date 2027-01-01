using FlipGuard.Core.Desktop;
using FlipGuard.Core.Presentation;

namespace FlipGuard.Core.Overlays;

public static class OverlayScanner
{
    /// <summary>Invisible helper windows are usually 1×1; anything this small cannot be an overlay.</summary>
    private const int MinimumSide = 8;

    /// <summary>Below this rate a process is refreshing a clock or a blinking cursor, not animating.</summary>
    private const double AnimatedFps = 10;

    /// <summary>Windows that sit above the game in the z-order and cover at least a part of it.</summary>
    public static IReadOnlyList<OverlayFinding> FindWindowsAbove(ActiveGame game, DesktopSnapshot desktop, int ownProcessId)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(desktop);

        // Without the game in the list there is no "above": reporting every window would be a false alarm.
        if (game.Window == 0 || desktop.Windows.All(window => window.Handle != game.Window))
        {
            return [];
        }

        var findings = new Dictionary<string, (OverlayFinding Finding, long Area)>();
        foreach (var window in desktop.Windows.TakeWhile(window => window.Handle != game.Window))
        {
            if (window.ProcessId == game.ProcessId || window.ProcessId == ownProcessId || window.Opacity == 0)
            {
                continue;
            }

            var overlap = window.Bounds.Intersect(game.Bounds);
            if (overlap.Width < MinimumSide || overlap.Height < MinimumSide)
            {
                continue;
            }

            var finding = OverlayCatalog.DescribeWindow(window, overlap, window.Bounds.Contains(game.Bounds));
            if (!findings.TryGetValue(finding.Key, out var known) || overlap.Area > known.Area)
            {
                findings[finding.Key] = (finding, overlap.Area);
            }
        }

        return [.. findings.Values.OrderByDescending(entry => entry.Area).Select(entry => entry.Finding)];
    }

    /// <summary>Other processes that present frames through the GPU while the game runs.</summary>
    public static IReadOnlyList<OverlayFinding> FindGpuPresenters(
        ActiveGame game,
        IReadOnlyList<SwapChainView> swapChains,
        int ownProcessId) =>
        [.. swapChains
            .Where(chain => chain.ProcessId != game.ProcessId && chain.ProcessId != ownProcessId)
            .Where(chain => !ProcessNames.Same(chain.Process, "dwm") && !ProcessNames.Same(chain.Process, game.ProcessName))
            .GroupBy(chain => ProcessNames.Normalize(chain.Process), ProcessNames.Comparer)
            .Select(group => (Name: group.Key, Fps: group.Sum(chain => chain.Fps)))
            .Where(entry => entry.Fps >= 1)
            .OrderByDescending(entry => entry.Fps)
            .Select(entry => OverlayCatalog.DescribePresenter(entry.Name, entry.Fps, isMinor: entry.Fps < AnimatedFps))];

    /// <summary>Overlay programs that run in the background without a window or a library in the game.</summary>
    /// <param name="found">What the other scans have already found; those products are not repeated.</param>
    public static IReadOnlyList<OverlayFinding> FindRunning(IReadOnlySet<string> processNames, IReadOnlyList<OverlayFinding> found)
    {
        ArgumentNullException.ThrowIfNull(processNames);
        ArgumentNullException.ThrowIfNull(found);
        return [.. OverlayCatalog.Products
            .Where(product => product.IsActiveWhenRunning && found.All(finding => finding.Name != product.Name))
            .Select(product => (product, process: product.Processes.FirstOrDefault(processNames.Contains)))
            .Where(entry => entry.process is not null)
            .Select(entry => OverlayCatalog.DescribeRunning(entry.product, entry.process!))];
    }
}
