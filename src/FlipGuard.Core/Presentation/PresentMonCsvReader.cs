using System.Globalization;

namespace FlipGuard.Core.Presentation;

/// <summary>
/// Turns PresentMon CSV lines into <see cref="PresentSample"/>. Columns are resolved by header name, so the reader
/// survives extra or reordered columns between PresentMon releases.
/// </summary>
public sealed class PresentMonCsvReader
{
    private const int MaxColumns = 64;
    private const string NotAvailable = "NA";

    private readonly Dictionary<string, string> _processNames = new(StringComparer.Ordinal);
    private int _columnCount;
    private int _processId, _swapChain, _runtime, _mode, _betweenPresents;
    private int _syncInterval, _tearing, _layer, _dropped, _displayTiming;
    private int _betweenDisplays, _untilDisplayed, _cpuBusy, _displayLatency;

    /// <summary>True once a header with every required column has been read.</summary>
    public bool HasHeader { get; private set; }

    /// <summary>Set when a header arrived but lacks a required column.</summary>
    public string? HeaderProblem { get; private set; }

    public long MalformedLines { get; private set; }

    /// <summary>The header as PresentMon wrote it, for copying frames to a file.</summary>
    public string? Header { get; private set; }

    public bool TryRead(string line, out PresentSample sample)
    {
        ArgumentNullException.ThrowIfNull(line);
        sample = default;

        var text = line.AsSpan().TrimStart('\uFEFF').TrimEnd();
        if (text.IsEmpty)
        {
            return false;
        }

        if (text.StartsWith("Application,", StringComparison.Ordinal))
        {
            Header = text.ToString();
            ReadHeader(Header.Split(','));
            return false;
        }

        if (!HasHeader)
        {
            return false;
        }

        Span<Range> ranges = stackalloc Range[MaxColumns];
        int count = text.Split(ranges, ',');

        // PresentMon writes the process name unquoted, so a comma in it shifts every column to the right.
        int shift = count - _columnCount;
        if (shift < 0 || count == MaxColumns)
        {
            MalformedLines++;
            return false;
        }

        var row = new Row(text, ranges[..count], shift);
        if (!row.TryInt(_processId, out int pid) || !row.TryHex(_swapChain, out ulong swapChain))
        {
            MalformedLines++;
            return false;
        }

        bool isDisplayed = IsDisplayed(row);
        sample = new PresentSample(
            Intern(row.Name),
            pid,
            swapChain,
            ParseRuntime(row[_runtime]),
            PresentModes.Parse(row[_mode]),
            isDisplayed,
            row.TryInt(_syncInterval, out int sync) ? sync : 0,
            row[_tearing] is "1",
            row.TryDouble(_betweenPresents, out double between) ? between : 0,
            row.TryInt(_layer, out int layer) ? layer : null,
            isDisplayed && row.TryDouble(_betweenDisplays, out double shown) ? shown : null,
            isDisplayed ? TimeToScreen(row) : null);
        return true;
    }

    /// <summary>PresentMon's "DisplayLatency". The layout FlipGuard asks for has only the two parts it consists of.</summary>
    private double? TimeToScreen(in Row row)
    {
        if (row.TryDouble(_displayLatency, out double latency))
        {
            return latency;
        }

        return row.TryDouble(_cpuBusy, out double busy) && row.TryDouble(_untilDisplayed, out double until) ? busy + until : null;
    }

    private bool IsDisplayed(in Row row)
    {
        if (_dropped >= 0)
        {
            return row[_dropped] is "0";
        }

        return _displayTiming < 0 || row[_displayTiming] is not NotAvailable;
    }

    private void ReadHeader(string[] columns)
    {
        int Find(params ReadOnlySpan<string> names)
        {
            foreach (string name in names)
            {
                int index = Array.IndexOf(columns, name);
                if (index >= 0)
                {
                    return index;
                }
            }

            return -1;
        }

        _columnCount = columns.Length;
        _processId = Find("ProcessID");
        _swapChain = Find("SwapChainAddress");
        _runtime = Find("PresentRuntime", "Runtime");
        _mode = Find("PresentMode");
        _betweenPresents = Find("MsBetweenPresents", "msBetweenPresents", "FrameTime");
        _syncInterval = Find("SyncInterval");
        _tearing = Find("AllowsTearing");
        _layer = Find("LayerIndex");
        _dropped = Find("Dropped");
        _displayTiming = Find("MsUntilDisplayed", "DisplayLatency");
        _betweenDisplays = Find("MsBetweenDisplayChange", "msBetweenDisplayChange");
        _untilDisplayed = Find("MsUntilDisplayed", "msUntilDisplayed");
        _cpuBusy = Find("MsCPUBusy", "CPUBusy");
        _displayLatency = Find("DisplayLatency");

        HasHeader = _processId > 0 && _swapChain > 0 && _runtime > 0 && _mode > 0 && _betweenPresents > 0;
        HeaderProblem = HasHeader
            ? null
            : "PresentMon returned a CSV without the required columns: " + string.Join(',', columns);
    }

    private string Intern(ReadOnlySpan<char> name)
    {
        var lookup = _processNames.GetAlternateLookup<ReadOnlySpan<char>>();
        if (lookup.TryGetValue(name, out string? known))
        {
            return known;
        }

        string created = name.ToString();
        _processNames[created] = created;
        return created;
    }

    private static PresentRuntime ParseRuntime(ReadOnlySpan<char> value) => value switch
    {
        "DXGI" => PresentRuntime.Dxgi,
        "D3D9" => PresentRuntime.D3D9,
        _ => PresentRuntime.Other,
    };

    private readonly ref struct Row(ReadOnlySpan<char> text, ReadOnlySpan<Range> ranges, int shift)
    {
        private readonly ReadOnlySpan<char> _text = text;
        private readonly ReadOnlySpan<Range> _ranges = ranges;

        public ReadOnlySpan<char> Name => _text[_ranges[0].Start.._ranges[shift].End];

        public ReadOnlySpan<char> this[int column] => column < 0 ? default : _text[_ranges[column + shift]];

        public bool TryInt(int column, out int value) =>
            int.TryParse(this[column], NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

        public bool TryDouble(int column, out double value) =>
            double.TryParse(this[column], NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

        public bool TryHex(int column, out ulong value)
        {
            var digits = this[column];
            if (digits.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                digits = digits[2..];
            }

            return ulong.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
        }
    }
}
