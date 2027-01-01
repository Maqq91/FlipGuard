using System.ComponentModel;
using System.Diagnostics;
using Windows.Win32;

namespace FlipGuard.Windows.Platform;

/// <summary>
/// Allows one running copy per logon session. A second start brings the first window to the front, unless the second one
/// is a newer version: then the first one is asked to quit and the new one takes over.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    /// <summary>The old copy saves its session and stops PresentMon before it goes.</summary>
    private static readonly TimeSpan HandoverTime = TimeSpan.FromSeconds(10);

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show, _quit;
    private readonly List<RegisteredWaitHandle> _registrations = [];

    private SingleInstance(Mutex mutex, string name)
    {
        _mutex = mutex;
        _show = Signal(name, "Show");
        _quit = Signal(name, "Quit");
    }

    /// <summary>Returns null when another copy keeps running and has been asked to show itself.</summary>
    public static SingleInstance? TryAcquire(string name)
    {
        try
        {
            if (TryCreate(name) is { } first)
            {
                return first;
            }

            if (RunsOlderCopy())
            {
                using var quit = Signal(name, "Quit");
                quit.Set();
                for (var waited = Stopwatch.StartNew(); waited.Elapsed < HandoverTime;)
                {
                    Thread.Sleep(200);
                    if (TryCreate(name) is { } successor)
                    {
                        return successor;
                    }
                }
            }

            // Windows lets only the program the user has just started bring a window to the front; pass that right on.
            PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
            using var show = Signal(name, "Show");
            show.Set();
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            // An elevated copy owns the names and this one is not elevated.
            return null;
        }
    }

    public void OnShowRequested(Action show) => Register(_show, show);

    public void OnQuitRequested(Action quit) => Register(_quit, quit);

    public void Dispose()
    {
        _registrations.ForEach(registration => registration.Unregister(null));
        _show.Dispose();
        _quit.Dispose();
        _mutex.Dispose();
    }

    private void Register(EventWaitHandle signal, Action action) => _registrations.Add(
        ThreadPool.RegisterWaitForSingleObject(signal, (_, _) => action(), null, Timeout.Infinite, executeOnlyOnce: false));

    private static SingleInstance? TryCreate(string name)
    {
        var mutex = new Mutex(initiallyOwned: false, $@"Local\{name}", out bool isFirst);
        if (isFirst)
        {
            return new SingleInstance(mutex, name);
        }

        mutex.Dispose();
        return null;
    }

    private static EventWaitHandle Signal(string name, string purpose) => new(false, EventResetMode.AutoReset, $@"Local\{name}.{purpose}");

    private static bool RunsOlderCopy()
    {
        using var self = Process.GetCurrentProcess();
        foreach (var other in Process.GetProcessesByName(self.ProcessName))
        {
            using (other)
            {
                try
                {
                    if (other.Id != self.Id
                        && other.SessionId == self.SessionId
                        && other.MainModule?.FileName is { } path
                        && Autostart.IsNewer(Environment.ProcessPath!, than: path))
                    {
                        return true;
                    }
                }
                catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
                {
                    // It has just ended, or it is not ours to look at.
                }
            }
        }

        return false;
    }
}
