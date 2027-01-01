using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FlipGuard.App.Localization;
using FlipGuard.Core.Desktop;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App.ViewModels;

/// <summary>The running game. Sessions and options are in the other two parts of this class.</summary>
internal sealed partial class MainViewModel : ObservableObject
{
    private const string Dash = "–";
    private const int RecordingSeconds = 60;

    private readonly IAppServices _services;
    private readonly Action<Action> _onUi;
    private EngineSnapshot? _latest, _lastMeasured;
    private bool _isVisible = true;

    public MainViewModel(IAppServices services, Action<Action> onUi)
    {
        _services = services;
        _onUi = onUi;
        var settings = services.Settings.Current;
        Text = Texts.For(settings.Language);
        LoadOptions(settings);
        ShowNothingYet();
        services.Engine.SnapshotReady += snapshot => _onUi(() => Receive(snapshot));
        services.Engine.SessionFinished += _ => _onUi(ReloadSessions);
        ReloadSessions();
        _ = LoadAutostartAsync();
    }

    /// <summary>Raised when the level changes, also while the window is hidden. Drives the tray icon.</summary>
    public event Action? LevelChanged;

    /// <summary>All sentences in the chosen language.</summary>
    [ObservableProperty]
    public partial Texts Text { get; private set; }

    // Verdict and route.
    [ObservableProperty]
    public partial VerdictLevel Level { get; private set; } = VerdictLevel.Idle;

    [ObservableProperty]
    public partial string Headline { get; private set; } = "";

    [ObservableProperty]
    public partial string Detail { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ExcludeText))]
    public partial string GameLabel { get; private set; } = "";

    [ObservableProperty]
    public partial string MonitorLabel { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<string> Obstacles { get; private set; } = [];

    // Measurements.
    [ObservableProperty]
    public partial bool HasGame { get; private set; }

    [ObservableProperty]
    public partial string ModeText { get; private set; } = Dash;

    [ObservableProperty]
    public partial string ModeExplanation { get; private set; } = "";

    [ObservableProperty]
    public partial string FpsText { get; private set; } = Dash;

    [ObservableProperty]
    public partial string RefreshText { get; private set; } = "";

    [ObservableProperty]
    public partial string VrrText { get; private set; } = Dash;

    [ObservableProperty]
    public partial string AverageText { get; private set; } = Dash;

    [ObservableProperty]
    public partial string LowFpsText { get; private set; } = Dash;

    [ObservableProperty]
    public partial string LowestFpsText { get; private set; } = Dash;

    [ObservableProperty]
    public partial string JitterText { get; private set; } = Dash;

    [ObservableProperty]
    public partial string LatencyText { get; private set; } = Dash;

    [ObservableProperty]
    public partial string HitchesText { get; private set; } = Dash;

    [ObservableProperty]
    public partial string HitchesHint { get; private set; } = "";

    // Current session.
    [ObservableProperty]
    public partial IReadOnlyList<FramePulse> Pulse { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<TimelineSegment> Timeline { get; private set; } = [];

    [ObservableProperty]
    public partial double SessionSeconds { get; private set; }

    [ObservableProperty]
    public partial DateTimeOffset SessionStart { get; private set; }

    // Recording to CSV.
    [ObservableProperty]
    public partial string RecordingText { get; private set; } = "";

    [ObservableProperty]
    public partial string RecordingButton { get; private set; } = "";

    /// <summary>The finished file, or null while there is nothing to show.</summary>
    [ObservableProperty]
    public partial string? RecordingFile { get; private set; }

    [ObservableProperty]
    public partial bool ShowsRecording { get; private set; }

    public ObservableCollection<CauseRow> Causes { get; } = [];

    public ObservableCollection<OverlayRow> Overlays { get; } = [];

    public ObservableCollection<EventRow> Events { get; } = [];

    public ObservableCollection<GuardRow> Guards { get; } = [];

    public ObservableCollection<GuardRow> WatchedGuards { get; } = [];

    public ObservableCollection<FactRow> Facts { get; } = [];

    /// <summary>For a game in a window, which looks like any other program.</summary>
    public ObservableCollection<ProgramRow> OpenPrograms { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddGameCommand))]
    public partial ProgramRow? SelectedProgram { get; set; }

    /// <summary>The program that was picked last, until a game is found.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddedGameText))]
    public partial string? AddedGame { get; private set; }

    public string AddedGameText => AddedGame is null ? "" : Text.GameAdded(AddedGame);

    [ObservableProperty]
    public partial bool ShowsOpenPrograms { get; private set; }

    public string ExcludeText => Text.NotAGame(GameLabel);

    /// <summary>One line for the tray tooltip.</summary>
    public string Summary => HasGame ? $"{GameLabel}: {Headline}" : Headline;

    /// <summary>While hidden, only the level is tracked, so the window costs nothing during a game.</summary>
    public bool IsVisible
    {
        get => _isVisible;
        set
        {
            _isVisible = value;
            if (value && _latest is not null)
            {
                Show(_latest);
            }
        }
    }

    internal void Receive(EngineSnapshot snapshot)
    {
        _latest = snapshot;
        if (IsMeasured(snapshot))
        {
            _lastMeasured = snapshot;
        }

        bool levelChanged = snapshot.Verdict.Level != Level;
        if (_isVisible || levelChanged)
        {
            Show(snapshot);
        }

        if (levelChanged)
        {
            LevelChanged?.Invoke();
        }
    }

    /// <summary>The first snapshot takes half a second. Until then the window already says something.</summary>
    private void ShowNothingYet()
    {
        var waiting = new Verdict(VerdictLevel.Idle, VerdictReason.WaitingForGame);
        (Headline, Detail, GameLabel, MonitorLabel) = (Text.Headline(waiting), Text.Detail(waiting), Text.Game, Text.Screen);
    }

    private static bool IsMeasured(EngineSnapshot snapshot) =>
        snapshot is { Frames: not null, Verdict.Level: VerdictLevel.Clear or VerdictLevel.Caution or VerdictLevel.Detour };

    private void Show(EngineSnapshot snapshot)
    {
        var (verdict, game) = (snapshot.Verdict, snapshot.Game);

        // Without a second monitor the game is always in the background when somebody reads this window.
        var last = verdict.Level is VerdictLevel.Paused or VerdictLevel.Measuring && _lastMeasured?.Game?.ProcessId == game?.ProcessId
            ? _lastMeasured
            : null;
        Level = verdict.Level;
        Headline = Text.Headline(verdict);
        Detail = verdict.Level == VerdictLevel.Paused && last is not null ? Text.LastResult(last.Verdict) : Text.Detail(verdict);
        HasGame = game is not null;
        GameLabel = game is null ? Text.Game : ProcessNames.Normalize(game.ProcessName);
        MonitorLabel = game?.Monitor switch
        {
            null => Text.Screen,
            { RefreshHz: > 0 } monitor => $"{monitor.Name}, {monitor.RefreshHz.ToString("0", Text.Culture)} Hz",
            var monitor => monitor.Name,
        };
        Obstacles = verdict.Level is VerdictLevel.Caution or VerdictLevel.Detour ? FindObstacles(snapshot.Overlays) : [];

        ShowFrames(IsMeasured(snapshot) ? snapshot : last);
        ShowSession(snapshot.Session);
        ShowRecording(snapshot.Recording);

        Replace(Causes, [.. verdict.Causes.Select(cause => CauseRow.From(cause, Text))]);

        // During a detour the windows above the game are already listed as its causes.
        Replace(Overlays, [.. snapshot.Overlays
            .Where(overlay => verdict.Causes.Count == 0 || overlay.Kind != OverlayKind.WindowAbove)
            .Select(overlay => OverlayRow.From(overlay, Text))]);

        Replace(Guards, [.. snapshot.Guards
            .Where(guard => guard.Status != GuardStatus.Absent || guard.IsWatched)
            .Select(guard => GuardRow.From(guard, Text))]);
        Replace(WatchedGuards, [.. Guards.Where(guard => guard.IsWatched && guard.Status != GuardStatus.Absent)]);
        Replace(Facts, [.. snapshot.Facts.Select(fact => FactRow.From(fact, Text))]);
        ShowPrograms(snapshot.OpenPrograms);
        ShowSensors(snapshot.Sensors);
        DetectPulsar(snapshot.Monitors);
        OnPropertyChanged(nameof(Summary));
    }

    private void ShowFrames(EngineSnapshot? measured)
    {
        var frames = measured?.Frames;
        ModeText = frames is null ? Dash : Text.ModeLabel(frames.Mode);
        ModeExplanation = frames is null ? "" : Text.ModeExplanation(frames.Mode);
        FpsText = frames?.Fps.ToString("0", Text.Culture) ?? Dash;
        RefreshText = measured?.Refresh is { } refresh ? Text.Describe(refresh) : "";
        VrrText = measured is null ? Dash : Text.Vrr(measured.Vrr);
    }

    private void ShowSession(SessionProgress? session)
    {
        var pacing = session?.Pacing;
        AverageText = pacing?.AverageFps.ToString("0", Text.Culture) ?? Dash;
        LowFpsText = pacing?.OnePercentLow.ToString("0", Text.Culture) ?? Dash;
        LowestFpsText = pacing?.PointOnePercentLow?.ToString("0", Text.Culture) ?? Dash;
        JitterText = pacing?.JitterMs.ToString("0.00 ms", Text.Culture) ?? Dash;
        LatencyText = pacing?.LatencyMs?.ToString("0.0 ms", Text.Culture) ?? Dash;
        HitchesText = pacing?.Hitches.ToString("N0", Text.Culture) ?? Dash;
        HitchesHint = Text.HitchesHint(pacing is { Hitches: > 0 } ? pacing.LongestMs : null);

        Pulse = session?.Pulse ?? [];
        Timeline = session?.Timeline ?? [];
        SessionSeconds = session?.Elapsed ?? 0;
        SessionStart = session?.StartedAt.ToLocalTime() ?? default;
        Replace(Events, [.. (session?.Events ?? []).Reverse().Take(8).Select(entry =>
            new EventRow(SessionStart.AddSeconds(entry.At).ToString("HH:mm:ss", Text.Culture), Text.Describe(entry)))]);
    }

    private void ShowRecording(RecordingProgress recording)
    {
        RecordingText = Text.Describe(recording);
        RecordingButton = recording.IsActive ? Text.StopRecording : Text.RecordFrames(RecordingSeconds);
        RecordingFile = recording.Phase == RecordingPhase.Finished ? recording.Path : null;
        ShowsRecording = HasGame || RecordingText.Length > 0;
    }

    /// <summary>
    /// Titles change all the time. The list is rebuilt only when a program opens or closes, so that it holds still while
    /// somebody is choosing.
    /// </summary>
    private void ShowPrograms(IReadOnlyList<OpenProgram> programs)
    {
        if (HasGame)
        {
            AddedGame = null;
        }

        if (!OpenPrograms.Select(row => row.Process).SequenceEqual(programs.Select(program => program.Process)))
        {
            string? selected = SelectedProgram?.Process;
            Replace(OpenPrograms, [.. programs.Select(ProgramRow.From)]);
            SelectedProgram = OpenPrograms.FirstOrDefault(row => row.Process == selected);
        }

        ShowsOpenPrograms = programs.Count > 0 || AddedGame is not null;
    }

    /// <summary>What to draw on the route: windows above the game first, then hooks, then other GPU clients.</summary>
    private static List<string> FindObstacles(IReadOnlyList<OverlayFinding> overlays) =>
        [.. overlays.Where(overlay => overlay.RaisesCaution).OrderBy(overlay => overlay.Kind).Select(overlay => overlay.Name).Distinct().Take(3)];

    [RelayCommand]
    private void ToggleAccepted(string key) => _services.Settings.Update(settings => settings with
    {
        AcceptedOverlays = settings.AcceptedOverlays.Contains(key)
            ? [.. settings.AcceptedOverlays.Where(accepted => accepted != key)]
            : [.. settings.AcceptedOverlays, key],
    });

    /// <summary>For players and other fullscreen programs that were taken for a game.</summary>
    [RelayCommand]
    private void ExcludeGame() => ChangeGames(
        games => games.Where(game => !ProcessNames.Same(game, GameLabel)),
        neverGames => neverGames.Append(GameLabel));

    /// <summary>For games in a window, without having to know the name of their process.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedProgram))]
    private void AddGame()
    {
        string process = SelectedProgram!.Process;
        ChangeGames(
            games => games.Append(process),
            neverGames => neverGames.Where(game => !ProcessNames.Same(game, process)));
        AddedGame = process;
        SelectedProgram = null;
    }

    private bool HasSelectedProgram() => SelectedProgram is not null;

    private void ChangeGames(Func<IEnumerable<string>, IEnumerable<string>> games, Func<IEnumerable<string>, IEnumerable<string>> neverGames)
    {
        var updated = _services.Settings.Update(settings => settings with
        {
            Games = [.. games(settings.Games).Distinct(ProcessNames.Comparer)],
            NeverGames = [.. neverGames(settings.NeverGames).Distinct(ProcessNames.Comparer)],
        });
        GamesText = string.Join(", ", updated.Games);
    }

    [RelayCommand]
    private void ToggleWatched(string id)
    {
        _services.Settings.Update(settings => settings with
        {
            WatchedSettings = settings.WatchedSettings.Contains(id)
                ? [.. settings.WatchedSettings.Where(watched => watched != id)]
                : [.. settings.WatchedSettings, id],
        });
        _services.Engine.RequestGuardRefresh();
    }

    [RelayCommand]
    private void RefreshGuards() => _services.Engine.RequestGuardRefresh();

    [RelayCommand]
    private void ToggleRecording()
    {
        if (_services.Recording.Progress.IsActive)
        {
            _services.Recording.Cancel();
        }
        else
        {
            _services.Recording.Request(TimeSpan.FromSeconds(RecordingSeconds));
        }

        ShowRecording(_services.Recording.Progress);
    }

    [RelayCommand]
    private void ShowRecordingFile()
    {
        if (RecordingFile is { } path)
        {
            _services.Reveal(path);
        }
    }

    /// <summary>Touches the collection only when something changed, so unchanged rows are not drawn again.</summary>
    private static void Replace<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
    {
        if (target.SequenceEqual(items))
        {
            return;
        }

        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }
}
