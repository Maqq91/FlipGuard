using System.Security;
using FlipGuard.Core.Desktop;
using FlipGuard.Core.Guard;
using Microsoft.Win32;

namespace FlipGuard.Windows.Desktop;

public sealed class WindowsSystemProbe : ISystemProbe
{
    private const long LargestFile = 32 * 1024 * 1024;

    public IReadOnlyList<string> ReadTextFiles(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return [.. Expand(Environment.ExpandEnvironmentVariables(path)).Select(ReadTextFile).OfType<string>()];
    }

    /// <summary>Replaces a "*" folder with every folder that exists in its place.</summary>
    internal static IEnumerable<string> Expand(string path)
    {
        int star = path.IndexOf($"{Path.DirectorySeparatorChar}*{Path.DirectorySeparatorChar}", StringComparison.Ordinal);
        if (star < 0)
        {
            return [path];
        }

        string parent = path[..star], rest = path[(star + 3)..];
        return Directory.Exists(parent) ? Directory.EnumerateDirectories(parent).Select(folder => Path.Combine(folder, rest)) : [];
    }

    private static string? ReadTextFile(string path)
    {
        try
        {
            // The owner may have the file open for writing, so allow everything.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > LargestFile)
            {
                return null;
            }

            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return null;
        }
    }

    public object? ReadRegistryValue(RegistryRoot root, string key, string name)
    {
        try
        {
            using var opened = Open(root).OpenSubKey(key);
            return opened?.GetValue(name);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return null;
        }
    }

    public IReadOnlyDictionary<string, object> ReadRegistryValues(RegistryRoot root, string key)
    {
        try
        {
            using var opened = Open(root).OpenSubKey(key);
            return opened is null
                ? new Dictionary<string, object>()
                : opened.GetValueNames()
                    .Select(name => (name, value: opened.GetValue(name)))
                    .Where(pair => pair.value is not null)
                    .ToDictionary(pair => pair.name, pair => pair.value!, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new Dictionary<string, object>();
        }
    }

    public bool IsProcessRunning(string name) => ProcessTable.Read().Values.Any(process => ProcessNames.Same(process, name));

    private static RegistryKey Open(RegistryRoot root) => root == RegistryRoot.LocalMachine ? Registry.LocalMachine : Registry.CurrentUser;
}
