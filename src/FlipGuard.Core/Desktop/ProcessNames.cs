namespace FlipGuard.Core.Desktop;

/// <summary>Process names are compared without extension and case, because every Windows API spells them differently.</summary>
public static class ProcessNames
{
    public static StringComparer Comparer { get; } = StringComparer.OrdinalIgnoreCase;

    public static string Normalize(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        string file = name[(name.LastIndexOfAny(['\\', '/']) + 1)..].Trim();
        return file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file;
    }

    public static bool Same(string left, string right) => Comparer.Equals(Normalize(left), Normalize(right));

    public static HashSet<string> ToSet(IEnumerable<string> names) => names.Select(Normalize).ToHashSet(Comparer);
}
