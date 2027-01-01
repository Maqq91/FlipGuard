namespace FlipGuard.Core.Presentation;

/// <summary>What one swap chain did in the requested window.</summary>
/// <param name="Fps">Rate of Present() calls, including frames that were later discarded.</param>
/// <param name="DisplayedFrames">Frames that reached the screen. Mode and share are computed from these only.</param>
public sealed record SwapChainView(
    string Process,
    int ProcessId,
    ulong SwapChain,
    PresentRuntime Runtime,
    double Fps,
    int DisplayedFrames,
    PresentMode Mode,
    double CleanShare,
    int SyncInterval,
    bool AllowsTearing,
    int? DisplayLayer);

/// <summary>Displayed frames counted since the previous drain, by mode.</summary>
public sealed class FrameCounts
{
    private readonly long[] _byMode = new long[PresentModes.Count];

    public long this[PresentMode mode] => _byMode[(int)mode];

    public long Total => _byMode.Sum();

    public long Clean
    {
        get
        {
            long clean = 0;
            for (int i = 0; i < _byMode.Length; i++)
            {
                clean += PresentModes.IsClean((PresentMode)i) ? _byMode[i] : 0;
            }

            return clean;
        }
    }

    public void Add(PresentMode mode, long frames = 1) => _byMode[(int)mode] += frames;

    public void Add(FrameCounts other)
    {
        ArgumentNullException.ThrowIfNull(other);
        for (int i = 0; i < _byMode.Length; i++)
        {
            _byMode[i] += other._byMode[i];
        }
    }

    public Dictionary<PresentMode, long> ToDictionary() =>
        Enum.GetValues<PresentMode>().Where(mode => this[mode] > 0).ToDictionary(mode => mode, mode => this[mode]);
}

/// <summary>Frames of one swap chain since the previous drain.</summary>
public sealed class FrameBatch
{
    public FrameCounts Counts { get; } = new();

    public FrameStats Stats { get; } = new();
}

/// <summary>
/// Thread-safe rolling aggregation of frames per swap chain. One thread adds samples, another takes snapshots.
/// </summary>
public sealed class PresentTelemetry(TimeProvider time)
{
    private const int SlotsPerSecond = 4;
    private const int RetainedSlots = 10 * SlotsPerSecond;

    private readonly Lock _gate = new();
    private readonly Dictionary<(int ProcessId, ulong SwapChain), Track> _tracks = [];
    private long _lastSampleAt = -1;

    /// <summary>Time since the last frame of any process, or null when nothing has arrived yet.</summary>
    public TimeSpan? SinceLastSample
    {
        get
        {
            long at = Interlocked.Read(ref _lastSampleAt);
            return at < 0 ? null : time.GetElapsedTime(at);
        }
    }

    public void Add(in PresentSample sample)
    {
        long now = time.GetTimestamp();
        Interlocked.Exchange(ref _lastSampleAt, now);

        lock (_gate)
        {
            var key = (sample.ProcessId, sample.SwapChain);
            if (!_tracks.TryGetValue(key, out var track))
            {
                track = new Track(sample.Process, sample.Runtime);
                _tracks.Add(key, track);
            }

            track.Add(SlotOf(now), sample);
        }
    }

    public IReadOnlyList<SwapChainView> Snapshot(TimeSpan window)
    {
        long current = SlotOf(time.GetTimestamp());
        long oldest = current - (long)Math.Ceiling(window.TotalSeconds * SlotsPerSecond);

        lock (_gate)
        {
            var views = new List<SwapChainView>(_tracks.Count);
            List<(int, ulong)>? dead = null;
            foreach (var (key, track) in _tracks)
            {
                track.Trim(current - RetainedSlots);
                if (track.IsEmpty)
                {
                    (dead ??= []).Add(key);
                }
                else if (track.View(key.ProcessId, key.SwapChain, oldest) is { } view)
                {
                    views.Add(view);
                }
            }

            dead?.ForEach(key => _tracks.Remove(key));
            return views;
        }
    }

    /// <summary>
    /// Returns the frames of one swap chain since the previous call and forgets those of all others the process
    /// has: launch screens and video players inside a game must not mix with its frames.
    /// </summary>
    public FrameBatch Drain(int processId, ulong? swapChain)
    {
        var result = new FrameBatch();
        lock (_gate)
        {
            foreach (var (key, track) in _tracks)
            {
                if (key.ProcessId == processId)
                {
                    result = key.SwapChain == swapChain ? track.Undrained : result;
                    track.Undrained = new FrameBatch();
                }
            }
        }

        return result;
    }

    public void Reset()
    {
        lock (_gate)
        {
            _tracks.Clear();
        }

        Interlocked.Exchange(ref _lastSampleAt, -1);
    }

    private long SlotOf(long timestamp) => timestamp / (time.TimestampFrequency / SlotsPerSecond);

    private sealed class Track(string process, PresentRuntime runtime)
    {
        private readonly Queue<Slot> _slots = new();
        private readonly PacingMeter _pacing = new();
        private Slot? _newest;
        private PresentSample _last;

        public FrameBatch Undrained { get; set; } = new();

        public bool IsEmpty => _slots.Count == 0;

        public void Add(long slotId, in PresentSample sample)
        {
            if (_newest is null || _newest.Id != slotId)
            {
                _newest = new Slot(slotId);
                _slots.Enqueue(_newest);
            }

            _newest.Presented++;
            _newest.Milliseconds += sample.MsBetweenPresents;
            _last = sample;
            Undrained.Stats.AddRendered(sample.MsBetweenPresents);
            if (sample.Displayed)
            {
                _newest.Displayed[(int)sample.Mode]++;
                Undrained.Counts.Add(sample.Mode);
                if (sample.MsBetweenDisplays is { } interval)
                {
                    _pacing.Add(interval, sample.MsToScreen, Undrained.Stats);
                }
            }
        }

        public void Trim(long expired)
        {
            while (_slots.TryPeek(out var slot) && slot.Id <= expired)
            {
                _slots.Dequeue();
            }

            if (_slots.Count == 0)
            {
                _newest = null;
            }
        }

        public SwapChainView? View(int processId, ulong swapChain, long oldest)
        {
            Span<int> modes = stackalloc int[PresentModes.Count];
            int presented = 0, displayed = 0;
            double ms = 0;
            foreach (var slot in _slots)
            {
                if (slot.Id <= oldest)
                {
                    continue;
                }

                for (int i = 0; i < modes.Length; i++)
                {
                    modes[i] += slot.Displayed[i];
                    displayed += slot.Displayed[i];
                }

                presented += slot.Presented;
                ms += slot.Milliseconds;
            }

            if (presented == 0)
            {
                return null;
            }

            int dominant = 0, clean = 0;
            for (int i = 0; i < modes.Length; i++)
            {
                dominant = modes[i] > modes[dominant] ? i : dominant;
                clean += PresentModes.IsClean((PresentMode)i) ? modes[i] : 0;
            }

            return new SwapChainView(
                process,
                processId,
                swapChain,
                runtime,
                ms > 0 ? presented * 1000.0 / ms : 0,
                displayed,
                (PresentMode)dominant,
                displayed > 0 ? (double)clean / displayed : 0,
                _last.SyncInterval,
                _last.AllowsTearing,
                _last.DisplayLayer);
        }
    }

    private sealed class Slot(long id)
    {
        public long Id { get; } = id;

        public int[] Displayed { get; } = new int[PresentModes.Count];

        public int Presented { get; set; }

        public double Milliseconds { get; set; }
    }
}
