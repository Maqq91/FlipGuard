namespace FlipGuard.Core.Presentation;

/// <summary>
/// Counts durations in bins that are one percent wide, together with the exact sum of each bin. Hours of frames fit in a
/// few kilobytes. The average is exact, percentiles and the average of the longest entries are accurate to half a percent.
/// </summary>
public sealed class DurationHistogram
{
    private const double Shortest = 0.05;
    private const double Longest = 2000;

    private static readonly double BinWidth = Math.Log(1.01);
    private static readonly int Bins = BinOf(Longest) + 1;

    private readonly int[] _counts = new int[Bins];
    private readonly double[] _sums = new double[Bins];

    public long Count { get; private set; }

    /// <summary>Average of all entries, 0 when there are none.</summary>
    public double Average => Count == 0 ? 0 : _sums.Sum() / Count;

    public void Add(double milliseconds)
    {
        double value = Math.Clamp(milliseconds, Shortest, Longest);
        int bin = BinOf(value);
        _counts[bin]++;
        _sums[bin] += value;
        Count++;
    }

    public void Add(DurationHistogram other)
    {
        ArgumentNullException.ThrowIfNull(other);
        for (int i = 0; i < _counts.Length; i++)
        {
            _counts[i] += other._counts[i];
            _sums[i] += other._sums[i];
        }

        Count += other.Count;
    }

    /// <summary>The duration that the given share of entries does not exceed, 0.5 for the median.</summary>
    public double Percentile(double share)
    {
        double rank = share * Count;
        long seen = 0;
        for (int i = 0; i < _counts.Length; i++)
        {
            seen += _counts[i];
            if (_counts[i] > 0 && seen >= rank)
            {
                return _sums[i] / _counts[i];
            }
        }

        return 0;
    }

    /// <summary>Average of the longest entries, 0.01 for the slowest one percent.</summary>
    public double AverageOfLongest(double share)
    {
        if (Count == 0)
        {
            return 0;
        }

        long wanted = Math.Max(1, (long)Math.Round(Count * share)), left = wanted;
        double sum = 0;
        for (int i = _counts.Length - 1; i >= 0 && left > 0; i--)
        {
            if (_counts[i] > 0)
            {
                // Only the last bin can be used in part, and then its average stands for the frames taken from it.
                long taken = Math.Min(left, _counts[i]);
                sum += taken * (_sums[i] / _counts[i]);
                left -= taken;
            }
        }

        return sum / wanted;
    }

    private static int BinOf(double milliseconds) => (int)(Math.Log(milliseconds / Shortest) / BinWidth);
}
