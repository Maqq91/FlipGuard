using System.Globalization;
using System.Text;

namespace FlipGuard.Core.Presentation;

public enum RecordingPhase
{
    Idle,

    /// <summary>Waiting until the game has focus and its frames are being measured.</summary>
    Waiting,
    Running,
    Finished,
    Failed,
}

/// <param name="Path">The CSV file, set once the recording has started.</param>
/// <param name="Problem">Technical reason in English when the file could not be written.</param>
public sealed record RecordingProgress(
    RecordingPhase Phase, double Seconds, double Length, long Frames, string? Path, FrameSummary? Summary, string? Problem)
{
    public static RecordingProgress None { get; } = new(RecordingPhase.Idle, 0, 0, 0, null, null, null);

    public bool IsActive => Phase is RecordingPhase.Waiting or RecordingPhase.Running;
}

/// <summary>
/// Copies every frame of the game to a CSV file for a fixed time. Lines are kept exactly as PresentMon writes them, so
/// any program that reads PresentMon files can read these. Lines come from the capture thread, everything else from the
/// engine.
/// </summary>
public sealed class FrameRecording(TimeProvider time, string folder) : IDisposable
{
    private readonly Lock _gate = new();
    private RecordingProgress _progress = RecordingProgress.None;
    private volatile string? _header;
    private volatile bool _isWriting;
    private StreamWriter? _file;
    private FrameStats _stats = new();
    private int _processId;
    private long _startedAt, _frames;

    public string Folder { get; } = folder;

    public RecordingProgress Progress
    {
        get
        {
            lock (_gate)
            {
                return _progress;
            }
        }
    }

    /// <summary>Starts as soon as the game is measured, and ends by itself.</summary>
    public void Request(TimeSpan length)
    {
        lock (_gate)
        {
            if (!_progress.IsActive)
            {
                _progress = RecordingProgress.None with { Phase = RecordingPhase.Waiting, Length = length.TotalSeconds };
            }
        }
    }

    public void Cancel()
    {
        lock (_gate)
        {
            if (_progress.Phase == RecordingPhase.Running)
            {
                Finish(RecordingPhase.Finished);
            }
            else if (_progress.Phase == RecordingPhase.Waiting)
            {
                _progress = RecordingProgress.None;
            }
        }
    }

    /// <summary>Called once per engine tick.</summary>
    /// <param name="processId">The game, or null when none is running.</param>
    /// <param name="isMeasured">False while the game is in the background or its first frames are being collected.</param>
    public RecordingProgress Update(int? processId, string game, bool isMeasured, FrameStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        lock (_gate)
        {
            if (_progress.Phase == RecordingPhase.Waiting && processId is { } id && isMeasured && _header is { } header)
            {
                Begin(id, game, header);
            }
            else if (_progress.Phase == RecordingPhase.Running)
            {
                _stats.Add(stats);
                double seconds = time.GetElapsedTime(_startedAt).TotalSeconds;
                _progress = _progress with { Seconds = Math.Min(seconds, _progress.Length), Frames = _frames };
                if (seconds >= _progress.Length || processId != _processId)
                {
                    Finish(RecordingPhase.Finished);
                }
            }

            return _progress;
        }
    }

    /// <summary>Called for every header PresentMon writes, once per start of the program.</summary>
    public void OnHeader(string header) => _header = header;

    /// <summary>Called for every frame of every process.</summary>
    public void OnFrame(string line, int processId)
    {
        if (!_isWriting || processId != _processId)
        {
            return;
        }

        lock (_gate)
        {
            if (_file is null)
            {
                return;
            }

            try
            {
                _file.WriteLine(line);
                _frames++;
            }
            catch (IOException exception)
            {
                Finish(RecordingPhase.Failed, exception.Message);
            }
        }
    }

    public void Dispose() => Cancel();

    private void Begin(int processId, string game, string header)
    {
        string name = string.Create(CultureInfo.InvariantCulture, $"{time.GetLocalNow():yyyy-MM-dd HH-mm-ss} {FileNames.Safe(game)}.csv");
        string path = Path.Combine(Folder, name);
        (_processId, _stats, _startedAt, _frames) = (processId, new FrameStats(), time.GetTimestamp(), 0);
        try
        {
            Directory.CreateDirectory(Folder);
            _file = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 128 * 1024);
            _file.WriteLine(header);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Finish(RecordingPhase.Failed, exception.Message);
            return;
        }

        _progress = _progress with { Phase = RecordingPhase.Running, Path = path };
        _isWriting = true;
    }

    private void Finish(RecordingPhase phase, string? problem = null)
    {
        _isWriting = false;
        try
        {
            _file?.Dispose();
        }
        catch (IOException exception)
        {
            (phase, problem) = (RecordingPhase.Failed, problem ?? exception.Message);
        }

        _file = null;
        _progress = _progress with
        {
            Phase = phase,
            Problem = problem,
            Frames = _frames,
            Summary = _stats.Summarize(),
        };
    }
}
