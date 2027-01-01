using System.Collections.Concurrent;

namespace FlipGuard.Core.Overlays;

public enum ModuleCoverage
{
    /// <summary>No load event of this process was seen.</summary>
    None,

    /// <summary>Only libraries loaded after the watcher started are known; the game was already running.</summary>
    Partial,

    /// <summary>The process was observed from its first image.</summary>
    Full,
}

/// <summary>
/// Remembers which interesting libraries each process has loaded. It is fed by kernel ETW events, so it never opens a
/// handle to the game.
/// </summary>
public sealed class ModuleTracker
{
    private readonly ConcurrentDictionary<int, ProcessModules> _processes = new();

    public long EventsSeen { get; private set; }

    public void OnProcessStarted(int processId) => _processes[processId] = new ProcessModules();

    public void OnProcessExited(int processId) => _processes.TryRemove(processId, out _);

    public void OnImageLoaded(int processId, string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        EventsSeen++;
        if (path.Length == 0)
        {
            return;
        }

        var modules = _processes.GetOrAdd(processId, _ => new ProcessModules());
        if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            modules.SawExecutable = true;
        }
        else if (OverlayCatalog.MatchLibrary(path) is { } finding)
        {
            modules.Findings.TryAdd(finding.Key, finding);
        }
    }

    public ModuleCoverage CoverageOf(int processId) => _processes.TryGetValue(processId, out var modules)
        ? modules.SawExecutable ? ModuleCoverage.Full : ModuleCoverage.Partial
        : ModuleCoverage.None;

    public IReadOnlyList<OverlayFinding> FindingsOf(int processId) =>
        _processes.TryGetValue(processId, out var modules) ? [.. modules.Findings.Values.OrderBy(finding => finding.Name, StringComparer.CurrentCulture)] : [];

    private sealed class ProcessModules
    {
        public bool SawExecutable { get; set; }

        public ConcurrentDictionary<string, OverlayFinding> Findings { get; } = new();
    }
}
