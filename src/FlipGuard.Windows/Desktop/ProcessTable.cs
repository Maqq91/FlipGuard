using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.System.Diagnostics.ToolHelp;

namespace FlipGuard.Windows.Desktop;

/// <summary>
/// Process names from a toolhelp snapshot. It needs no handle to any process, so a game protected by anti-cheat is never
/// opened just to learn its name.
/// </summary>
internal static class ProcessTable
{
    public static Dictionary<int, string> Read()
    {
        var names = new Dictionary<int, string>();
        using var snapshot = PInvoke.CreateToolhelp32Snapshot_SafeHandle(CREATE_TOOLHELP_SNAPSHOT_FLAGS.TH32CS_SNAPPROCESS, 0);
        if (snapshot.IsInvalid)
        {
            return names;
        }

        var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
        for (bool more = PInvoke.Process32FirstW(snapshot, ref entry); more; more = PInvoke.Process32NextW(snapshot, ref entry))
        {
            names[(int)entry.th32ProcessID] = entry.szExeFile.ToString();
        }

        return names;
    }
}
