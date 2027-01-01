using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.System.JobObjects;

namespace FlipGuard.Windows.Platform;

/// <summary>Ties child processes to this process: when FlipGuard ends, even by a crash, they end too.</summary>
internal sealed class ChildProcessJob : IDisposable
{
    private readonly SafeFileHandle? _job;

    public ChildProcessJob()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        _job = PInvoke.CreateJobObject(null, null);
        var limits = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
        limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        PInvoke.SetInformationJobObject(
            _job,
            JOBOBJECTINFOCLASS.JobObjectExtendedLimitInformation,
            MemoryMarshal.AsBytes(new ReadOnlySpan<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>(in limits)));
    }

    public void Add(Process process)
    {
        if (_job is { IsInvalid: false })
        {
            // Best effort: without the job PresentMon still ends through the normal shutdown path.
            PInvoke.AssignProcessToJobObject(_job, process.SafeHandle);
        }
    }

    public void Dispose() => _job?.Dispose();
}
