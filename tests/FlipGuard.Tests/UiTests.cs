using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using FlipGuard.App.Demo;
using FlipGuard.App.Localization;
using FlipGuard.App.Logs;
using FlipGuard.App.ViewModels;
using FlipGuard.App.Views;
using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

[assembly: AvaloniaTestApplication(typeof(FlipGuard.Tests.HeadlessApp))]

namespace FlipGuard.Tests;

public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App.App>()
        .UseSkia()
        .UseHarfBuzz()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>
/// Shows the real window on the demo sensors. Set FLIPGUARD_SCREENS to a folder to keep the pictures; the README shows
/// some of them.
/// </summary>
public sealed class UiTests : IDisposable
{
    private readonly ManualTime _time = new();
    private readonly DemoServices _services;

    public UiTests()
    {
        _services = new DemoServices(_time, sounds: null);
        _services.Settings.Update(settings => settings with { Language = UiLanguage.English });
    }

    public void Dispose() => _services.Dispose();

    private (MainWindow Window, MainViewModel Model) Open()
    {
        var model = new MainViewModel(_services, action => action());
        var window = new MainWindow { DataContext = model };
        window.Show();
        return (window, model);
    }

    private EngineSnapshot Play(DemoScene scene, double seconds)
    {
        _services.Scene = scene;
        EngineSnapshot last = null!;
        for (double t = 0; t < seconds; t += 0.5)
        {
            _time.Advance(0.5);
            last = _services.Step();
        }

        return last;
    }

    private static void Capture(Window window, string name, double height = 800)
    {
        window.Height = height;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("FLIPGUARD_SCREENS") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            frame.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
        }
    }

    private static List<string> VisibleTexts(Window window)
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        return [.. window.GetVisualDescendants().OfType<TextBlock>().Where(text => text.IsEffectivelyVisible).Select(text => text.Text ?? "")];
    }

    private static void SelectTab(Window window, int index)
    {
        window.GetVisualDescendants().OfType<TabControl>().First().SelectedIndex = index;
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Walks_through_every_state()
    {
        var (window, model) = Open();

        Play(DemoScene.Waiting, 2);
        Assert.Equal(VerdictLevel.Idle, model.Level);
        Assert.Contains("Waiting for a game", VisibleTexts(window));
        Assert.Contains("Before you play", VisibleTexts(window));
        Capture(window, "waiting");

        Play(DemoScene.Clear, 70);
        Assert.Equal(VerdictLevel.Clear, model.Level);
        Assert.Contains("Independent Flip", VisibleTexts(window));
        Assert.InRange(int.Parse(model.FpsText, CultureInfo.InvariantCulture), 315, 322);
        Assert.Contains("0.1% low", VisibleTexts(window));
        Assert.NotEqual("–", model.LowestFpsText);
        Capture(window, "straight", height: 1120);

        Play(DemoScene.Caution, 10);
        Assert.Equal(VerdictLevel.Caution, model.Level);
        Assert.Equal(["Chrome"], model.Obstacles);
        Capture(window, "overlay");

        Play(DemoScene.Detour, 10);
        Assert.Equal(VerdictLevel.Detour, model.Level);
        Assert.Contains("What causes it", VisibleTexts(window));
        Assert.Contains("StatsWidget lies above the game", VisibleTexts(window));
        Capture(window, "detour", height: 700);
    }

    [AvaloniaFact]
    public void Accepting_an_overlay_clears_the_caution()
    {
        var (window, model) = Open();
        Play(DemoScene.Caution, 10);
        Assert.Equal(VerdictLevel.Caution, model.Level);

        Assert.Contains("draws through the GPU, 60 frames/s", VisibleTexts(window));
        var button = window.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && Equals(b.Content, "Accept"));
        button.Command!.Execute(button.CommandParameter);
        Play(DemoScene.Caution, 4);
        Assert.Equal(VerdictLevel.Clear, model.Level);
        Assert.Contains("gpu:chrome", _services.Settings.Current.AcceptedOverlays);
    }

    [AvaloniaFact]
    public void Excluded_program_goes_away_and_the_games_list_brings_it_back()
    {
        var (_, model) = Open();
        Play(DemoScene.Clear, 8);
        Assert.Equal("Nightlap is not a game", model.ExcludeText);
        model.ExcludeGameCommand.Execute(null);
        Play(DemoScene.Clear, 1);
        Assert.False(model.HasGame);

        model.GamesText += ", nightlap";
        model.SaveGamesCommand.Execute(null);
        Play(DemoScene.Clear, 8);
        Assert.Equal(VerdictLevel.Clear, model.Level);
    }

    [AvaloniaFact]
    public void Game_in_a_window_is_picked_from_a_list()
    {
        var (window, model) = Open();
        var snapshot = Play(DemoScene.Waiting, 1);
        Assert.Contains("Is your game in a window?", VisibleTexts(window));
        Assert.Equal("Moonpatch: a quiet farm (Moonpatch)", Assert.Single(model.OpenPrograms).Name);
        Assert.False(model.AddGameCommand.CanExecute(null));

        // Titles change while somebody is choosing, and other programs come and go.
        model.SelectedProgram = model.OpenPrograms[0];
        model.Receive(snapshot with { OpenPrograms = [new OpenProgram("Moonpatch", "Moonpatch: day 2")] });
        model.Receive(snapshot with { OpenPrograms = [new OpenProgram("Atlas", ""), new OpenProgram("Moonpatch", "Moonpatch: day 2")] });
        Assert.Equal("Moonpatch", model.SelectedProgram?.Process);

        model.AddGameCommand.Execute(null);
        Assert.Equal(["Moonpatch"], _services.Settings.Current.Games);
        Assert.Equal("Moonpatch", model.GamesText);
        Assert.Empty(Play(DemoScene.Waiting, 1).OpenPrograms);

        // The answer stays until the game is found.
        Assert.Contains("Saved. Go back to Moonpatch and measuring begins.", VisibleTexts(window));
        Play(DemoScene.Clear, 3);
        Assert.DoesNotContain("Is your game in a window?", VisibleTexts(window));
        Assert.Equal("", model.AddedGameText);
    }

    [AvaloniaFact]
    public void Lists_watched_settings_and_toggles_them()
    {
        var (window, model) = Open();
        Play(DemoScene.Waiting, 1);
        SelectTab(window, 1);
        Assert.Contains("Discord hardware acceleration", window.GetVisualDescendants().OfType<CheckBox>().Select(box => box.Content));
        Capture(window, "settings");

        model.ToggleWatchedCommand.Execute("discord-gpu");
        Play(DemoScene.Waiting, 1);
        Assert.Equal(VerdictLevel.Drifted, model.Level);
        Assert.Contains("Discord", model.Detail, StringComparison.Ordinal);
        SelectTab(window, 0);
        Capture(window, "settings-warning");
    }

    /// <summary>Made-up evenings: an overlay inside the game costs frames and evenness, and a cable changes nothing.</summary>
    private void SaveEvenings()
    {
        void Save(int day, ImageRating? rating, bool isBad, string port) => _services.Sessions.Save(new SessionRecord
        {
            Id = $"202612{day:00}T200000000Z",
            Game = DemoServices.Game,
            StartedAt = new DateTimeOffset(2026, 12, day, 12, 4, 0, TimeSpan.Zero),
            EndedAt = new DateTimeOffset(2026, 12, day, 13, 0, 0, TimeSpan.Zero),
            MeasuredSeconds = 3300 + (day * 9),
            Frames = isBad
                ? new Dictionary<PresentMode, long> { [PresentMode.HardwareIndependentFlip] = 900_000, [PresentMode.ComposedFlip] = 41_000 }
                : new Dictionary<PresentMode, long> { [PresentMode.HardwareIndependentFlip] = 999_700, [PresentMode.ComposedFlip] = 300 },
            AverageFps = isBad ? 301 + (day % 4) : 318 + (day % 4),
            Pacing = isBad
                ? new FrameSummary(301 + (day % 4), 188, 97, 0.46, 3.9, 61, 48)
                : new FrameSummary(318 + (day % 4), 262, 171, 0.19, 2.4, 9, 21),
            VrrShare = isBad ? 0.95 : 1,
            Overlays = isBad ? [new SessionOverlay("module:example", "ExampleOverlay", OverlayKind.LoadedIntoGame, 3300 + (day * 9))] : [],
            Display = new SessionDisplay("Demo 27Q", port, 2560, 1440, 360),
            Timeline = isBad
                ? [new(0, 900, Route.Direct), new(900, 1060, Route.Detour), new(1060, 2600, Route.Direct), new(2600, 3000, Route.Gap), new(3000, 3400, Route.Direct)]
                : [new(0, 2000, Route.Direct), new(2000, 2001, Route.Detour), new(2001, 3400, Route.Direct)],
            Rating = rating,
        });
        Save(20, ImageRating.Bad, true, "DisplayPort 2");
        Save(22, ImageRating.Bad, true, "DisplayPort 1");
        Save(25, ImageRating.Sharp, false, "DisplayPort 1");
        Save(27, ImageRating.Sharp, false, "DisplayPort 1");
        Save(30, null, false, "DisplayPort 1");
    }

    [AvaloniaFact]
    public void Compares_sessions_with_and_without_an_overlay()
    {
        SaveEvenings();
        var (window, model) = Open();
        SelectTab(window, 2);
        Assert.Equal(5, model.Sessions.Count);

        var contrast = Assert.Single(model.Contrasts);
        Assert.Equal(("Nightlap, ExampleOverlay", "with it, 2 × 58 min", "without it, 3 × 59 min"), (contrast.Title, contrast.With, contrast.Without));
        Assert.Contains(new ContrastLine("Jitter", "0.46 ms", "0.19 ms"), contrast.Lines);
        Assert.Contains(model.Factors, factor => factor is { Description: "ExampleOverlay: inside the game process", Bad: "2 of 2", Sharp: "0 of 2" });
        Assert.Equal("Independent Flip, 99.9% straight, no overlays", model.Sessions[0].Mode);
        Capture(window, "sessions", height: 740);
    }

    [AvaloniaFact]
    public void Last_session_can_be_rated_copied_and_read_from_the_first_page()
    {
        SaveEvenings();
        var (window, model) = Open();
        Play(DemoScene.Waiting, 1);
        Assert.Contains("Last session", VisibleTexts(window));
        model.RateBadCommand.Execute(model.LastSession);
        Assert.True(model.LastSession!.IsBad);
        model.RateBadCommand.Execute(model.LastSession);
        Assert.False(model.LastSession.IsBad);
        Assert.Contains("320.0", File.ReadAllText(_services.LogOf(model.LastSession.Session)), StringComparison.Ordinal);

        var copy = window.GetVisualDescendants().OfType<Button>().First(button => button.IsEffectivelyVisible && Equals(button.Content, "Copy"));
        copy.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal("Copied", copy.Content);
    }

    [AvaloniaFact]
    public void Readable_log_is_there_as_soon_as_the_game_is_over()
    {
        var (_, model) = Open();
        Play(DemoScene.Clear, 90);
        Play(DemoScene.Detour, 20);
        Play(DemoScene.Clear, 30);
        Assert.Null(model.LastSession);
        Play(DemoScene.Waiting, 8);

        var pacing = model.LastSession!.Session.Pacing!;
        string path = _services.LogOf(model.LastSession.Session);
        string log = File.ReadAllText(path);
        Assert.Matches(
            FormattableString.Invariant($@"Average\s+{pacing.AverageFps:0.0}\r?\n\s+1% low\s+{pacing.OnePercentLow:0.0}\s.*\r?\n\s+0\.1% low\s+{pacing.PointOnePercentLow:0.0}\s"),
            log);
        Assert.Contains("StatsWidget lies above the game.", log, StringComparison.Ordinal);
        Assert.Contains("Minute by minute", log, StringComparison.Ordinal);
        Assert.Equal(2, File.ReadAllLines(Path.Combine(_services.LogOf(), GameLog.TableName)).Length);
        if (Environment.GetEnvironmentVariable("FLIPGUARD_SCREENS") is { Length: > 0 } folder)
        {
            File.Copy(path, Path.Combine(folder, "log.txt"), overwrite: true);
        }
    }

    [AvaloniaFact]
    public void Language_switches_at_once_and_is_remembered()
    {
        var (window, model) = Open();
        Play(DemoScene.Clear, 8);
        SelectTab(window, 3);
        var box = window.GetVisualDescendants().OfType<ComboBox>().Single();
        Assert.Equal("English", ((LanguageOption)box.SelectedItem!).Name);

        box.SelectedItem = model.Languages.Single(option => option.Language == UiLanguage.Polish);
        Assert.Same(Texts.Polish, model.Text);
        Assert.Equal("Klatki idą prosto na ekran", model.Headline);
        Assert.Contains("Opcje", VisibleTexts(window));
        Assert.Equal("Polski", ((LanguageOption)box.SelectedItem!).Name);
        Assert.Equal(UiLanguage.Polish, _services.Settings.Current.Language);
        SelectTab(window, 0);
        Capture(window, "polish");
    }

    [AvaloniaFact]
    public void Records_a_minute_of_frames_to_a_file()
    {
        var (window, model) = Open();
        Play(DemoScene.Clear, 8);
        model.ToggleRecordingCommand.Execute(null);
        Play(DemoScene.Clear, 5);
        Assert.Equal("Stop recording", model.RecordingButton);
        Assert.StartsWith("Recording, ", model.RecordingText, StringComparison.Ordinal);

        Play(DemoScene.Clear, 60);
        Assert.Contains("19,200 frames saved. 320 FPS on average, 1% low ", model.RecordingText, StringComparison.Ordinal);
        string[] lines = File.ReadAllLines(model.RecordingFile!);
        Assert.Equal(19_201, lines.Length);

        // The same numbers once more, worked out from the file by sorting all frames.
        int column = Array.IndexOf(lines[0].Split(','), "MsBetweenPresents");
        double[] longest = [.. lines.Skip(1).Select(line => double.Parse(line.Split(',')[column], CultureInfo.InvariantCulture)).OrderDescending()];
        var summary = _services.Recording.Progress.Summary!;
        Assert.Equal(1000 / longest.Average(), summary.AverageFps, 0.06);
        Assert.InRange(summary.OnePercentLow / (1000 / longest.Take(192).Average()), 0.995, 1.005);
        Assert.InRange(summary.PointOnePercentLow!.Value / (1000 / longest.Take(19).Average()), 0.995, 1.005);
        Assert.Contains("Show file", window.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).Select(button => button.Content));
    }

    [AvaloniaFact]
    public void Last_numbers_stay_while_the_game_is_in_the_background()
    {
        var (_, model) = Open();
        Play(DemoScene.Clear, 10);
        string fps = model.FpsText;
        _services.IsGameFocused = false;
        Play(DemoScene.Clear, 2);
        Assert.Equal(VerdictLevel.Paused, model.Level);
        Assert.Equal(fps, model.FpsText);
        Assert.Equal("Last result: Frames go straight to the screen. Measuring continues when you return to the game.", model.Detail);
    }

    [AvaloniaFact]
    public void Shows_sensors_and_saves_options()
    {
        var (window, model) = Open();
        Play(DemoScene.Clear, 8);
        SelectTab(window, 3);
        Capture(window, "options");

        model.SoundOnCaution = true;
        model.GamesText = "cs2.exe, LMU , cs2";
        model.SaveGamesCommand.Execute(null);
        Assert.True(_services.Settings.Current.SoundOnCaution);
        Assert.Equal(["cs2", "LMU"], _services.Settings.Current.Games);
        Assert.Equal("cs2, LMU", model.GamesText);

        model.SaveReportCommand.Execute(null);
        string report = File.ReadAllText(model.Message.Replace("Report saved: ", "", StringComparison.Ordinal));
        Assert.Contains("== Verdict", report, StringComparison.Ordinal);
        Assert.Contains("HardwareIndependentFlip", report, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void Hidden_window_follows_only_the_level()
    {
        var (_, model) = Open();
        int changes = 0;
        model.LevelChanged += () => changes++;
        model.IsVisible = false;
        Play(DemoScene.Clear, 10);
        string fps = model.FpsText;
        Play(DemoScene.Detour, 10);
        Assert.Equal(VerdictLevel.Detour, model.Level);
        Assert.True(changes >= 3);
        Assert.Equal("Nightlap: Frames take a detour through DWM", model.Summary);
        Assert.NotEqual("", fps);
    }

    [AvaloniaFact]
    public void Pulsar_limit_is_saved_and_survives_an_empty_field()
    {
        var (window, model) = Open();
        SelectTab(window, 3);
        model.HasPulsar = true;
        Assert.True(_services.Settings.Current.HasPulsar);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        var field = window.GetVisualDescendants().OfType<NumericUpDown>().Single();
        Assert.Equal(90, field.Value);

        field.Value = 75;
        Assert.Equal(75, _services.Settings.Current.PulsarLowFps);
        field.Value = null;
        Assert.Equal(75, _services.Settings.Current.PulsarLowFps);
    }
}
