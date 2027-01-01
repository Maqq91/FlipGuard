using System.Globalization;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

namespace FlipGuard.Tests;

public sealed class SessionRecorderTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
    private static readonly Verdict Clear = new(VerdictLevel.Clear, VerdictReason.Direct);
    private static readonly Verdict Detour = new(VerdictLevel.Detour, VerdictReason.Composed) { Causes = [new Cause(CauseKind.WindowAbove, Make.Overlay())] };

    private static SessionTick Tick(Verdict verdict, PresentMode mode, IReadOnlyList<OverlayFinding>? overlays = null, double frameTime = 5)
    {
        var (batch, meter) = (new FrameBatch(), new PacingMeter());
        for (int i = 0; i < 500 / frameTime; i++)
        {
            batch.Counts.Add(mode);
            batch.Stats.AddRendered(frameTime);
            meter.Add(frameTime, 6, batch.Stats);
        }

        return new SessionTick(verdict, batch, overlays ?? [], Make.Pulsar, true, true);
    }

    private static double Play(SessionRecorder recorder, double from, double seconds, Verdict verdict, PresentMode mode, IReadOnlyList<OverlayFinding>? overlays = null)
    {
        for (double t = from + 0.5; t <= from + seconds; t += 0.5)
        {
            recorder.Tick(Start.AddSeconds(t), Tick(verdict, mode, overlays));
        }

        return from + seconds;
    }

    [Fact]
    public void Collects_frames_timeline_events_and_overlay_time()
    {
        var recorder = new SessionRecorder("cs2", Start, ["chrome-gpu"]);
        double t = Play(recorder, 0, 30, Clear, PresentMode.HardwareIndependentFlip);
        t = Play(recorder, t, 10, Detour, PresentMode.ComposedFlip, [Make.Overlay(), Make.Overlay(name: "Shell", minor: true)]);
        t = Play(recorder, t, 20, Clear, PresentMode.HardwareIndependentFlip);

        var session = recorder.Finish(Start.AddSeconds(t));
        Assert.NotNull(session);
        Assert.Equal(60, session.MeasuredSeconds);
        Assert.Equal(200, session.AverageFps);
        Assert.Equal(10_000, session.Frames[PresentMode.HardwareIndependentFlip]);
        Assert.Equal(2_000, session.Frames[PresentMode.ComposedFlip]);
        Assert.Equal(5.0 / 6, session.DirectShare, 4);
        Assert.Equal(PresentMode.HardwareIndependentFlip, session.MainMode);
        Assert.Equal([Route.Direct, Route.Detour, Route.Direct], session.Timeline.Select(segment => segment.Route));
        Assert.Equal(10, session.Timeline[1].Length);
        Assert.Equal(
            [new SessionEvent(30.5, SessionEventKind.Detour, "Discord", Cause: CauseKind.WindowAbove), new SessionEvent(40.5, SessionEventKind.Recovered)],
            session.Events);
        Assert.Equal(10, Assert.Single(session.Overlays).Seconds);
        Assert.Equal("DisplayPort 1", session.Display?.Connection);
        Assert.Equal(1, session.VrrShare);
        Assert.Equal(["chrome-gpu"], session.DriftedSettings);
        Assert.Equal(200, session.Pacing!.OnePercentLow);
        Assert.Equal(new SessionMinute(0, session.Pacing), Assert.Single(session.Minutes));
        Assert.Equal(6, session.Pacing.LatencyMs!.Value, 0.05);
    }

    /// <summary>A minute of loading at 50 FPS, two in another window, and the game at 200 FPS.</summary>
    [Fact]
    public void Every_minute_has_its_own_numbers()
    {
        var recorder = new SessionRecorder("cs2", Start, []);
        var paused = new Verdict(VerdictLevel.Paused, VerdictReason.GameInBackground);
        for (double t = 0.5; t <= 270; t += 0.5)
        {
            recorder.Tick(Start.AddSeconds(t), t switch
            {
                <= 60 => Tick(Clear, PresentMode.HardwareIndependentFlip, frameTime: 20),
                <= 180 => Tick(paused, PresentMode.HardwareIndependentFlip, frameTime: 100),
                _ => Tick(Clear, PresentMode.HardwareIndependentFlip),
            });
        }

        var session = recorder.Finish(Start.AddSeconds(270))!;
        Assert.Equal([(0, 50), (180, 200), (240, 200)], session.Minutes.Select(minute => ((int)minute.At, (int)minute.Pacing.AverageFps)));
        Assert.Equal(150, session.MeasuredSeconds);
        Assert.Equal(50, session.Pacing!.OnePercentLow);
        Assert.Equal(200, session.Minutes[1].Pacing.PointOnePercentLow);
    }

    [Fact]
    public void Minutes_follow_the_clock()
    {
        var start = new DateTimeOffset(2027, 1, 1, 12, 53, 17, 777, TimeSpan.Zero).AddTicks(1234);
        var recorder = new SessionRecorder("cs2", start, []);
        for (double t = 0.5; t <= 120; t += 0.5)
        {
            recorder.Tick(start.AddSeconds(t), Tick(Clear, PresentMode.HardwareIndependentFlip));
        }

        var session = recorder.Finish(start.AddSeconds(120))!;
        Assert.Equal(["12:53", "12:54", "12:55"], session.Minutes.Select(minute => start.AddSeconds(minute.At).ToString("HH:mm", CultureInfo.InvariantCulture)));
        Assert.Equal(0, session.Minutes[0].At);
        Assert.Equal(42.223, session.Minutes[1].At, 1e-9);
    }

    [Fact]
    public void Paused_time_and_sleep_are_gaps_and_do_not_count()
    {
        var recorder = new SessionRecorder("cs2", Start, []);
        Play(recorder, 0, 30, Clear, PresentMode.HardwareIndependentFlip);
        recorder.Tick(Start.AddSeconds(3630), Tick(Clear, PresentMode.HardwareIndependentFlip));
        Play(recorder, 3630, 30, Clear, PresentMode.HardwareIndependentFlip);

        var session = recorder.Finish(Start.AddSeconds(3660));
        Assert.Equal(60, session?.MeasuredSeconds);
        Assert.Equal([Route.Direct, Route.Gap, Route.Direct], session?.Timeline.Select(segment => segment.Route));
    }

    [Fact]
    public void Live_chart_covers_the_last_minute()
    {
        var recorder = new SessionRecorder("cs2", Start, []);
        Play(recorder, 0, 200, Clear, PresentMode.HardwareIndependentFlip);
        Assert.Equal(121, recorder.Pulse.Count);
        Assert.Equal(140, recorder.Pulse.First().At);
        Assert.All(recorder.Pulse, pulse => Assert.InRange(pulse.UsualMs, 4.95, 5.05));
    }

    [Fact]
    public void Program_that_comes_and_goes_is_logged_once()
    {
        var recorder = new SessionRecorder("cs2", Start, []);
        OverlayFinding[] chrome = [Make.Overlay(OverlayKind.DrawsOnGpu, "Chrome")];
        double t = 0;
        for (int i = 0; i < 5; i++)
        {
            t = Play(recorder, t, 5, Clear, PresentMode.HardwareIndependentFlip, chrome);
            t = Play(recorder, t, 5, Clear, PresentMode.HardwareIndependentFlip);
        }

        Assert.Single(recorder.Events);
        t = Play(recorder, t, 60, Clear, PresentMode.HardwareIndependentFlip);
        Play(recorder, t, 5, Clear, PresentMode.HardwareIndependentFlip, chrome);
        Assert.Equal(2, recorder.Events.Count);
    }

    [Fact]
    public void Too_short_sessions_are_dropped()
    {
        var recorder = new SessionRecorder("launcher", Start, []);
        Play(recorder, 0, 10, Clear, PresentMode.HardwareIndependentFlip);
        Assert.Null(recorder.Finish(Start.AddSeconds(10)));
    }
}

public sealed class SessionStoreTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("flipguard-tests").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>The id is the time of the start in UTC, as in the app.</summary>
    private static DateTimeOffset StartOf(string id) =>
        DateTimeOffset.ParseExact(id, "yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);

    private string[] FileNames() => [.. Directory.GetFiles(_folder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    private static string NameAt(string id, string rest) => $"{StartOf(id).ToLocalTime().ToString("yyyy-MM-dd HH-mm", CultureInfo.InvariantCulture)} {rest}";

    internal static SessionRecord Session(string id, ImageRating? rating = null, IReadOnlyList<SessionOverlay>? overlays = null, string port = "DisplayPort 1") => new()
    {
        Id = id,
        Game = "cs2",
        StartedAt = StartOf(id),
        EndedAt = StartOf(id).AddMinutes(10),
        MeasuredSeconds = 600,
        Frames = new Dictionary<PresentMode, long> { [PresentMode.HardwareIndependentFlip] = 100_000 },
        Overlays = overlays ?? [],
        Display = new SessionDisplay("XB273U F5", port, 2560, 1440, 360),
        Rating = rating,
    };

    [Fact]
    public void Round_trips_newest_first_and_keeps_ratings()
    {
        var store = new SessionStore(_folder);
        store.Save(Session("20261230T200000000Z") with { Pacing = new FrameSummary(349.8, 290, 214, 0.21, 1.7, 3, 24.1) });
        store.Save(Session("20261231T200000000Z", overlays: [new SessionOverlay("window:discord", "Żółw", OverlayKind.WindowAbove, 12)]));
        store.Rate(store.Load()[0], ImageRating.Bad);

        Assert.Equal([NameAt("20261230T200000000Z", "cs2.json"), NameAt("20261231T200000000Z", "cs2.json")], FileNames());
        Assert.Contains("Żółw", File.ReadAllText(Path.Combine(_folder, NameAt("20261231T200000000Z", "cs2.json"))), StringComparison.Ordinal);
        var loaded = store.Load();
        Assert.Equal(["20261231T200000000Z", "20261230T200000000Z"], loaded.Select(session => session.Id));
        Assert.Equal(ImageRating.Bad, loaded[0].Rating);
        Assert.Equal("Żółw", loaded[0].Overlays[0].Name);
        Assert.Equal(100_000, loaded[1].TotalFrames);
        Assert.Equal(1, loaded[1].DirectShare);
        Assert.Equal(new FrameSummary(349.8, 290, 214, 0.21, 1.7, 3, 24.1), loaded[1].Pacing);
    }

    [Fact]
    public void Sessions_of_version_1_0_still_load()
    {
        File.WriteAllText(Path.Combine(_folder, "20270101T120000000Z.json"), """
            {
              "id": "20270101T120000000Z",
              "game": "Some Game",
              "startedAt": "2027-01-01T12:00:00.1234567+00:00",
              "endedAt": "2027-01-01T12:10:00.1234567+00:00",
              "measuredSeconds": 545.5,
              "frames": { "HardwareComposedIndependentFlip": 189957, "ComposedFlip": 6 },
              "averageFps": 347.9,
              "inRefreshRangeShare": 1,
              "vrrShare": 1,
              "display": { "name": "XB273U F5", "connection": "DisplayPort 0", "width": 2560, "height": 1440, "refreshHz": 360 },
              "overlays": [{ "key": "module:nvidia-overlay", "name": "NVIDIA Overlay", "kind": "LoadedIntoGame", "seconds": 545.5 }],
              "driftedSettings": ["NVIDIA Overlay"],
              "timeline": [{ "start": 0, "end": 8.5, "route": "Gap" }, { "start": 8.5, "end": 600, "route": "Direct" }],
              "events": [{ "at": 9, "text": "W procesie gry: NVIDIA Overlay." }]
            }
            """);
        var session = Assert.Single(new SessionStore(_folder).Load());
        Assert.Equal(PresentMode.HardwareComposedIndependentFlip, session.MainMode);
        Assert.Null(session.Pacing);
        Assert.Equal(OverlayKind.LoadedIntoGame, Assert.Single(session.Overlays).Kind);
        Assert.Equal(new SessionEvent(9, SessionEventKind.Text, Text: "W procesie gry: NVIDIA Overlay."), Assert.Single(session.Events));
        Assert.Empty(session.Minutes);
    }

    [Fact]
    public void Damaged_file_costs_one_session_only()
    {
        var store = new SessionStore(_folder);
        store.Save(Session("20261230T200000000Z"));
        File.WriteAllText(Path.Combine(_folder, "20261231T000000000Z.json"), "{ nope");
        Assert.Single(store.Load());
    }

    /// <summary>Versions before 1.2 used the id as the name, which says nothing to a person.</summary>
    [Fact]
    public void Files_of_older_versions_get_readable_names()
    {
        string[] ids = ["20270101T130728280Z", "20270101T133222773Z", "20270101T133247278Z"];
        var writer = new SessionStore(_folder);
        foreach (string id in ids)
        {
            writer.Save(Session(id));
            File.Move(Path.Combine(_folder, writer.NameOf(Session(id)) + ".json"), Path.Combine(_folder, id + ".json"));
        }

        var store = new SessionStore(_folder);
        Assert.Equal(ids.Reverse(), store.Load().Select(session => session.Id));
        Assert.Equal([NameAt(ids[0], "cs2.json"), NameAt(ids[1], "cs2 (2).json"), NameAt(ids[1], "cs2.json")], FileNames());

        // The later of the two games within a minute has the number, and a rating goes to the same file.
        Assert.Equal(NameAt(ids[2], "cs2 (2)"), store.NameOf(Session(ids[2])));
        store.Rate(store.Load()[0], ImageRating.Sharp);
        Assert.Equal(3, FileNames().Length);
        Assert.Equal([ImageRating.Sharp, null, null], new SessionStore(_folder).Load().Select(session => session.Rating));
    }

    [Fact]
    public void Copy_of_a_file_is_not_another_game()
    {
        var store = new SessionStore(_folder);
        store.Save(Session("20270101T130728280Z"));
        string path = Assert.Single(Directory.GetFiles(_folder));
        File.Copy(path, path.Replace(".json", " - Copy.json", StringComparison.Ordinal));
        Assert.Single(store.Load());
    }

    [Fact]
    public void Newest_sessions_are_found_by_name_alone()
    {
        var store = new SessionStore(_folder);
        for (int day = 1; day <= 9; day++)
        {
            store.Save(Session($"2027010{day}T120000000Z"));
        }

        Assert.Equal(["20270109T120000000Z", "20270108T120000000Z"], new SessionStore(_folder).Load(2).Select(session => session.Id));
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData(@"C:\evil")]
    [InlineData("")]
    public void Name_of_a_game_cannot_leave_the_folder(string game)
    {
        new SessionStore(_folder).Save(Session("20270101T130728280Z") with { Game = game });
        Assert.EndsWith(".json", Assert.Single(Directory.GetFiles(_folder)), StringComparison.Ordinal);
    }
}

public sealed class SessionComparerTests
{
    private static readonly SessionOverlay Nvidia = new("window:nvidia-overlay", "NVIDIA Overlay", OverlayKind.WindowAbove, 600);

    private static SessionRecord Rated(int day, ImageRating? rating, bool overlay, string port = "DisplayPort 1") =>
        SessionStoreTests.Session($"2026120{day}T200000000Z", rating, overlay ? [Nvidia] : [], port);

    [Fact]
    public void Finds_what_only_bad_sessions_share()
    {
        var factors = SessionComparer.Compare(
        [
            Rated(1, ImageRating.Bad, overlay: true), Rated(2, ImageRating.Bad, overlay: true, "DisplayPort 2"),
            Rated(3, ImageRating.Sharp, overlay: false), Rated(4, ImageRating.Sharp, overlay: false), Rated(5, null, overlay: true),
        ]);

        Assert.Equal(new SessionFactor(new SessionTrait(TraitKind.WindowAbove, "NVIDIA Overlay"), 2, 2, 0, 2), factors[0]);
        Assert.DoesNotContain(factors, factor => factor.Trait.Kind == TraitKind.PresentMode);
    }

    [Fact]
    public void Needs_both_kinds_of_sessions() =>
        Assert.Empty(SessionComparer.Compare([Rated(1, ImageRating.Bad, overlay: true), Rated(2, null, overlay: false)]));
}

public sealed class OverlayContrastTests
{
    private static SessionRecord Played(int hour, double fps, double seconds, bool overlay, double? jitter = 0.2, string game = "cs2", int width = 2560) =>
        SessionStoreTests.Session($"20261201T{hour:00}0000000Z") with
        {
            Game = game,
            MeasuredSeconds = seconds,
            AverageFps = fps,
            Pacing = jitter is { } value ? new FrameSummary(fps, fps * 0.8, fps * 0.5, value, 4, 6, 20) : null,
            Overlays = overlay ? [new SessionOverlay("module:nvidia-overlay", "NVIDIA Overlay", OverlayKind.LoadedIntoGame, seconds)] : [],
            Display = new SessionDisplay("Demo", "DisplayPort 1", width, 1440, 360),
        };

    [Fact]
    public void Puts_sessions_with_and_without_side_by_side_weighted_by_time()
    {
        var contrast = Assert.Single(OverlayContrast.Find(
        [
            Played(1, fps: 300, seconds: 600, overlay: true, jitter: 0.5),
            Played(2, fps: 350, seconds: 900, overlay: false),
            Played(3, fps: 340, seconds: 300, overlay: false, jitter: 0.4),
        ]));

        Assert.Equal(("cs2", "NVIDIA Overlay"), (contrast.Game, contrast.Overlay));
        Assert.Equal((1, 600.0, 300.0), (contrast.With.Sessions, contrast.With.Seconds, contrast.With.Fps));
        Assert.Equal((2, 1200.0, 347.5), (contrast.Without.Sessions, contrast.Without.Seconds, contrast.Without.Fps));
        Assert.Equal(0.25, contrast.Without.JitterMs!.Value, 3);
        Assert.Equal(36, contrast.With.HitchesPerHour);
    }

    [Fact]
    public void Old_sessions_count_for_what_they_know()
    {
        var contrast = Assert.Single(OverlayContrast.Find(
            [Played(1, 300, 600, overlay: true, jitter: null), Played(2, 350, 900, overlay: false)]));
        Assert.Equal(300, contrast.With.Fps);
        Assert.Null(contrast.With.JitterMs);
        Assert.NotNull(contrast.Without.JitterMs);
    }

    [Fact]
    public void Never_mixes_games_resolutions_or_a_few_seconds_of_play()
    {
        Assert.Empty(OverlayContrast.Find([Played(1, 300, 600, overlay: true), Played(2, 350, 600, overlay: false, game: "acs")]));
        Assert.Empty(OverlayContrast.Find([Played(1, 300, 600, overlay: true), Played(2, 350, 600, overlay: false, width: 1280)]));
        Assert.Empty(OverlayContrast.Find([Played(1, 300, 100, overlay: true), Played(2, 350, 600, overlay: false)]));
        Assert.Empty(OverlayContrast.Find([Played(1, 300, 600, overlay: false), Played(2, 350, 600, overlay: false)]));
    }

    [Fact]
    public void Overlay_that_was_there_for_a_part_of_the_session_belongs_to_neither_side()
    {
        var mixed = Played(3, 320, 600, overlay: true) with
        {
            Overlays = [new SessionOverlay("module:nvidia-overlay", "NVIDIA Overlay", OverlayKind.LoadedIntoGame, 200)],
        };
        var contrast = Assert.Single(OverlayContrast.Find([Played(1, 300, 600, overlay: true), Played(2, 350, 600, overlay: false), mixed]));
        Assert.Equal((1, 1), (contrast.With.Sessions, contrast.Without.Sessions));
    }
}
