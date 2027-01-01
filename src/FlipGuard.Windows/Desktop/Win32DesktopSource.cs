using System.Runtime.InteropServices;
using FlipGuard.Core.Desktop;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.UI.WindowsAndMessaging;

namespace FlipGuard.Windows.Desktop;

/// <summary>Reads the window stack. It only queries window attributes and never sends a message to any window.</summary>
public sealed class Win32DesktopSource(TimeProvider time) : IDesktopSource
{
    private const int MaximumWindows = 20_000;
    private const int ScanAttempts = 3;

    private readonly MonitorCatalog _monitors = new(time);
    private readonly Dictionary<int, string> _processNames = [];

    public DesktopSnapshot Capture()
    {
        var handles = EnumerateTopToBottom();
        var foreground = PInvoke.GetForegroundWindow();
        var owners = new HashSet<int>();
        var visible = new List<(HWND Handle, int ProcessId)>();
        foreach (var handle in handles)
        {
            // Most top-level windows are hidden helpers. Dropping them first keeps the scan to a few dozen windows.
            if (!PInvoke.IsWindowVisible(handle))
            {
                continue;
            }

            int processId = ProcessOf(handle);
            if (processId == 0)
            {
                continue;
            }

            owners.Add(processId);
            if (!PInvoke.IsIconic(handle) && !IsCloaked(handle))
            {
                visible.Add((handle, processId));
            }
        }

        RefreshProcessNames(owners);
        var windows = new List<WindowInfo>(visible.Count);
        foreach (var (handle, processId) in visible)
        {
            if (Describe(handle, processId) is { } window)
            {
                windows.Add(window);
            }
        }

        return new DesktopSnapshot(
            windows,
            foreground,
            foreground.IsNull ? 0 : ProcessOf(foreground),
            _monitors.Read(),
            owners);
    }

    public IReadOnlySet<string> ReadProcessNames() => ProcessNames.ToSet(ProcessTable.Read().Values);

    /// <summary>
    /// EnumWindows skips immersive windows such as Game Bar on Windows 8 and later, so this follows the sibling chain
    /// itself, which is also the z-order. A window destroyed mid-walk breaks the chain, and the walk is repeated.
    /// </summary>
    private static List<HWND> EnumerateTopToBottom()
    {
        var handles = new List<HWND>(512);
        for (int attempt = 0; attempt < ScanAttempts; attempt++)
        {
            handles.Clear();
            var seen = new HashSet<nint>();
            var current = PInvoke.GetTopWindow(HWND.Null);

            // Windows reordered during the walk can come up twice; stop instead of going in circles.
            while (!current.IsNull && seen.Add(current) && handles.Count < MaximumWindows)
            {
                handles.Add(current);
                current = PInvoke.GetWindow(current, GET_WINDOW_CMD.GW_HWNDNEXT);
            }

            if (!current.IsNull || Marshal.GetLastPInvokeError() != (int)WIN32_ERROR.ERROR_INVALID_WINDOW_HANDLE)
            {
                break;
            }
        }

        return handles;
    }

    private void RefreshProcessNames(HashSet<int> owners)
    {
        // Windows reuses process ids, so a name is forgotten as soon as its process has no window left.
        foreach (int gone in _processNames.Keys.Except(owners).ToList())
        {
            _processNames.Remove(gone);
        }

        if (_processNames.Count < owners.Count)
        {
            var all = ProcessTable.Read();
            foreach (int owner in owners.Except(_processNames.Keys).ToList())
            {
                _processNames[owner] = all.GetValueOrDefault(owner, "?");
            }
        }
    }

    private WindowInfo? Describe(HWND handle, int processId)
    {
        if (!TryGetBounds(handle, out var bounds) || bounds.Area == 0)
        {
            return null;
        }

        var style = (WINDOW_STYLE)PInvoke.GetWindowLong(handle, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        var extendedStyle = (WINDOW_EX_STYLE)PInvoke.GetWindowLong(handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        return new WindowInfo(
            handle,
            processId,
            _processNames.GetValueOrDefault(processId, "?"),
            ReadText(handle, PInvoke.GetWindowText),
            ReadText(handle, PInvoke.GetClassName),
            bounds,
            extendedStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_TOPMOST),
            extendedStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_TRANSPARENT),
            extendedStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_LAYERED) ? OpacityOf(handle) : byte.MaxValue,
            !style.HasFlag(WINDOW_STYLE.WS_CAPTION));
    }

    private static int ProcessOf(HWND handle) => PInvoke.GetWindowThreadProcessId(handle, out uint processId) == 0 ? 0 : (int)processId;

    private static unsafe bool IsCloaked(HWND handle)
    {
        uint cloaked = 0;
        return PInvoke.DwmGetWindowAttribute(handle, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint)).Succeeded && cloaked != 0;
    }

    /// <summary>The frame as drawn, without the invisible resize border that GetWindowRect adds.</summary>
    private static unsafe bool TryGetBounds(HWND handle, out ScreenRect bounds)
    {
        RECT rect;
        bool found = PInvoke.DwmGetWindowAttribute(handle, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &rect, (uint)sizeof(RECT)).Succeeded
            || PInvoke.GetWindowRect(handle, &rect);
        bounds = found ? new ScreenRect(rect.left, rect.top, rect.right, rect.bottom) : default;
        return found;
    }

    private static unsafe byte OpacityOf(HWND handle)
    {
        COLORREF key;
        byte alpha;
        LAYERED_WINDOW_ATTRIBUTES_FLAGS flags;

        // The call fails for windows with per-pixel alpha, which is how most overlays are drawn. Those count as opaque.
        return PInvoke.GetLayeredWindowAttributes(handle, &key, &alpha, &flags) && flags.HasFlag(LAYERED_WINDOW_ATTRIBUTES_FLAGS.LWA_ALPHA)
            ? alpha
            : byte.MaxValue;
    }

    private delegate int TextReader(HWND handle, Span<char> buffer);

    private static string ReadText(HWND handle, TextReader read)
    {
        Span<char> buffer = stackalloc char[256];
        int length = read(handle, buffer);
        return length <= 0 ? "" : buffer[..Math.Min(length, buffer.Length)].ToString();
    }
}
