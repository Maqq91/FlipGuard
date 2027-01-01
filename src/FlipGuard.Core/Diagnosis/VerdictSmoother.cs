namespace FlipGuard.Core.Diagnosis;

/// <summary>
/// Hides the noise of mode switches: a fresh focus is "measuring" for a moment, and a change of level has to hold before
/// it is reported. Updated texts of an unchanged level pass through immediately.
/// </summary>
public sealed class VerdictSmoother(TimeProvider time)
{
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Frames are reported a moment late, so the window that caused a detour is often gone before the detour is. Its name
    /// stays on for this long.
    /// </summary>
    public static readonly TimeSpan CauseMemory = TimeSpan.FromSeconds(5);

    private long? _measuringSince;
    private Verdict? _reported;
    private VerdictLevel _pendingLevel;
    private long _pendingSince;
    private long _explainedAt;

    public Verdict Apply(Verdict raw)
    {
        ArgumentNullException.ThrowIfNull(raw);
        long now = time.GetTimestamp();

        if (raw.Level is VerdictLevel.Idle or VerdictLevel.NotReady or VerdictLevel.Drifted or VerdictLevel.Paused)
        {
            _measuringSince = null;
            return Report(raw, now);
        }

        _measuringSince ??= now;
        if (raw.Level == VerdictLevel.Measuring || time.GetElapsedTime(_measuringSince.Value, now) < SettleTime)
        {
            return Report(VerdictEngine.Measuring, now);
        }

        if (_reported is null || _reported.Level == raw.Level || _reported.Level == VerdictLevel.Measuring)
        {
            return Report(raw, now);
        }

        if (_pendingLevel != raw.Level)
        {
            _pendingLevel = raw.Level;
            _pendingSince = now;
        }

        return time.GetElapsedTime(_pendingSince, now) >= HoldTime ? Report(raw, now) : _reported;
    }

    private Verdict Report(Verdict verdict, long now)
    {
        if (verdict.IsExplained)
        {
            _explainedAt = now;
        }
        else if (_reported is { Level: VerdictLevel.Detour } previous && time.GetElapsedTime(_explainedAt, now) < CauseMemory)
        {
            verdict = verdict with { Causes = previous.Causes };
        }

        _reported = verdict;
        _pendingLevel = verdict.Level;
        _pendingSince = now;
        return verdict;
    }
}
