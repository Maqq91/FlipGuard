using System.ComponentModel;
using System.Diagnostics;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Presentation;
using FlipGuard.Windows.Platform;

namespace FlipGuard.Windows.Capture;

/// <summary>Runs PresentMon as a child process, feeds its frames to the telemetry and restarts it when it dies.</summary>
public sealed class PresentMonCapture : IPresentCapture, IDisposable
{
    private const int KeptLines = 40;
    private static readonly TimeSpan ProvenAlive = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(3);

    private readonly PresentMonBinary _binary;
    private readonly PresentTelemetry _telemetry;
    private readonly FrameRecording _recording;
    private readonly IReadOnlyList<string> _captureArguments;
    private readonly IReadOnlyList<string> _stopArguments;
    private readonly Lock _gate = new();
    private readonly Queue<string> _recentOutput = new();
    private CancellationTokenSource? _stop;
    private Task _supervisor = Task.CompletedTask;
    private volatile Process? _process;
    private TimeSpan _finishedProcessorTime;

    public PresentMonCapture(PresentMonBinary binary, PresentTelemetry telemetry, FrameRecording recording)
        : this(binary, telemetry, recording, PresentMonRelease.CaptureArguments, PresentMonRelease.StopArguments)
    {
    }

    internal PresentMonCapture(
        PresentMonBinary binary,
        PresentTelemetry telemetry,
        FrameRecording recording,
        IReadOnlyList<string> captureArguments,
        IReadOnlyList<string> stopArguments)
    {
        _binary = binary;
        _telemetry = telemetry;
        _recording = recording;
        _captureArguments = captureArguments;
        _stopArguments = stopArguments;
    }

    public SensorStatus Status { get; private set; } = SensorStatus.Off;

    public string? MissingTool => _binary.Exists ? null : $"PresentMon {_binary.Release.Version}";

    public TimeSpan ProcessorTime => _finishedProcessorTime + (_process is { } process ? TimeUsedBy(process) : TimeSpan.Zero);

    /// <summary>The first CSV lines and everything PresentMon wrote to stderr, for the diagnostic report.</summary>
    public IReadOnlyList<string> RecentOutput
    {
        get
        {
            lock (_recentOutput)
            {
                return [.. _recentOutput];
            }
        }
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_stop is not null)
            {
                return;
            }

            _stop = new CancellationTokenSource();
            Status = new SensorStatus(SensorState.Starting, SensorNote.Starting);
            var token = _stop.Token;
            var previous = _supervisor;
            _supervisor = Task.Run(() => SuperviseAsync(previous, token), CancellationToken.None);
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _stop?.Cancel();
            _stop = null;
            Status = SensorStatus.Off;
        }
    }

    /// <summary>Tries again right away, for example after PresentMon has been downloaded.</summary>
    public void Restart()
    {
        bool wasRunning;
        lock (_gate)
        {
            wasRunning = _stop is not null;
        }

        if (wasRunning)
        {
            Stop();
            Start();
        }
    }

    public void Dispose()
    {
        Stop();
        _supervisor.Wait(StopTimeout * 2);
    }

    private async Task SuperviseAsync(Task previous, CancellationToken cancellationToken)
    {
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        var pause = TimeSpan.FromSeconds(1);
        while (!cancellationToken.IsCancellationRequested)
        {
            var started = Stopwatch.StartNew();
            SensorStatus problem;
            try
            {
                problem = await RunOnceAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                // Whatever it was, the next attempt may work. Giving up silently would look like "no problems found".
                problem = SensorStatus.Failed(SensorNote.Broken, exception.Message);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            Report(problem, cancellationToken);
            pause = started.Elapsed > TimeSpan.FromMinutes(1) ? TimeSpan.FromSeconds(1) : pause;
            await Task.Delay(pause, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            pause = pause * 2 > LongestPause ? LongestPause : pause * 2;
        }
    }

    /// <summary>Runs PresentMon until it exits or capture is stopped. Returns what went wrong.</summary>
    private async Task<SensorStatus> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!_binary.Exists)
        {
            return SensorStatus.Failed(SensorNote.ToolMissing, MissingTool);
        }

        using var verified = _binary.TryOpenVerified();
        if (verified is null)
        {
            return SensorStatus.Failed(SensorNote.ToolModified, _binary.Release.FileName);
        }

        try
        {
            using var job = new ChildProcessJob();
            using var process = StartProcess(_captureArguments);
            job.Add(process);
            ProcessTuning.RunQuietly(process);
            _process = process;

            var errors = new List<string>();
            var frames = ReadFramesAsync(process.StandardOutput, cancellationToken);
            var messages = ReadErrorsAsync(process.StandardError, errors);
            var exited = process.WaitForExitAsync(CancellationToken.None);
            var stopRequested = Task.Delay(Timeout.Infinite, cancellationToken);

            var early = await Task.WhenAny(exited, frames, stopRequested, Task.Delay(ProvenAlive, CancellationToken.None)).ConfigureAwait(false);
            if (early != exited && early != frames)
            {
                Report(new SensorStatus(SensorState.Running, SensorNote.MeasuringFrames, $"PresentMon {_binary.Release.Version}"), cancellationToken);
                await Task.WhenAny(exited, frames, stopRequested).ConfigureAwait(false);
            }

            if (cancellationToken.IsCancellationRequested || frames.IsFaulted)
            {
                await EndSessionAsync(process).ConfigureAwait(false);
            }

            await Task.WhenAll(exited, frames, messages).ConfigureAwait(false);
            _process = null;
            _finishedProcessorTime += TimeUsedBy(process);
            return Explain(process.ExitCode, errors);
        }
        finally
        {
            _process = null;
        }
    }

    private async Task ReadFramesAsync(StreamReader output, CancellationToken cancellationToken)
    {
        var reader = new PresentMonCsvReader();
        bool isHeaderKnown = false;
        int kept = 0;
        while (await output.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is { } line)
        {
            if (kept < 5)
            {
                kept++;
                Remember(line);
            }

            if (reader.TryRead(line, out var sample))
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    _telemetry.Add(sample);
                    _recording.OnFrame(line, sample.ProcessId);
                }
            }
            else if (reader.HeaderProblem is { } problem)
            {
                throw new InvalidDataException(problem);
            }
            else if (!isHeaderKnown && reader.Header is { } header)
            {
                isHeaderKnown = true;
                _recording.OnHeader(header);
            }
        }
    }

    private async Task ReadErrorsAsync(StreamReader output, List<string> errors)
    {
        while (await output.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is { } line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                errors.Add(line.Trim());
                Remember("stderr: " + line.Trim());
            }
        }
    }

    /// <summary>
    /// Ends the ETW session through PresentMon itself. Killing the process would leave the session running in the kernel.
    /// </summary>
    private async Task EndSessionAsync(Process capture)
    {
        try
        {
            using var stopper = StartProcess(_stopArguments);
            _ = stopper.StandardOutput.ReadToEndAsync(CancellationToken.None);
            _ = stopper.StandardError.ReadToEndAsync(CancellationToken.None);
            using var timeout = new CancellationTokenSource(StopTimeout);
            await Task.WhenAll(stopper.WaitForExitAsync(timeout.Token), capture.WaitForExitAsync(timeout.Token)).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or Win32Exception or InvalidOperationException)
        {
            capture.Kill();
            await capture.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    private Process StartProcess(IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(_binary.FilePath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        return Process.Start(start) ?? throw new InvalidOperationException("Windows did not start the process.");
    }

    private void Report(SensorStatus status, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                Status = status;
            }
        }
    }

    private void Remember(string line)
    {
        lock (_recentOutput)
        {
            _recentOutput.Enqueue(line);
            if (_recentOutput.Count > KeptLines)
            {
                _recentOutput.Dequeue();
            }
        }
    }

    private static TimeSpan TimeUsedBy(Process process)
    {
        try
        {
            return process.TotalProcessorTime;
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            return TimeSpan.Zero;
        }
    }

    private static SensorStatus Explain(int exitCode, List<string> errors)
    {
        if (errors.Any(error => error.Contains("access denied", StringComparison.OrdinalIgnoreCase)))
        {
            return SensorStatus.Failed(SensorNote.NeedsAdministrator);
        }

        string? error = errors.FirstOrDefault(line => line.StartsWith("error", StringComparison.OrdinalIgnoreCase)) ?? errors.LastOrDefault();
        return SensorStatus.Failed(SensorNote.ToolStopped, $"PresentMon, exit code {exitCode}. {error}".TrimEnd());
    }
}
