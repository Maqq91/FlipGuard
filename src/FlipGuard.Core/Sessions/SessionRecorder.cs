using System.Globalization;
using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;

namespace FlipGuard.Core.Sessions;

/// <summary>Frame times of one engine tick, for the live chart.</summary>
/// <param name="At">Seconds since the session started.</param>
public sealed record FramePulse(double At, double UsualMs, double LongestMs)
{
    public bool IsHitch => LongestMs > UsualMs * FrameStats.HitchFactor;
}

/// <summary>Everything the sensors know at one tick.</summary>
/// <param name="IsInRefreshRange">Null when the refresh rate of the monitor is unknown.</param>
/// <param name="IsVrrActive">Null when the driver could not be asked.</param>
/// <param name="FocusedProcess">Who has the focus instead of the game, or null when that is unknown.</param>
public sealed record SessionTick(
    Verdict Verdict,
    FrameBatch Frames,
    IReadOnlyList<OverlayFinding> Overlays,
    MonitorInfo? Monitor,
    bool? IsInRefreshRange,
    bool? IsVrrActive,
    string? FocusedProcess = null);

/// <summary>Accumulates one play session. Call <see cref="Tick"/> once per engine tick.</summary>
/// <param name="driftedSettings">Ids of watched settings that are on.</param>
public sealed class SessionRecorder(string game, DateTimeOffset startedAt, IReadOnlyList<string> driftedSettings)
{
    /// <summary>Shorter runs are launchers, menus or tests and would only clutter the history.</summary>
    public static readonly TimeSpan MinimumLength = TimeSpan.FromSeconds(20);

    /// <summary>How much of the session the live chart shows.</summary>
    public static readonly TimeSpan PulseLength = TimeSpan.FromSeconds(60);

    /// <summary>Ticks come twice a second. A longer pause means the PC slept, and nothing is known about that time.</summary>
    private const double LongestTick = 5;

    /// <summary>A browser tab that animates now and then should not fill the log.</summary>
    private const double OverlayMemory = 30;

    private const double MinuteLength = 60;

    /// <summary>Minutes follow the clock, so that they match the times of the events.</summary>
    private readonly double _secondsIntoMinute = startedAt.TimeOfDay.TotalSeconds % MinuteLength;

    private readonly FrameCounts _frames = new();
    private readonly FrameStats _stats = new();
    private readonly Queue<FramePulse> _pulse = new();
    private readonly List<SessionMinute> _minutes = [];
    private readonly List<TimelineSegment> _timeline = [];
    private readonly List<SessionEvent> _events = [];
    private readonly Dictionary<string, (OverlayFinding Finding, double Seconds)> _overlays = [];
    private readonly Dictionary<string, double> _overlaySeenAt = [];
    private double _measuredSeconds, _inRangeSeconds, _rangeKnownSeconds, _vrrSeconds, _vrrKnownSeconds;
    private double _elapsed, _minute;
    private FrameStats _minuteStats = new();
    private VerdictLevel _lastLevel = VerdictLevel.Measuring;
    private bool _isDetoured;
    private SessionDisplay? _display;

    public string Game { get; } = game;

    public IReadOnlyList<TimelineSegment> Timeline => _timeline;

    public IReadOnlyList<SessionEvent> Events => _events;

    public IReadOnlyCollection<FramePulse> Pulse => _pulse;

    public double MeasuredSeconds => _measuredSeconds;

    public FrameSummary? Pacing => _stats.Summarize();

    public void Tick(DateTimeOffset now, SessionTick tick)
    {
        ArgumentNullException.ThrowIfNull(tick);
        double at = Math.Max(_elapsed, (now - startedAt).TotalSeconds);
        double step = at - _elapsed;
        var route = tick.Verdict.Level switch
        {
            _ when step > LongestTick => Route.Gap,
            VerdictLevel.Clear or VerdictLevel.Caution => Route.Direct,
            VerdictLevel.Detour => Route.Detour,
            _ => Route.Gap,
        };

        Extend(route, _elapsed, at);
        NoteLevel(tick, at);
        _elapsed = at;
        while (_pulse.TryPeek(out var oldest) && oldest.At < at - PulseLength.TotalSeconds)
        {
            _pulse.Dequeue();
        }

        if (route == Route.Gap)
        {
            return;
        }

        NoteOverlays(tick.Overlays, at);
        Measure(tick, at, step);
    }

    /// <summary>Returns null for sessions too short to say anything.</summary>
    public SessionRecord? Finish(DateTimeOffset endedAt) => _measuredSeconds < MinimumLength.TotalSeconds || _frames.Total == 0
        ? null
        : new SessionRecord
        {
            Id = startedAt.ToUniversalTime().ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture),
            Game = Game,
            StartedAt = startedAt,
            EndedAt = endedAt,
            MeasuredSeconds = Math.Round(_measuredSeconds, 1),
            Frames = _frames.ToDictionary(),
            AverageFps = Pacing?.AverageFps ?? Math.Round(_frames.Total / _measuredSeconds, 1),
            Pacing = Pacing,
            InRefreshRangeShare = _rangeKnownSeconds > 0 ? Math.Round(_inRangeSeconds / _rangeKnownSeconds, 4) : null,
            VrrShare = _vrrKnownSeconds > 0 ? Math.Round(_vrrSeconds / _vrrKnownSeconds, 4) : null,
            Display = _display,
            Overlays = [.. _overlays.Select(pair => new SessionOverlay(
                pair.Key, pair.Value.Finding.Name, pair.Value.Finding.Kind, Math.Round(pair.Value.Seconds, 1)))],
            DriftedSettings = driftedSettings,
            Timeline = [.. _timeline.Select(segment => segment with { Start = Math.Round(segment.Start, 1), End = Math.Round(segment.End, 1) })],
            Events = [.. _events],
            Minutes = CurrentMinute() is { } last ? [.. _minutes, last] : [.. _minutes],
        };

    private void Measure(SessionTick tick, double at, double step)
    {
        _measuredSeconds += step;
        _frames.Add(tick.Frames.Counts);
        _stats.Add(tick.Frames.Stats);
        NoteMinute(tick.Frames.Stats, at - step);
        if (tick.Frames.Stats.Frames > 0)
        {
            _pulse.Enqueue(new FramePulse(at, tick.Frames.Stats.UsualMs, tick.Frames.Stats.LongestMs));
        }

        if (tick.Monitor is { } monitor)
        {
            _display = new SessionDisplay(monitor.Name, monitor.Connection, monitor.Bounds.Width, monitor.Bounds.Height, monitor.RefreshHz);
        }

        if (tick.IsInRefreshRange is { } inRange)
        {
            _rangeKnownSeconds += step;
            _inRangeSeconds += inRange ? step : 0;
        }

        if (tick.IsVrrActive is { } vrr)
        {
            _vrrKnownSeconds += step;
            _vrrSeconds += vrr ? step : 0;
        }

        foreach (var overlay in tick.Overlays.Where(overlay => !overlay.IsMinor))
        {
            double seconds = _overlays.TryGetValue(overlay.Key, out var known) ? known.Seconds : 0;
            _overlays[overlay.Key] = (overlay, seconds + step);
        }
    }

    private void NoteMinute(FrameStats stats, double from)
    {
        double minute = Math.Floor((from + _secondsIntoMinute) / MinuteLength);
        if (minute > _minute)
        {
            if (CurrentMinute() is { } finished)
            {
                _minutes.Add(finished);
            }

            _minute = minute;
            _minuteStats = new FrameStats();
        }

        _minuteStats.Add(stats);
    }

    private SessionMinute? CurrentMinute()
    {
        // Rounded up, because a start even a little too early would read as the minute before.
        double start = Math.Ceiling(((_minute * MinuteLength) - _secondsIntoMinute) * 1000) / 1000;
        return _minuteStats.Summarize() is { } pacing ? new SessionMinute(Math.Max(0, start), pacing) : null;
    }

    private void Extend(Route route, double from, double to)
    {
        if (to <= from)
        {
            return;
        }

        if (_timeline.Count > 0 && _timeline[^1].Route == route)
        {
            _timeline[^1] = _timeline[^1] with { End = to };
        }
        else
        {
            _timeline.Add(new TimelineSegment(from, to, route));
        }
    }

    private void NoteLevel(SessionTick tick, double at)
    {
        var level = tick.Verdict.Level;
        if (level == _lastLevel || level == VerdictLevel.Measuring)
        {
            return;
        }

        _lastLevel = level;
        SessionEvent? note = level switch
        {
            VerdictLevel.Detour => new SessionEvent(
                at, SessionEventKind.Detour, tick.Verdict.Causes[0].Overlay?.Name, Cause: tick.Verdict.Causes[0].Kind),
            VerdictLevel.NoData => new SessionEvent(at, SessionEventKind.NoData),
            VerdictLevel.Paused => new SessionEvent(at, SessionEventKind.FocusLost, tick.FocusedProcess),
            VerdictLevel.Clear or VerdictLevel.Caution when _isDetoured => new SessionEvent(at, SessionEventKind.Recovered),
            _ => null,
        };
        _isDetoured = level == VerdictLevel.Detour || (_isDetoured && level is VerdictLevel.Paused or VerdictLevel.NoData);
        if (note is not null)
        {
            _events.Add(note with { At = Math.Round(at, 1) });
        }
    }

    /// <summary>Logs each overlay when it shows up. Windows above the game are left to the detour they cause.</summary>
    private void NoteOverlays(IReadOnlyList<OverlayFinding> overlays, double at)
    {
        foreach (var overlay in overlays.Where(overlay => overlay.RaisesCaution))
        {
            bool isNew = !_overlaySeenAt.TryGetValue(overlay.Key, out double seenAt) || at - seenAt > OverlayMemory;
            _overlaySeenAt[overlay.Key] = at;
            if (isNew && !(overlay.Kind == OverlayKind.WindowAbove && _isDetoured))
            {
                _events.Add(new SessionEvent(Math.Round(at, 1), SessionEventKind.Overlay, overlay.Name, overlay.Kind));
            }
        }
    }
}
