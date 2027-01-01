using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.System.Threading;

namespace FlipGuard.Windows.Platform;

public static class ProcessTuning
{
    /// <summary>
    /// Lowers the priority and turns on EcoQoS, so the scheduler prefers efficiency cores and leaves the performance
    /// cores to the game.
    /// </summary>
    public static void RunQuietly(Process process)
    {
        ArgumentNullException.ThrowIfNull(process);
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            process.PriorityClass = ProcessPriorityClass.BelowNormal;
            var state = new PROCESS_POWER_THROTTLING_STATE
            {
                Version = PInvoke.PROCESS_POWER_THROTTLING_CURRENT_VERSION,
                ControlMask = PInvoke.PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
                StateMask = PInvoke.PROCESS_POWER_THROTTLING_EXECUTION_SPEED,
            };
            PInvoke.SetProcessInformation(
                process.SafeHandle,
                PROCESS_INFORMATION_CLASS.ProcessPowerThrottling,
                MemoryMarshal.AsBytes(new ReadOnlySpan<PROCESS_POWER_THROTTLING_STATE>(in state)));
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            // The process has already ended, or the policy forbids it. Nothing depends on this.
        }
    }
}
