using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Overlays;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Parsers;
using Microsoft.Diagnostics.Tracing.Session;

namespace FlipGuard.Windows.Capture;

/// <summary>
/// Learns which libraries every process loads from kernel ETW events. This replaces the usual module enumeration, which
/// needs a handle with memory access to the game and is exactly what anti-cheat drivers watch for.
/// </summary>
public sealed class EtwModuleWatcher : IModuleWatcher, IDisposable
{
    private const string SessionName = "FlipGuard-Modules";
    private const KernelTraceEventParser.Keywords Events = KernelTraceEventParser.Keywords.Process | KernelTraceEventParser.Keywords.ImageLoad;

    private readonly Lock _gate = new();
    private TraceEventSession? _session;
    private Thread? _thread;
    private volatile bool _disposed;

    public ModuleTracker Tracker { get; } = new();

    public SensorStatus Status { get; private set; } = SensorStatus.Off;

    public void Start()
    {
        if (!Environment.IsPrivilegedProcess)
        {
            Status = SensorStatus.Failed(SensorNote.NeedsAdministrator);
            return;
        }

        Status = new SensorStatus(SensorState.Starting, SensorNote.Starting);
        _thread = new Thread(Listen) { IsBackground = true, Name = "FlipGuard ETW modules", Priority = ThreadPriority.BelowNormal };
        _thread.Start();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _session?.Dispose();
        }

        _thread?.Join(TimeSpan.FromSeconds(3));
    }

    private void Listen()
    {
        try
        {
            // A session with a name of its own; the shared "NT Kernel Logger" stays free for other tools.
            using var session = new TraceEventSession(SessionName) { StopOnDispose = true, BufferSizeMB = 8 };
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _session = session;
            }

            session.EnableKernelProvider(Events);
            var kernel = session.Source.Kernel;
            kernel.ProcessStart += data => Tracker.OnProcessStarted(data.ProcessID);
            kernel.ProcessStop += data => Tracker.OnProcessExited(data.ProcessID);

            // DCStart events list what was loaded before this session started.
            kernel.ImageDCStart += data => Tracker.OnImageLoaded(data.ProcessID, data.FileName);
            kernel.ImageLoad += data => Tracker.OnImageLoaded(data.ProcessID, data.FileName);

            Status = new SensorStatus(SensorState.Running, SensorNote.WatchingLibraries);
            session.Source.Process();
            if (!_disposed)
            {
                Status = SensorStatus.Failed(SensorNote.SessionStopped);
            }
        }
        catch (Exception exception) when (!_disposed)
        {
            // Whatever went wrong here must not take the app down: the other sensors work without this one.
            Status = SensorStatus.Failed(SensorNote.Broken, exception.Message);
        }
        catch (Exception)
        {
            // Dispose closes the session under Process(); errors on the way out carry no information.
        }
    }
}
