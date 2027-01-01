using FlipGuard.Core.Desktop;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;

namespace FlipGuard.Tests;

public sealed class GameDetectorTests
{
    private static readonly HashSet<string> None = [];
    private static readonly HashSet<string> Known = ProcessNames.ToSet(["cs2"]);

    private readonly ManualTime _time = new();
    private readonly GameDetector _detector;

    public GameDetectorTests() => _detector = new GameDetector(_time);

    [Fact]
    public void Fullscreen_window_becomes_a_game_only_with_frames()
    {
        var desktop = Make.Desktop([Make.GameWindow(name: "NewGame.exe")]);

        var before = _detector.Update(desktop, None, None, _ => false);
        Assert.Null(before.Game);
        Assert.Equal(Make.GameId, before.Candidate?.ProcessId);

        var after = _detector.Update(desktop, None, None, _ => true);
        Assert.Equal(Make.GameId, after.Game?.ProcessId);
        Assert.Equal(1, after.Game?.FilledMonitors);
        Assert.Equal("XB273U F5", after.Game?.Monitor?.Name);
        Assert.Null(after.Candidate);
    }

    [Theory]
    [InlineData("chrome.exe")]
    [InlineData("Spotify.exe")]
    [InlineData("explorer.exe")]
    public void Fullscreen_browser_or_player_is_not_a_game(string process)
    {
        var detection = _detector.Update(Make.Desktop([Make.GameWindow(name: process)]), None, None, _ => true);
        Assert.Null(detection.Game);
        Assert.Null(detection.Candidate);
    }

    /// <summary>A game in a window looks like any other program, so the user picks it from this list.</summary>
    [Fact]
    public void Lists_programs_that_could_be_a_game_in_a_window()
    {
        var window = new ScreenRect(100, 100, 1380, 820);
        var desktop = Make.Desktop(
        [
            Make.Window(1, "Moonpatch.exe", window, title: "Moonpatch"),
            Make.Window(1, "Moonpatch.exe", new ScreenRect(0, 0, 800, 600), handle: 11, title: "Inventory"),
            Make.Window(2, "Atlas.exe", window),
            Make.Window(3, "chrome.exe", window),
            Make.Window(8, "LeagueClientUx.exe", window, title: "League of Legends"),
            Make.Window(4, "tooltip.exe", new ScreenRect(0, 0, 200, 40)),
            Make.Window(7, "crosshair.exe") with { IsClickThrough = true },
            Make.Window(5, "cs2.exe", window),
            Make.Window(6, "explorer.exe"),
        ]);
        Assert.Equal([new OpenProgram("Atlas", ""), new OpenProgram("Moonpatch", "Moonpatch")], GameDetector.ListPrograms(desktop, Known));
    }

    [Fact]
    public void Maximized_editor_is_not_a_game_even_if_it_animates()
    {
        var editor = Make.GameWindow(name: "SomeEditor.exe") with { IsBorderless = false };
        var detection = _detector.Update(Make.Desktop([editor]), None, None, _ => true);
        Assert.Null(detection.Game);
        Assert.Null(detection.Candidate);
    }

    [Fact]
    public void Excluded_program_is_dropped_at_once_and_stays_out()
    {
        var desktop = Make.Desktop([Make.GameWindow(name: "MoviePlayer.exe")]);
        Assert.NotNull(_detector.Update(desktop, None, None, _ => true).Game);

        var never = ProcessNames.ToSet(["movieplayer"]);
        Assert.Null(_detector.Update(desktop, None, never, _ => true).Game);
        Assert.Null(_detector.Update(desktop, None, never, _ => true).Candidate);
    }

    [Fact]
    public void Listed_game_counts_in_a_window_and_without_frames()
    {
        var window = Make.GameWindow(new ScreenRect(100, 100, 1380, 1060));
        var game = _detector.Update(Make.Desktop([window]), Known, None, _ => false).Game;
        Assert.NotNull(game);
        Assert.Equal(0, game.FilledMonitors);
        Assert.True(game.IsFocused);
    }

    [Fact]
    public void Alt_tab_keeps_the_game_but_not_the_focus()
    {
        var gameWindow = Make.GameWindow();
        _detector.Update(Make.Desktop([gameWindow]), Known, None, _ => true);

        var browser = Make.Window(5, "chrome.exe", Make.Second);
        var game = _detector.Update(Make.Desktop([browser, gameWindow], foreground: browser), Known, None, _ => true).Game;
        Assert.NotNull(game);
        Assert.False(game.IsFocused);
        Assert.Equal(Make.GameId, game.ProcessId);
    }

    [Fact]
    public void Game_ends_a_few_seconds_after_its_windows_are_gone()
    {
        _detector.Update(Make.Desktop([Make.GameWindow()]), Known, None, _ => true);
        var empty = Make.Desktop([Make.Window(5, "explorer.exe")]);

        _time.Advance(2);
        Assert.NotNull(_detector.Update(empty, Known, None, _ => false).Game);
        _time.Advance(4);
        Assert.Null(_detector.Update(empty, Known, None, _ => false).Game);
    }

    [Fact]
    public void Window_across_two_monitors_is_recognised()
    {
        var spanning = Make.GameWindow(new ScreenRect(0, 0, 5120, 1440));
        Assert.Equal(2, _detector.Update(Make.Desktop([spanning]), Known, None, _ => true).Game?.FilledMonitors);
    }
}

public sealed class OverlayScannerTests
{
    private static IReadOnlyList<OverlayFinding> Above(params WindowInfo[] windows) =>
        OverlayScanner.FindWindowsAbove(Make.Game(), Make.Desktop([.. windows, Make.GameWindow()]), Make.OwnId);

    [Fact]
    public void Recognises_the_NVIDIA_overlay_by_window_class()
    {
        var finding = Assert.Single(Above(Make.Window(10, "NVIDIA Overlay.exe", title: "NVIDIA GeForce Overlay", className: "CEF-OSC-WIDGET")));
        Assert.Equal("NVIDIA Overlay", finding.Name);
        Assert.Equal("window:nvidia-overlay", finding.Key);
        Assert.True(finding.RaisesCaution);
        Assert.True(Assert.IsType<WindowEvidence>(finding.Evidence).CoversGame);
    }

    [Fact]
    public void Reports_an_unknown_program_by_its_process_name()
    {
        var finding = Assert.Single(Above(Make.Window(10, "WeirdTool.exe", new ScreenRect(10, 10, 210, 110))));
        Assert.Equal("WeirdTool", finding.Name);
        Assert.Null(finding.ProductId);
        var window = Assert.IsType<WindowEvidence>(finding.Evidence);
        Assert.Equal((200, 100, false), (window.Width, window.Height, window.CoversGame));
    }

    [Fact]
    public void Ignores_windows_that_cannot_disturb_the_game() => Assert.Empty(Above(
        Make.Window(10, "OnOtherMonitor.exe", Make.Second),
        Make.Window(11, "OnePixel.exe", new ScreenRect(0, 0, 1, 1)),
        Make.Window(12, "FullyTransparent.exe", opacity: 0),
        Make.Window(Make.OwnId, "FlipGuard.exe"),
        Make.Window(Make.GameId, "cs2.exe", handle: 999)));

    [Fact]
    public void Windows_below_the_game_do_not_count()
    {
        var game = Make.GameWindow();
        var desktop = Make.Desktop([game, Make.Window(10, "Discord.exe")], foreground: game);
        Assert.Empty(OverlayScanner.FindWindowsAbove(Make.Game(), desktop, Make.OwnId));
    }

    [Fact]
    public void Missing_game_window_never_turns_everything_into_an_overlay()
    {
        var desktop = Make.Desktop([Make.Window(10, "Discord.exe"), Make.Window(11, "explorer.exe")]);
        Assert.Empty(OverlayScanner.FindWindowsAbove(Make.Game(), desktop, Make.OwnId));
    }

    [Fact]
    public void Shell_windows_are_minor() =>
        Assert.True(Assert.Single(Above(Make.Window(10, "ShellExperienceHost.exe", new ScreenRect(2000, 1000, 2500, 1300)))).IsMinor);

    [Fact]
    public void One_program_is_listed_once_with_its_largest_window()
    {
        var finding = Assert.Single(Above(
            Make.Window(10, "Discord.exe", new ScreenRect(0, 0, 50, 50), handle: 1),
            Make.Window(10, "Discord.exe", new ScreenRect(0, 0, 300, 200), handle: 2)));
        Assert.Equal(300, Assert.IsType<WindowEvidence>(finding.Evidence).Width);
    }

    [Fact]
    public void Parallel_GPU_presenters_are_summed_per_program()
    {
        SwapChainView Chain(string process, int id, double fps) =>
            new(process, id, 1, PresentRuntime.Dxgi, fps, 100, PresentMode.ComposedFlip, 0, 1, false, null);

        var findings = OverlayScanner.FindGpuPresenters(
            Make.Game(),
            [
                Chain("cs2.exe", Make.GameId, 400), Chain("dwm.exe", 1, 60), Chain("FlipGuard.exe", Make.OwnId, 5),
                Chain("chrome.exe", 20, 40), Chain("chrome.exe", 21, 20), Chain("explorer.exe", 22, 1), Chain("Idle.exe", 23, 0.2),
            ],
            Make.OwnId);

        Assert.Collection(
            findings,
            chrome =>
            {
                Assert.Equal("gpu:chrome", chrome.Key);
                Assert.Equal(new PresenterEvidence(60), chrome.Evidence);
                Assert.True(chrome.RaisesCaution);
            },
            explorer => Assert.True(explorer.IsMinor));
    }
}

public sealed class ModuleTrackerTests
{
    private readonly ModuleTracker _tracker = new();

    [Theory]
    [InlineData(@"C:\Program Files (x86)\Steam\GameOverlayRenderer64.dll", "module:steam")]
    [InlineData(@"\Device\HarddiskVolume3\Users\r\AppData\Local\Discord\DiscordHook64.dll", "module:discord")]
    [InlineData(@"C:\Program Files (x86)\RivaTuner Statistics Server\RTSSHooks64.dll", "module:rtss")]
    [InlineData(@"C:\Program Files\Ubisoft\Ubisoft Game Launcher\overlay64.dll", "module:ubisoft")]
    [InlineData(@"D:\Games\Foo\dxgi.dll", "module:proxy-dxgi.dll")]
    [InlineData(@"D:\Steam\steamapps\common\assettocorsa\dwrite.dll", "module:csp")]
    [InlineData(@"\Device\HarddiskVolume3\Windows\System32\amdihk64.dll", "module:amd-software")]
    public void Recognises_hooks(string path, string key)
    {
        _tracker.OnImageLoaded(1, path);
        Assert.Equal(key, Assert.Single(_tracker.FindingsOf(1)).Key);
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\dxgi.dll")]
    [InlineData(@"\Device\HarddiskVolume3\Windows\System32\d3d11.dll")]
    [InlineData(@"C:\Windows\System32\dwrite.dll")]
    [InlineData(@"D:\Games\Foo\overlay64.dll")]
    [InlineData(@"D:\Games\Foo\D3D12Core.dll")]
    public void Leaves_system_and_unrelated_libraries_alone(string path)
    {
        _tracker.OnImageLoaded(1, path);
        Assert.Empty(_tracker.FindingsOf(1));
    }

    [Fact]
    public void AMD_hook_is_only_listed_because_it_loads_with_the_overlay_off_too()
    {
        _tracker.OnImageLoaded(1, @"C:\Windows\System32\amdihk64.dll");
        Assert.False(Assert.Single(_tracker.FindingsOf(1)).RaisesCaution);
    }

    [Fact]
    public void Coverage_tells_whether_the_process_was_seen_from_the_start()
    {
        Assert.Equal(ModuleCoverage.None, _tracker.CoverageOf(1));
        _tracker.OnImageLoaded(1, @"C:\late.dll");
        Assert.Equal(ModuleCoverage.Partial, _tracker.CoverageOf(1));

        _tracker.OnProcessStarted(2);
        _tracker.OnImageLoaded(2, @"C:\Games\cs2.exe");
        Assert.Equal(ModuleCoverage.Full, _tracker.CoverageOf(2));
    }

    [Fact]
    public void Reused_process_id_starts_clean()
    {
        _tracker.OnImageLoaded(1, @"C:\Steam\GameOverlayRenderer64.dll");
        _tracker.OnProcessStarted(1);
        Assert.Empty(_tracker.FindingsOf(1));
        _tracker.OnProcessExited(1);
        Assert.Equal(ModuleCoverage.None, _tracker.CoverageOf(1));
    }
}
