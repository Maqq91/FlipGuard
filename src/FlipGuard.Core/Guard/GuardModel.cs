namespace FlipGuard.Core.Guard;

public enum GuardStatus
{
    /// <summary>The setting is the way that is best for gaming.</summary>
    Good,

    /// <summary>The setting costs something while gaming.</summary>
    Bad,

    /// <summary>The app is installed, but the setting could not be read.</summary>
    Unknown,

    /// <summary>The app is not installed.</summary>
    Absent,
}

/// <summary>What was read, and where from.</summary>
public enum GuardReading
{
    Off,
    OffByPolicy,
    On,
    OnByPolicy,

    /// <summary>On, as shown by a process that exists only then.</summary>
    ProcessRuns,

    /// <summary>The settings file is there, but the switch is not in it.</summary>
    SwitchNotFound,

    AppNotFound,
}

/// <param name="IsWatched">Watched settings raise a warning before the game starts.</param>
public sealed record GuardResult(string Id, GuardReading Reading, bool IsWatched = false)
{
    public GuardStatus Status => Reading switch
    {
        GuardReading.Off or GuardReading.OffByPolicy => GuardStatus.Good,
        GuardReading.On or GuardReading.OnByPolicy or GuardReading.ProcessRuns => GuardStatus.Bad,
        GuardReading.SwitchNotFound => GuardStatus.Unknown,
        _ => GuardStatus.Absent,
    };

    public bool HasDrifted => IsWatched && Status == GuardStatus.Bad;
}

public enum SystemFactId
{
    MultiplaneOverlay,
    WindowedGameOptimizations,
    VariableRefreshRate,
    GpuScheduling,
}

/// <summary>A Windows setting that is neither right nor wrong, but explains what the presentation mode can be.</summary>
/// <param name="IsOn">Null when the setting was never touched and Windows decides.</param>
public sealed record SystemFact(SystemFactId Id, bool? IsOn);

public enum RegistryRoot
{
    CurrentUser,
    LocalMachine,
}

/// <summary>Read-only view of the machine. FlipGuard never changes any of these settings.</summary>
public interface ISystemProbe
{
    /// <summary>
    /// Reads text files that another program may have open. Environment variables are expanded, and one folder in the path
    /// may be "*". Files that do not exist are left out.
    /// </summary>
    IReadOnlyList<string> ReadTextFiles(string path);

    object? ReadRegistryValue(RegistryRoot root, string key, string name);

    IReadOnlyDictionary<string, object> ReadRegistryValues(RegistryRoot root, string key);

    bool IsProcessRunning(string name);
}
