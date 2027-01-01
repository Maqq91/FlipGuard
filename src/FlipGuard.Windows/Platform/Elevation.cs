using System.ComponentModel;
using System.Diagnostics;

namespace FlipGuard.Windows.Platform;

public static class Elevation
{
    private const int CancelledByUser = 1223;

    public static bool IsElevated => Environment.IsPrivilegedProcess;

    /// <summary>Starts this program again as administrator. Returns false when the user declines the UAC prompt.</summary>
    public static bool TryRelaunch(IEnumerable<string> arguments) => TryStartElevated(Environment.ProcessPath!, arguments);

    internal static bool TryStartElevated(string program, IEnumerable<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        var start = new ProcessStartInfo(program) { UseShellExecute = true, Verb = "runas" };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start);
            return process is not null;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == CancelledByUser)
        {
            return false;
        }
    }
}
