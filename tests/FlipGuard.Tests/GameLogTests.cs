using System.Globalization;
using FlipGuard.App.Localization;
using FlipGuard.App.Logs;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

namespace FlipGuard.Tests;

public sealed class GameLogTests : IDisposable
{
    private static readonly CultureInfo PolishWindows = CultureInfo.GetCultureInfo("pl-PL");
    private static readonly CultureInfo AmericanWindows = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Noon where the test runs, so that the expected text does not depend on the time zone.</summary>
    private static readonly DateTimeOffset Noon = new(new DateTime(2027, 1, 1, 12, 53, 17, DateTimeKind.Local));

    private readonly string _folder = Directory.CreateTempSubdirectory("flipguard-log").FullName;
    private readonly SessionStore _sessions;
    private readonly GameLog _log;

    public GameLogTests()
    {
        _sessions = new SessionStore(Path.Combine(_folder, "sessions"));
        _log = new GameLog(_sessions, Path.Combine(_folder, "games"));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static SessionRecord Session(string id = "20270101T115317777Z", DateTimeOffset? start = null, string game = "Nightlap") => new()
    {
        Id = id,
        Game = game,
        StartedAt = start ?? Noon,
        EndedAt = (start ?? Noon).AddMinutes(18),
        MeasuredSeconds = 986,
        AverageFps = 349.8,
        Pacing = new FrameSummary(349.8, 291.4, 214.2, 0.214, 1.68, 3, 24.1),
        Frames = new Dictionary<PresentMode, long> { [PresentMode.HardwareComposedIndependentFlip] = 345_810, [PresentMode.ComposedFlip] = 6 },
        VrrShare = 1,
        InRefreshRangeShare = 0.998,
        Display = new SessionDisplay("Demo 27Q", "DisplayPort 1", 2560, 1440, 360),
        Overlays = [new SessionOverlay("module:example", "ExampleOverlay", OverlayKind.LoadedIntoGame, 986)],
        Events =
        [
            new SessionEvent(9, SessionEventKind.Overlay, "ExampleOverlay", OverlayKind.LoadedIntoGame),
            new SessionEvent(138.5, SessionEventKind.FocusLost, "chrome.exe"),
            new SessionEvent(600, SessionEventKind.Detour, "Discord", Cause: CauseKind.WindowAbove),
        ],
        Minutes =
        [
            new SessionMinute(0, new FrameSummary(121.4, 38.2, 12.5, 0.9, 4, 21, 212.7)),
            new SessionMinute(60, new FrameSummary(349.9, 318.1, 287, 0.19, 1.7, 0, 5.2)),
            new SessionMinute(960, new FrameSummary(350, 320.5, null, 0.18, 1.7, 1, 24.1)),
        ],
        Rating = ImageRating.Sharp,
    };

    [Fact]
    public void Report_starts_with_the_frame_rates_and_lines_everything_up() => Assert.Equal(
        """
        Nightlap
        1 January 2027, 12:53 to 13:11, 16 min measured

        FPS
          Average                        349.8
          1% low                         291.4     average of the slowest 1% of frames
          0.1% low                       214.2     average of the slowest 0.1% of frames

        Frames
          Longest frame                  24.1 ms
          Hitches                        3         frames over 2.5 times longer than usual
          Jitter                         0.21 ms   average change from one frame to the next
          Latency                        1.7 ms    from the start of a frame to the screen

        Way to the screen
          Mode                           Independent Flip via MPO
          Straight to the screen         99.9%
          G-SYNC on                      100% of the time
          FPS within the refresh range   99.8% of the time
          Monitor                        Demo 27Q, 2560 × 1440, 360 Hz, DisplayPort 1
          Picture                        Sharp

        Next to the game
          ExampleOverlay: inside the game process, 100% of the time

        What happened
          12:53:26  ExampleOverlay is inside the game process
          12:55:35  Focus went to chrome.exe
          13:03:17  Frames go through DWM. Discord lies above the game.

        Minute by minute
            Time  Average  1% low  0.1% low  Longest frame  Hitches
           12:53    121.4    38.2      12.5       212.7 ms       21
           12:54    349.9   318.1     287.0         5.2 ms        0
           13:09    350.0   320.5                  24.1 ms        1

        """.ReplaceLineEndings(),
        GameReport.Build(Session(), Texts.English));

    [Fact]
    public void Session_of_version_1_0_gets_a_log_that_says_what_is_missing()
    {
        Directory.CreateDirectory(_sessions.Folder);
        File.WriteAllText(Path.Combine(_sessions.Folder, "20270101T120000000Z.json"), $$"""
            {
              "id": "20270101T120000000Z",
              "game": "Nightlap",
              "startedAt": "{{Noon:O}}",
              "endedAt": "{{Noon.AddMinutes(10):O}}",
              "measuredSeconds": 545.5,
              "frames": { "HardwareComposedIndependentFlip": 189957 },
              "averageFps": 347.9,
              "timeline": [{ "start": 0, "end": 8.5, "route": "Gap" }, { "start": 8.5, "end": 600, "route": "Direct" }],
              "events": [{ "at": 9, "text": "W procesie gry: NVIDIA Overlay." }]
            }
            """);
        _log.Update(Texts.Polish, PolishWindows);

        string report = File.ReadAllText(_log.PathOf(Assert.Single(_sessions.Load())));
        Assert.Matches(@"Średnio\s+347,9", report);
        Assert.Contains("FlipGuard 1.0 nie zapisywał 1% low", report, StringComparison.Ordinal);
        Assert.Contains("bez nakładek", report, StringComparison.Ordinal);
        Assert.Contains("12:53:26  W procesie gry: NVIDIA Overlay.", report, StringComparison.Ordinal);
        Assert.Contains(";347,9;;;;;;;", File.ReadAllText(Path.Combine(_log.Folder, GameLog.TableName)), StringComparison.Ordinal);
    }

    [Fact]
    public void Table_opens_in_columns_with_the_regional_settings_of_the_PC()
    {
        string[] american = GameTable.Build([Session()], Texts.English, AmericanWindows).Split(Environment.NewLine);
        Assert.StartsWith("Date,Time,Game,Minutes,FPS average,1% low,0.1% low,", american[0], StringComparison.Ordinal);
        Assert.StartsWith("2027-01-01,12:53,Nightlap,16.4,349.8,291.4,214.2,24.1,0.21,1.7,3,", american[1], StringComparison.Ordinal);

        string[] polish = GameTable.Build([Session()], Texts.Polish, PolishWindows).Split(Environment.NewLine);
        Assert.StartsWith("Data;Godzina;Gra;Minuty;FPS średnio;1% low;0.1% low;", polish[0], StringComparison.Ordinal);
        Assert.StartsWith("2027-01-01;12:53;Nightlap;16,4;349,8;291,4;214,2;24,1;0,21;1,7;3;", polish[1], StringComparison.Ordinal);
        Assert.All(polish[..2], line => Assert.Equal(Texts.Polish.TableColumns.Count, line.Split(';').Length));
        Assert.Equal(Texts.English.TableColumns.Count, Texts.Polish.TableColumns.Count);
    }

    [Fact]
    public void Table_survives_awkward_program_names()
    {
        string table = GameTable.Build([Session(game: "=cmd|' /C calc'!A0"), Session(game: "Run, \"Fast\"")], Texts.English, AmericanWindows);
        Assert.Contains(",'=cmd|' /C calc'!A0,", table, StringComparison.Ordinal);
        Assert.Contains(",\"Run, \"\"Fast\"\"\",", table, StringComparison.Ordinal);
    }

    [Fact]
    public void Writes_a_file_per_game_and_one_table_newest_first()
    {
        var first = Session("20270101T115317777Z");
        var second = Session("20270101T115345000Z", Noon.AddSeconds(28));
        var evening = Session("20270101T180000000Z", Noon.AddHours(6), game: "Other: Game");
        _sessions.Save(first);
        _sessions.Save(second);
        _sessions.Save(evening);
        _log.Update(Texts.English, AmericanWindows);

        Assert.Equal(
            ["2027-01-01 12-53 Nightlap (2).txt", "2027-01-01 12-53 Nightlap.txt", "2027-01-01 18-53 Other_ Game.txt", "All games.csv"],
            Directory.GetFiles(_log.Folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        string[] table = File.ReadAllLines(Path.Combine(_log.Folder, GameLog.TableName));
        Assert.Equal(4, table.Length);
        Assert.Contains("Other: Game", table[1], StringComparison.Ordinal);

        Assert.EndsWith("Other_ Game.txt", _log.PathOf(evening), StringComparison.Ordinal);
        Assert.EndsWith("Nightlap (2).txt", _log.PathOf(second), StringComparison.Ordinal);
        Assert.Equal(_log.Folder, _log.PathOf(Session("unknown", Noon.AddDays(1))));
        Assert.Equal(_log.Folder, _log.PathOf(null));

        // Excel needs the mark to read letters such as ś.
        Assert.Equal([0xEF, 0xBB, 0xBF], File.ReadAllBytes(Path.Combine(_log.Folder, GameLog.TableName))[..3]);
    }

    [Fact]
    public void Rating_and_language_reach_the_files_and_the_rest_is_left_alone()
    {
        _sessions.Save(Session() with { Rating = null });
        _log.Update(Texts.English, AmericanWindows);
        string file = Path.Combine(_log.Folder, "2027-01-01 12-53 Nightlap.txt");
        Assert.DoesNotContain("Picture", File.ReadAllText(file), StringComparison.Ordinal);

        var written = new DateTime(2027, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(file, written);
        _log.Update(Texts.English, AmericanWindows);
        Assert.Equal(written, File.GetLastWriteTimeUtc(file));

        _sessions.Rate(_sessions.Load()[0], ImageRating.Bad);
        _log.Update(Texts.Polish, PolishWindows);
        Assert.Contains("Obraz", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Contains("Zły", File.ReadAllText(file), StringComparison.Ordinal);
    }

    [Fact]
    public void Table_open_in_Excel_does_not_stop_the_other_files()
    {
        _sessions.Save(Session());
        _log.Update(Texts.English, AmericanWindows);
        string table = Path.Combine(_log.Folder, GameLog.TableName);
        _sessions.Save(Session("20270101T180000000Z", Noon.AddHours(6)));

        using (new FileStream(table, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.ThrowsAny<IOException>(() => _log.Update(Texts.English, AmericanWindows));
        }

        Assert.True(File.Exists(Path.Combine(_log.Folder, "2027-01-01 18-53 Nightlap.txt")));
        Assert.Equal(2, File.ReadAllLines(table).Length);
        _log.Update(Texts.English, AmericanWindows);
        Assert.Equal(3, File.ReadAllLines(table).Length);
    }
}
