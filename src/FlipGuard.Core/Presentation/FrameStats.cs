namespace FlipGuard.Core.Presentation;

/// <summary>
/// How a stretch of play ran. The frame rates count every rendered frame, as FPS counters do. Jitter, hitches and the
/// longest frame look at what reached the screen.
/// </summary>
/// <param name="OnePercentLow">Average frame rate of the slowest 1% of frames.</param>
/// <param name="PointOnePercentLow">Average frame rate of the slowest 0.1% of frames, or null below a thousand frames.</param>
/// <param name="JitterMs">Average difference in length between one frame and the next, hitches left out.</param>
/// <param name="LatencyMs">Median time from the start of a frame until it appears on the screen, or null when unknown.</param>
/// <param name="Hitches">How often a frame stayed on the screen much longer than usual.</param>
/// <param name="LongestMs">The longest time a single frame stayed on the screen.</param>
public sealed record FrameSummary(
    double AverageFps,
    double OnePercentLow,
    double? PointOnePercentLow,
    double JitterMs,
    double? LatencyMs,
    long Hitches,
    double LongestMs);

/// <summary>Totals behind a <see cref="FrameSummary"/>. Batches can be added up to a whole session.</summary>
public sealed class FrameStats
{
    /// <summary>A gap longer than this is a loading screen or a visit to another window, not a frame.</summary>
    public const double LongestFrame = 1000;

    /// <summary>A frame this many times longer than usual is a hitch.</summary>
    public const double HitchFactor = 2.5;

    /// <summary>One percent of fewer frames than this is less than a single frame.</summary>
    private const int FewestFrames = 100;
    private const int FewestForPointOne = 1000;

    private readonly DurationHistogram _rendered = new();
    private readonly DurationHistogram _intervals = new();
    private readonly DurationHistogram _latencies = new();
    private double _changes;
    private long _changeCount, _hitches;

    /// <summary>Frames that reached the screen.</summary>
    public long Frames => _intervals.Count;

    /// <summary>The longest time a single frame stayed on the screen.</summary>
    public double LongestMs { get; private set; }

    /// <summary>The length of a typical frame.</summary>
    public double UsualMs => _intervals.Percentile(0.5);

    /// <summary>Counts a rendered frame, whether it was displayed or not.</summary>
    /// <param name="milliseconds">Time since the previous call of Present().</param>
    public void AddRendered(double milliseconds)
    {
        if (milliseconds is > 0 and <= LongestFrame)
        {
            _rendered.Add(milliseconds);
        }
    }

    /// <summary>Counts a frame that reached the screen.</summary>
    /// <param name="change">Difference to the previous frame, or null when the two cannot be compared.</param>
    public void AddDisplayed(double interval, double? change, bool isHitch, double? latency)
    {
        _intervals.Add(interval);
        LongestMs = Math.Max(LongestMs, interval);
        _hitches += isHitch ? 1 : 0;
        if (change is { } difference)
        {
            _changes += difference;
            _changeCount++;
        }

        if (latency is { } value and > 0)
        {
            _latencies.Add(value);
        }
    }

    public void Add(FrameStats other)
    {
        ArgumentNullException.ThrowIfNull(other);
        _rendered.Add(other._rendered);
        _intervals.Add(other._intervals);
        _latencies.Add(other._latencies);
        LongestMs = Math.Max(LongestMs, other.LongestMs);
        _hitches += other._hitches;
        _changes += other._changes;
        _changeCount += other._changeCount;
    }

    /// <summary>Null until there are enough frames to speak of one percent of them.</summary>
    public FrameSummary? Summarize() => _rendered.Count < FewestFrames
        ? null
        : new FrameSummary(
            Math.Round(1000 / _rendered.Average, 1),
            Math.Round(1000 / _rendered.AverageOfLongest(0.01), 1),
            _rendered.Count < FewestForPointOne ? null : Math.Round(1000 / _rendered.AverageOfLongest(0.001), 1),
            Math.Round(_changeCount > 0 ? _changes / _changeCount : 0, 3),
            _latencies.Count > 0 ? Math.Round(_latencies.Percentile(0.5), 2) : null,
            _hitches,
            Math.Round(LongestMs, 1));
}

/// <summary>Follows the display times of one swap chain and decides what counts as a hitch.</summary>
public sealed class PacingMeter
{
    private const int WarmUpFrames = 30;
    private const double Adaptation = 0.05;

    private double _usual, _previous;
    private int _seen;
    private bool _isHitching;

    public void Add(double interval, double? latency, FrameStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        if (interval is <= 0 or > FrameStats.LongestFrame)
        {
            (_usual, _previous, _seen, _isHitching) = (0, 0, 0, false);
            return;
        }

        double limit = _usual * FrameStats.HitchFactor;
        bool isLong = _seen >= WarmUpFrames && interval > limit;
        bool isComparable = _seen > 0 && !isLong && !_isHitching;
        stats.AddDisplayed(interval, isComparable ? Math.Abs(interval - _previous) : null, isLong && !_isHitching, latency);

        // A lasting drop of the frame rate is one hitch, and within a fraction of a second it becomes the new usual.
        _usual = _seen == 0 ? interval : _usual + (Adaptation * (Math.Min(interval, limit) - _usual));
        _previous = interval;
        _isHitching = isLong;
        _seen++;
    }
}
