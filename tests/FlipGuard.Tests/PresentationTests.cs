using FlipGuard.Core.Presentation;

namespace FlipGuard.Tests;

public sealed class PresentMonCsvReaderTests
{
    /// <summary>The layout of PresentMon 2.6.1 with the arguments FlipGuard uses, copied from a real PC.</summary>
    private const string Header261 =
        "Application,ProcessID,SwapChainAddress,PresentRuntime,SyncInterval,PresentFlags,VidPnSourceId,LayerIndex,AllowsTearing,PresentMode," +
        "TimeInMs,MsBetweenSimulationStart,MsBetweenPresents,MsBetweenDisplayChange,MsInPresentAPI,MsRenderPresentLatency,MsUntilDisplayed," +
        "CPUStartTimeInMs,MsBetweenAppStart,MsCPUBusy,MsCPUWait,MsAnimationError,AnimationTime,MsFlipDelay,PresentId";

    private static List<PresentSample> ReadAll(PresentMonCsvReader reader, IEnumerable<string> lines)
    {
        var samples = new List<PresentSample>();
        foreach (string line in lines)
        {
            if (reader.TryRead(line, out var sample))
            {
                samples.Add(sample);
            }
        }

        return samples;
    }

    /// <summary>Real traces from PresentMon's own regression suite.</summary>
    [Theory]
    [InlineData("test_case_0.csv", PresentMode.HardwareIndependentFlip, 29, 3)]
    [InlineData("test_case_0.csv", PresentMode.ComposedFlip, 20, 2)]
    [InlineData("test_case_0.csv", PresentMode.ComposedCopyGpu, 69, 3)]
    [InlineData("test_case_0.csv", PresentMode.HardwareLegacyFlip, 34, 0)]
    [InlineData("test_case_3.csv", PresentMode.HardwareComposedIndependentFlip, 31, 0)]
    [InlineData("test_case_4.csv", PresentMode.HardwareIndependentFlip, 33, 0)]
    public void Reads_real_PresentMon_traces(string file, PresentMode mode, int displayed, int dropped)
    {
        var reader = new PresentMonCsvReader();
        var samples = ReadAll(reader, File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", file)));

        var ofMode = samples.Where(sample => sample.Process == "Presenter.exe" && sample.Mode == mode).ToList();
        Assert.Equal(displayed, ofMode.Count(sample => sample.Displayed));
        Assert.Equal(dropped, ofMode.Count(sample => !sample.Displayed));
        Assert.Equal(0, reader.MalformedLines);
        Assert.Null(reader.HeaderProblem);
    }

    [Fact]
    public void Reads_the_layout_that_FlipGuard_requests_from_2_6_1()
    {
        var reader = new PresentMonCsvReader();
        var sample = Assert.Single(ReadAll(reader,
        [
            Header261,
            "Game.exe,12148,0x274BE040,DXGI,0,512,0,0,1,Hardware Composed: Independent Flip,10.3057,NA,2.83930000000000,3.05790000000000," +
            "1.67850000000000,0.61220000000000,0.6186,9.1302,2.8540,1.1755,1.6785,-0.2018,9.1302,NA,0",
        ]));

        Assert.Equal("Game.exe", sample.Process);
        Assert.Equal(12148, sample.ProcessId);
        Assert.Equal(0x274BE040UL, sample.SwapChain);
        Assert.Equal(PresentRuntime.Dxgi, sample.Runtime);
        Assert.Equal(PresentMode.HardwareComposedIndependentFlip, sample.Mode);
        Assert.True(sample.Displayed);
        Assert.True(sample.AllowsTearing);
        Assert.Equal(0, sample.DisplayLayer);
        Assert.Equal(2.8393, sample.MsBetweenPresents, 4);
        Assert.Equal(3.0579, sample.MsBetweenDisplays!.Value, 4);

        // The CPU started this frame at 9.1302, presented it at 10.3057, and it was on the screen 0.6186 later.
        Assert.Equal(10.3057 + 0.6186 - 9.1302, sample.MsToScreen!.Value, 4);
        Assert.Equal(Header261, reader.Header);
    }

    [Fact]
    public void Marks_frames_without_display_time_as_dropped()
    {
        var reader = new PresentMonCsvReader();
        var sample = Assert.Single(ReadAll(reader,
        [
            Header261,
            "cs2.exe,4242,0x1,DXGI,0,512,0,0,1,Composed: Flip,1.25,NA,1.4,NA,0.05,0.9,NA,1.24,1.4,1.3,0.1,NA,NA,NA,77",
        ]));
        Assert.False(sample.Displayed);
        Assert.Null(sample.MsBetweenDisplays);
        Assert.Null(sample.MsToScreen);
    }

    [Fact]
    public void Survives_a_comma_in_the_process_name()
    {
        var reader = new PresentMonCsvReader();
        var sample = Assert.Single(ReadAll(reader,
        [
            "Application,ProcessID,SwapChainAddress,Runtime,PresentMode,MsBetweenPresents",
            "Run, Fast.exe,9,0xA,DXGI,Hardware: Independent Flip,4.0",
        ]));
        Assert.Equal("Run, Fast.exe", sample.Process);
        Assert.Equal(9, sample.ProcessId);
        Assert.Equal(PresentMode.HardwareIndependentFlip, sample.Mode);
    }

    [Fact]
    public void Reports_a_header_without_present_mode()
    {
        var reader = new PresentMonCsvReader();
        Assert.False(reader.TryRead("Application,ProcessID,SwapChainAddress,PresentRuntime,MsBetweenPresents", out _));
        Assert.False(reader.HasHeader);
        Assert.NotNull(reader.HeaderProblem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("cs2.exe,notanumber,0x1,DXGI,Composed: Flip,1.0")]
    [InlineData("warning: 12 ETW events were lost.")]
    public void Ignores_lines_that_are_not_frames(string line)
    {
        var reader = new PresentMonCsvReader();
        reader.TryRead("Application,ProcessID,SwapChainAddress,PresentRuntime,PresentMode,MsBetweenPresents", out _);
        Assert.False(reader.TryRead(line, out _));
    }

    [Fact]
    public void Every_mode_round_trips_through_its_PresentMon_name()
    {
        foreach (var mode in Enum.GetValues<PresentMode>())
        {
            Assert.Equal(mode, PresentModes.Parse(PresentModes.Describe(mode).PresentMonName));
            Assert.Equal(mode, PresentModes.Describe(mode).Mode);
        }
    }
}

public sealed class DurationHistogramTests
{
    [Fact]
    public void Percentiles_are_accurate_to_half_a_percent()
    {
        var histogram = new DurationHistogram();
        for (int i = 1; i <= 10_000; i++)
        {
            histogram.Add(i / 1000.0);
        }

        foreach (double share in new[] { 0.1, 0.5, 0.9, 0.99 })
        {
            Assert.InRange(histogram.Percentile(share) / (share * 10), 0.99, 1.01);
        }

        // 9.901 to 10 ms average 9.9505, and the whole range 5.0005.
        Assert.InRange(histogram.AverageOfLongest(0.01) / 9.9505, 0.995, 1.005);
        Assert.Equal(5.0005, histogram.Average, 0.001);
    }

    [Fact]
    public void Extremes_land_in_the_outer_bins_and_empty_is_zero()
    {
        var histogram = new DurationHistogram();
        Assert.Equal(0, histogram.Percentile(0.5));
        Assert.Equal(0, histogram.AverageOfLongest(0.01));
        Assert.Equal(0, histogram.Average);

        histogram.Add(0);
        histogram.Add(1e9);
        Assert.Equal(2, histogram.Count);
        Assert.InRange(histogram.AverageOfLongest(0.01), 1900, 2100);
    }

    [Fact]
    public void Adding_histograms_equals_adding_entries()
    {
        var (left, right, both) = (new DurationHistogram(), new DurationHistogram(), new DurationHistogram());
        for (int i = 0; i < 1000; i++)
        {
            double value = 2 + (i % 37 * 0.1);
            (i % 2 == 0 ? left : right).Add(value);
            both.Add(value);
        }

        left.Add(right);
        Assert.Equal(both.Count, left.Count);
        Assert.Equal(both.Average, left.Average, 1e-9);
        Assert.Equal(both.Percentile(0.9), left.Percentile(0.9), 1e-9);
    }
}

public sealed class FramePacingTests
{
    private readonly PacingMeter _meter = new();
    private readonly FrameStats _stats = new();

    private void Play(int frames, Func<int, double> interval, double latency = 5)
    {
        for (int i = 0; i < frames; i++)
        {
            _stats.AddRendered(interval(i));
            _meter.Add(interval(i), latency, _stats);
        }
    }

    [Fact]
    public void Even_frames_have_no_jitter_and_no_hitch()
    {
        Play(1000, _ => 4);
        var summary = _stats.Summarize()!;
        Assert.Equal((250, 250, 250), (summary.AverageFps, summary.OnePercentLow, summary.PointOnePercentLow));
        Assert.Equal(0, summary.JitterMs);
        Assert.Equal(5, summary.LatencyMs!.Value, 0.05);
        Assert.Equal(0, summary.Hitches);
        Assert.Equal(4, summary.LongestMs);
    }

    [Fact]
    public void Alternating_frames_average_the_same_rate_but_show_jitter()
    {
        Play(1000, i => i % 2 == 0 ? 3 : 5);
        Assert.Equal(2, _stats.Summarize()!.JitterMs, 0.01);
        Assert.Equal(0, _stats.Summarize()!.Hitches);
    }

    /// <summary>10 000 frames: 9 890 of 4 ms, 100 of 8 ms and 10 of 20 ms, worked out by hand.</summary>
    [Fact]
    public void Lows_are_the_average_rate_of_the_slowest_frames()
    {
        Play(10_000, i => i % 1000 == 999 ? 20 : i % 100 == 50 ? 8 : 4);
        var summary = _stats.Summarize()!;

        // The slowest 100 frames are the ten of 20 ms and ninety of 8 ms: 920 ms in total.
        Assert.Equal(100 / 0.920, summary.OnePercentLow, 0.1);
        Assert.Equal(50, summary.PointOnePercentLow!.Value, 0.1);
        Assert.Equal(10_000 / ((9_890 * 0.004) + (100 * 0.008) + (10 * 0.020)), summary.AverageFps, 0.1);
    }

    [Fact]
    public void Frame_rates_count_frames_that_never_reached_the_screen_too()
    {
        for (int i = 0; i < 2000; i++)
        {
            _stats.AddRendered(1000.0 / 700);
            if (i % 2 == 0)
            {
                _meter.Add(1000.0 / 350, 5, _stats);
            }
        }

        Assert.Equal(700, _stats.Summarize()!.AverageFps, 0.1);
        Assert.Equal(1000.0 / 350, _stats.UsualMs, 0.05);
    }

    [Fact]
    public void Less_than_a_thousand_frames_have_no_zero_point_one_percent()
    {
        Play(999, _ => 4);
        Assert.Null(_stats.Summarize()!.PointOnePercentLow);
        Assert.NotEqual(0, _stats.Summarize()!.OnePercentLow);
    }

    [Fact]
    public void Single_long_frame_is_one_hitch_and_leaves_the_jitter_alone()
    {
        Play(1000, i => i == 500 ? 40 : 4);
        var summary = _stats.Summarize()!;
        Assert.Equal(1, summary.Hitches);
        Assert.Equal(40, summary.LongestMs);
        Assert.Equal(0, summary.JitterMs);
    }

    [Fact]
    public void Lasting_drop_of_the_frame_rate_is_one_hitch_not_hundreds()
    {
        Play(500, _ => 3);
        Play(500, _ => 16);
        Assert.Equal(1, _stats.Summarize()!.Hitches);
    }

    [Fact]
    public void Loading_screen_is_neither_a_frame_nor_a_hitch()
    {
        Play(500, _ => 4);
        Play(1, _ => 7000);
        Play(500, _ => 8);
        var summary = _stats.Summarize()!;
        Assert.Equal(1000, _stats.Frames);
        Assert.Equal(0, summary.Hitches);
        Assert.Equal(8, summary.LongestMs);
        Assert.Equal(125, summary.OnePercentLow);
    }

    [Fact]
    public void Too_few_frames_give_no_numbers()
    {
        Play(99, _ => 4);
        Assert.Null(_stats.Summarize());
    }
}

public sealed class PresentTelemetryTests
{
    private readonly ManualTime _time = new();
    private readonly PresentTelemetry _telemetry;

    public PresentTelemetryTests() => _telemetry = new PresentTelemetry(_time);

    private void Play(double seconds, double fps, Func<int, PresentSample> frame)
    {
        int count = (int)(seconds * fps);
        for (int i = 0; i < count; i++)
        {
            _time.Advance(1 / fps);
            _telemetry.Add(frame(i));
        }
    }

    [Fact]
    public void Dropped_frames_do_not_look_like_a_detour()
    {
        // 700 FPS on a 360 Hz panel: about half of the frames are discarded and keep the label "Composed: Flip".
        Play(3, 700, i => i % 2 == 0
            ? Make.Frame(PresentMode.HardwareIndependentFlip, ms: 1000.0 / 700)
            : Make.Frame(PresentMode.ComposedFlip, displayed: false, ms: 1000.0 / 700));

        var view = Assert.Single(_telemetry.Snapshot(TimeSpan.FromSeconds(2)));
        Assert.Equal(700, view.Fps, 0.5);
        Assert.Equal(PresentMode.HardwareIndependentFlip, view.Mode);
        Assert.Equal(1, view.CleanShare);
    }

    [Fact]
    public void Window_forgets_older_frames()
    {
        Play(2, 100, _ => Make.Frame(PresentMode.ComposedFlip, ms: 10));
        Play(3, 100, _ => Make.Frame(PresentMode.HardwareIndependentFlip, ms: 10));

        var view = Assert.Single(_telemetry.Snapshot(TimeSpan.FromSeconds(2)));
        Assert.Equal(1, view.CleanShare);
        Assert.Equal(100, view.Fps, 0.5);
    }

    [Fact]
    public void Mixed_modes_give_a_share()
    {
        Play(2, 100, i => Make.Frame(i % 4 == 0 ? PresentMode.ComposedFlip : PresentMode.HardwareIndependentFlip, ms: 10));
        var view = Assert.Single(_telemetry.Snapshot(TimeSpan.FromSeconds(2)));
        Assert.Equal(0.75, view.CleanShare, 0.02);
        Assert.Equal(PresentMode.HardwareIndependentFlip, view.Mode);
    }

    [Fact]
    public void Silent_swap_chains_disappear()
    {
        Play(1, 60, _ => Make.Frame());
        _time.Advance(30);
        Assert.Empty(_telemetry.Snapshot(TimeSpan.FromSeconds(2)));
        Assert.True(_telemetry.SinceLastSample > TimeSpan.FromSeconds(29));
    }

    [Fact]
    public void Drain_counts_every_displayed_frame_once()
    {
        Play(1, 100, i => Make.Frame(displayed: i % 10 != 0));
        var first = _telemetry.Drain(Make.GameId, 1);
        Assert.Equal(90, first.Counts.Total);
        Assert.Equal(90, first.Stats.Frames);
        Assert.Equal(0, _telemetry.Drain(Make.GameId, 1).Counts.Total);

        Play(1, 100, _ => Make.Frame(PresentMode.ComposedFlip));
        var second = _telemetry.Drain(Make.GameId, 1).Counts;
        Assert.Equal(100, second[PresentMode.ComposedFlip]);
        Assert.Equal(0, second.Clean);
    }

    [Fact]
    public void Drain_leaves_out_other_swap_chains_of_the_game()
    {
        Play(1, 100, i => Make.Frame(i % 5 == 0 ? PresentMode.ComposedFlip : PresentMode.HardwareIndependentFlip, swapChain: i % 5 == 0 ? 2UL : 1UL));
        var main = _telemetry.Drain(Make.GameId, 1).Counts;
        Assert.Equal((80L, 80L), (main.Total, main.Clean));
        Assert.Equal(0, _telemetry.Drain(Make.GameId, 2).Counts.Total);
    }
}

public sealed class FrameRecordingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("flipguard-recording").FullName;
    private readonly ManualTime _time = new();
    private readonly FrameRecording _recording;

    public FrameRecordingTests() => _recording = new FrameRecording(_time, _folder);

    public void Dispose()
    {
        _recording.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private RecordingProgress Tick(bool isMeasured = true, int? processId = Make.GameId, int frames = 100)
    {
        var (meter, stats) = (new PacingMeter(), new FrameStats());
        for (int i = 0; i < frames; i++)
        {
            _recording.OnFrame($"cs2.exe,{Make.GameId},{i}", Make.GameId);
            _recording.OnFrame("chrome.exe,20,0", 20);
            stats.AddRendered(5);
            meter.Add(5, 4, stats);
        }

        _time.Advance(0.5);
        return _recording.Update(processId, "cs2", isMeasured, stats);
    }

    [Fact]
    public void Waits_for_the_game_then_records_for_the_requested_time()
    {
        _recording.OnHeader("Application,ProcessID,Number");
        Assert.Equal(RecordingPhase.Idle, Tick().Phase);

        _recording.Request(TimeSpan.FromSeconds(10));
        Assert.Equal(RecordingPhase.Waiting, Tick(isMeasured: false).Phase);
        Assert.Equal(RecordingPhase.Running, Tick().Phase);
        Assert.Equal(RecordingPhase.Running, Tick().Phase);

        RecordingProgress last = RecordingProgress.None;
        for (int i = 0; i < 19; i++)
        {
            last = Tick();
        }

        Assert.Equal(RecordingPhase.Finished, last.Phase);
        Assert.Equal(2000, last.Frames);
        Assert.Equal((200, 200), (last.Summary!.AverageFps, last.Summary.OnePercentLow));

        string[] lines = File.ReadAllLines(last.Path!);
        Assert.Equal("Application,ProcessID,Number", lines[0]);
        Assert.Equal(2001, lines.Length);
        Assert.DoesNotContain(lines, line => line.StartsWith("chrome", StringComparison.Ordinal));
        Assert.Equal(RecordingPhase.Finished, Tick().Phase);
    }

    [Fact]
    public void Ends_early_when_the_game_does_and_keeps_what_it_has()
    {
        _recording.OnHeader("header");
        _recording.Request(TimeSpan.FromSeconds(60));
        Tick();
        Tick();
        var last = Tick(processId: null, frames: 0);
        Assert.Equal(RecordingPhase.Finished, last.Phase);
        Assert.Equal(101, File.ReadAllLines(last.Path!).Length);
    }

    [Fact]
    public void Can_be_called_off_before_it_starts()
    {
        _recording.Request(TimeSpan.FromSeconds(60));
        _recording.Cancel();
        Assert.Equal(RecordingPhase.Idle, _recording.Progress.Phase);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void Folder_that_cannot_be_written_is_a_readable_failure()
    {
        string blocked = Path.Combine(_folder, "file");
        File.WriteAllText(blocked, "");
        using var recording = new FrameRecording(_time, blocked);
        recording.OnHeader("header");
        recording.Request(TimeSpan.FromSeconds(60));
        var progress = recording.Update(Make.GameId, "cs2", true, new FrameStats());
        Assert.Equal(RecordingPhase.Failed, progress.Phase);
        Assert.NotEmpty(progress.Problem!);
    }

    [Fact]
    public void Name_of_the_game_cannot_leave_the_folder()
    {
        _recording.OnHeader("header");
        _recording.Request(TimeSpan.FromSeconds(60));
        string path = _recording.Update(Make.GameId, @"..\evil: game", true, new FrameStats()).Path!;
        Assert.Equal(_folder, Path.GetDirectoryName(path));
        Assert.StartsWith("2026-", Path.GetFileName(path), StringComparison.Ordinal);
        Assert.EndsWith(" .._evil_ game.csv", path, StringComparison.Ordinal);
    }
}
