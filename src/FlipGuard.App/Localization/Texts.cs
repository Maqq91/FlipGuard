using System.Globalization;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Guard;
using FlipGuard.Core.Overlays;
using FlipGuard.Core.Presentation;
using FlipGuard.Core.Sessions;

namespace FlipGuard.App.Localization;

/// <summary>
/// Every sentence FlipGuard shows, in English. A translation overrides the members; whatever it leaves out stays English.
/// Names of products and of switches inside other programs are never translated here.
/// </summary>
internal class Texts
{
    public static Texts English { get; } = new();

    public static Texts Polish { get; } = new PolishTexts();

    /// <summary>Formats numbers and dates.</summary>
    public virtual CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("en-US");

    public static Texts For(UiLanguage language) => language switch
    {
        UiLanguage.English => English,
        UiLanguage.Polish => Polish,
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pl" ? Polish : English,
    };

    // Window and notification area.
    public virtual string TabNow => "Now";

    public virtual string TabSettings => "Watched settings";

    public virtual string TabSessions => "Sessions";

    public virtual string TabOptions => "Sensors and options";

    public virtual string TrayOpen => "Open FlipGuard";

    public virtual string TrayQuit => "Quit";

    public virtual string Game => "game";

    public virtual string Screen => "screen";

    // Verdict.
    public virtual string Headline(Verdict verdict) => verdict.Reason switch
    {
        VerdictReason.WaitingForGame => "Waiting for a game",
        VerdictReason.ToolMissing => $"{verdict.MissingTool} is missing",
        VerdictReason.SettingsDrifted => "Check your settings before you play",
        VerdictReason.GameInBackground => "Game in the background",
        VerdictReason.CollectingFrames => "Checking",
        VerdictReason.SensorFailed => "Not measuring",
        VerdictReason.NoFrames => "No frames seen",
        VerdictReason.NothingDisplayed => "Frames do not reach the screen",
        VerdictReason.UnknownMode => "Unknown presentation mode",
        VerdictReason.DirectNextToOthers => "Straight to the screen, but not alone",
        VerdictReason.PartlyComposed => "Some frames go through DWM",
        VerdictReason.Composed => verdict.Mode switch
        {
            PresentMode.HardwareLegacyCopy => "The game copies every frame",
            PresentMode.ComposedFlip => "Frames take a detour through DWM",
            _ => "Old blt model, composed by DWM",
        },
        _ => "Frames go straight to the screen",
    };

    public virtual string Detail(Verdict verdict) => verdict.Reason switch
    {
        VerdictReason.WaitingForGame => "Start one in fullscreen and measuring begins on its own.",
        VerdictReason.ToolMissing => "FlipGuard measures frames with it. Without it there is nothing to show.",
        VerdictReason.SettingsDrifted => $"Switched on, but you want it off: {string.Join("; ", verdict.Settings.Select(SettingName))}.",
        VerdictReason.GameInBackground => "Measuring continues when you return to the game.",
        VerdictReason.CollectingFrames => "Collecting the first frames.",
        VerdictReason.SensorFailed => Describe(verdict.Sensor ?? SensorStatus.Off),
        VerdictReason.NoFrames => "The game has focus, but PresentMon reports no frames from it.",
        VerdictReason.NothingDisplayed => "The game renders, but none of its frames was displayed.",
        VerdictReason.Direct => "No overlay is active.",
        VerdictReason.DirectStartedEarlier => "No overlay found, but the game started before FlipGuard. Restart the game to check its libraries too.",
        VerdictReason.DirectLibrariesUnknown => "No window lies above the game. The libraries inside it could not be checked.",
        VerdictReason.DirectNextToOthers => DescribeCompany(verdict.Overlays),
        VerdictReason.PartlyComposed => Format($"{verdict.DirtyShare:P0} of the latest frames did not go straight to the screen."),
        _ => ModeExplanation(verdict.Mode),
    };

    /// <summary>Shown while the game is in the background, which is always the case when FlipGuard shares its monitor.</summary>
    public virtual string LastResult(Verdict last) => $"Last result: {Headline(last)}. Measuring continues when you return to the game.";

    protected virtual string Company(OverlayKind kind, string names) => kind switch
    {
        OverlayKind.WindowAbove => $"Above the game: {names}.",
        OverlayKind.LoadedIntoGame => $"Inside the game process: {names}.",
        OverlayKind.DrawsOnGpu => $"Drawing at the same time: {names}.",
        _ => $"In the background: {names}.",
    };

    public virtual string ModeLabel(PresentMode mode) => mode switch
    {
        PresentMode.HardwareIndependentFlip => "Independent Flip",
        PresentMode.HardwareComposedIndependentFlip => "Independent Flip via MPO",
        PresentMode.HardwareLegacyFlip => "Exclusive fullscreen",
        PresentMode.HardwareLegacyCopy => "Exclusive fullscreen, copied",
        PresentMode.ComposedFlip => "Composed Flip",
        PresentMode.ComposedCopyGpu => "Old blt model",
        PresentMode.ComposedCopyCpu => "Old blt model with GDI",
        _ => "Unknown mode",
    };

    public virtual string ModeExplanation(PresentMode mode) => mode switch
    {
        PresentMode.HardwareIndependentFlip => "Flip model. The game swaps the screen buffer itself and DWM stays out of it.",
        PresentMode.HardwareComposedIndependentFlip => "Flip model. The game has a hardware plane of its own, so DWM does not compose its frames.",
        PresentMode.HardwareLegacyFlip => "PresentMon calls this Legacy Flip, but the name misleads: the game owns the screen and bypasses DWM too.",
        PresentMode.HardwareLegacyCopy => "Old blt model: the game owns the screen, but copies every frame instead of swapping it.",
        PresentMode.ComposedFlip => "Flip model, but DWM composes the frames. That adds latency, and the game loses direct access to the screen.",
        PresentMode.ComposedCopyGpu => "Every frame is copied to the surface of the window, and only then composed by DWM.",
        PresentMode.ComposedCopyCpu => "Every frame is copied, merged with GDI graphics, and only then composed by DWM.",
        _ => "PresentMon could not tell how these frames travel.",
    };

    public virtual string WhatCausesIt => "What causes it";

    /// <param name="window">Name of the program above the game.</param>
    /// <param name="monitors">0 when the number is not known any more.</param>
    public virtual string CauseTitle(CauseKind kind, string? window, int monitors) => kind switch
    {
        CauseKind.WindowAbove => $"{window} lies above the game",
        CauseKind.MultiplaneOverlayDisabled => "MPO is turned off in the registry",
        CauseKind.Windowed => "The game runs in a window",
        CauseKind.SpansMonitors => monitors > 0 ? $"One game window spans {monitors} monitors" : "One game window spans several monitors",
        CauseKind.VulkanOrOpenGl => "The game uses Vulkan or OpenGL without the flip model",
        CauseKind.Direct3D9 => "The game uses DirectX 9",
        CauseKind.WindowedOptimizationsOff => "Optimizations for windowed games are not on",
        CauseKind.WindowedOptimizationsHadNoEffect => "The game stayed on the old model despite the Windows optimizations",
        _ => "No window found that would force this",
    };

    public string CauseAdvice(Cause cause) => cause is { Kind: CauseKind.WindowAbove, Overlay: { } window } ? Advice(window) : CauseAdvice(cause.Kind);

    protected virtual string CauseAdvice(CauseKind kind) => kind switch
    {
        CauseKind.MultiplaneOverlayDisabled => "Without hardware planes every window above the game forces DWM to compose.",
        CauseKind.Windowed => "Set the game to fullscreen, or to a borderless window that fills the monitor.",
        CauseKind.SpansMonitors => "No output can take over the whole buffer then. Join the screens with NVIDIA Surround or AMD Eyefinity.",
        CauseKind.VulkanOrOpenGl => "NVIDIA Control Panel > Manage 3D settings > Vulkan/OpenGL present method: choose Prefer layered on DXGI Swapchain.",
        CauseKind.Direct3D9 => "In a window it stays on the old model. Use regular fullscreen.",
        CauseKind.WindowedOptimizationsOff => "Windows Settings > System > Display > Graphics: turn on Optimizations for windowed games and restart the game.",
        CauseKind.WindowedOptimizationsHadNoEffect => "Use regular fullscreen instead of a borderless window.",
        _ => "Check the display mode and resolution in the game, then press Alt+Tab to leave it and come back.",
    };

    // Overlays.
    public virtual string NextToTheGame => "Next to the game";

    public virtual string Accept => "Accept";

    public virtual string WarnAgain => "Warn me again";

    public virtual string Describe(OverlayEvidence evidence) => evidence switch
    {
        WindowEvidence window =>
            (window.Title.Length > 0 ? $"window “{window.Title}” above the game, " : "window above the game, ")
            + (window.CoversGame ? "covers all of it" : $"{window.Width} × {window.Height} px")
            + (window.IsClickThrough ? ", click-through" : ""),
        LibraryEvidence { IsProxy: true } library => $"the game loads it from outside Windows: {library.Path}",
        LibraryEvidence { IsLeftover: true } library => $"{library.File} is loaded into the game, but the overlay itself is off",
        LibraryEvidence library => $"{library.File} is loaded into the game",
        PresenterEvidence presenter => $"draws through the GPU, {presenter.FramesPerSecond} frames/s",
        ProcessEvidence running => $"runs in the background, process {running.Process}",
        _ => "",
    };

    public string Advice(OverlayFinding finding) => ProductAdvice(finding.ProductId) ?? finding.Evidence switch
    {
        WindowEvidence { IsShell: true } => ShellWindowAdvice,
        WindowEvidence => UnknownWindowAdvice,
        LibraryEvidence => ProxyLibraryAdvice,
        _ => UnknownPresenterAdvice,
    };

    protected virtual string ShellWindowAdvice => "This is the taskbar, a notification or a Windows menu. Click into the game to bring it back on top.";

    protected virtual string UnknownWindowAdvice => "Close this program or move its window to another monitor.";

    protected virtual string ProxyLibraryAdvice => "ReShade, Special K and similar mods work this way. If it is not your mod, remove this file from the game folder.";

    protected virtual string UnknownPresenterAdvice => "Close or minimize this program while you play. If it has a switch for hardware acceleration, turn that off.";

    /// <summary>Where to switch a known overlay off, by id in <see cref="OverlayCatalog"/>.</summary>
    public virtual string? ProductAdvice(string? id) => id switch
    {
        "nvidia-overlay" => "NVIDIA App > Settings > Features: turn off NVIDIA Overlay.",
        "nvidia-filters" => "NVIDIA App > Settings > Features: turn off Game Filters & Photo Mode.",
        "amd-software" => "AMD loads this library into games even with its overlay off. AMD Software > Settings > Preferences: turn off In-Game Overlay.",
        "steam" => "Steam > Settings > In Game: turn off the Steam Overlay. For a single game: Properties > General.",
        "epic" => "Epic Games Launcher > Settings: turn off the in-game overlay.",
        "ubisoft" => "Ubisoft Connect > Settings: turn off the in-game overlay.",
        "ea" => "EA App > Settings > Application: turn off In-game overlay.",
        "discord" => "Discord > Settings > Game Overlay: turn it off. Hardware acceleration is under Settings > Advanced.",
        "xbox-game-bar" => "Windows Settings > Gaming > Game Bar: turn it off, or uninstall Game Bar.",
        "rtss" => "Close RTSS, or add the game in RTSS and set Application detection level to None.",
        "obs" => "Close OBS, or replace the Game Capture source with Display Capture.",
        "overwolf" => "Close Overwolf, or turn off its overlay for this game.",
        "medal" => "Close Medal, or turn off the overlay in its settings.",
        "nahimic" => "Disable the Windows service Nahimic Service: it loads an OSD module into games.",
        "capframex" => "Close CapFrameX when you are done measuring.",
        "frameview" => "Close FrameView when you are done measuring.",
        "presentmon-app" => "Close the PresentMon app when you are done measuring.",
        "reshade" => "Remove the ReShade files from the game folder if you do not use it.",
        "special-k" => "Close Special K, or disable it for this game.",
        "csp" => "This is a mod for Assetto Corsa, not an overlay.",
        "lossless-scaling" => "Close Lossless Scaling: it draws a window of its own above the game.",
        "simhub" => "SimHub > Overlays: stop the layout that lies above the game.",
        "racelab" => "Close RaceLab, or move its widgets to another monitor.",
        "tinypedal" => "Close TinyPedal, or move its widgets to another monitor.",
        "chrome" => "chrome://settings/system: turn off graphics acceleration and relaunch Chrome.",
        "edge" => "edge://settings/system: turn off graphics acceleration and restart Edge.",
        "brave" => "brave://settings/system: turn off graphics acceleration and relaunch Brave.",
        "firefox" => "Settings > General > Performance: turn off hardware acceleration.",
        "spotify" => "Spotify > Settings > Compatibility: turn off hardware acceleration and restart Spotify.",
        "steam-client" => "Steam > Settings > Interface: turn off GPU accelerated rendering in web views, or minimize Steam.",
        "league-client" => "League client > Settings > General: set Close client during game to Always.",
        "teams" => "Close Teams while you play.",
        "nvidia-app" => "Close the window of the NVIDIA App while you play.",
        "wallpaper-engine" => "Wallpaper Engine > Settings: pause playback while another application is fullscreen.",
        "webview" => "Some program embeds a browser. Close what you do not need in the background.",
        _ => null,
    };

    // Numbers of the running game.
    public virtual string PresentationMode => "Presentation mode";

    public virtual string FpsNow => "FPS now";

    public virtual string FpsAverage => "FPS average";

    public virtual string FpsAverageHint => "since this session started";

    public virtual string Vrr(VrrReading? reading) => reading switch
    {
        null => "unknown",
        { IsActive: true } => "on",
        { IsPossible: false } => "unavailable",
        _ => "off",
    };

    public virtual string Describe(RefreshAssessment refresh) => refresh.Range switch
    {
        RefreshRange.AboveRefreshRate => Format($"more than the {refresh.To:0} Hz of the monitor, outside the VRR range"),
        RefreshRange.BelowPulsar => Format($"too low for Pulsar, which works from {refresh.From:0}"),
        RefreshRange.InsidePulsar => Format($"within the range of Pulsar, {refresh.From:0} to {refresh.To:0}"),
        _ => "within the refresh range of the monitor",
    };

    public virtual string LowFps => "1% low";

    public virtual string LowFpsHint => "average of the slowest 1% of frames";

    public virtual string LowestFps => "0.1% low";

    public virtual string LowestFpsHint => "average of the slowest 0.1% of frames";

    public virtual string Jitter => "Jitter";

    public virtual string JitterHint => "average change from one frame to the next";

    public virtual string Latency => "Latency";

    public virtual string LatencyHint => "from the start of a frame to the screen";

    public virtual string Hitches => "Hitches";

    public virtual string HitchesHint(double? longestMs) => longestMs is { } longest
        ? Format($"over 2.5 times a usual frame, longest {longest:0} ms")
        : "frames over 2.5 times longer than usual";

    public virtual string FrameTime => "Frame time, last minute";

    public virtual string FrameTimeHint => "Line: a typical frame. Bars: the longest frame in each half second, yellow for a hitch.";

    public virtual string FrameTimePoint(FramePulse pulse) => Format($"typical {pulse.UsualMs:0.0} ms, longest {pulse.LongestMs:0.0} ms");

    public virtual string SecondsAgo(int seconds) => $"{seconds} s ago";

    public virtual string JustNow => "now";

    // Session and recording.
    public virtual string ThisSession => "This session";

    public virtual string RouteStraight => "straight";

    public virtual string RouteThroughDwm => "through DWM";

    public virtual string Describe(Route route) => route switch
    {
        Route.Direct => "straight to the screen",
        Route.Detour => "through DWM",
        _ => "game in the background or not measured",
    };

    public virtual string Describe(SessionEvent entry) => entry.Kind switch
    {
        SessionEventKind.Overlay => entry.Overlay switch
        {
            OverlayKind.WindowAbove => $"{entry.Subject}: window above the game",
            OverlayKind.LoadedIntoGame => $"{entry.Subject} is inside the game process",
            OverlayKind.DrawsOnGpu => $"{entry.Subject} draws through the GPU",
            _ => $"{entry.Subject} runs in the background",
        },
        SessionEventKind.Detour => $"Frames go through DWM. {CauseTitle(entry.Cause ?? CauseKind.Unknown, entry.Subject, 0)}.",
        SessionEventKind.Recovered => "Straight to the screen again",
        SessionEventKind.NoData => "The measurement broke off",
        SessionEventKind.FocusLost => entry.Subject is { } name ? $"Focus went to {name}" : "Another window took the focus",
        _ => entry.Text ?? "",
    };

    public virtual string NotAGame(string process) => $"{process} is not a game";

    public virtual string NotAGameHint => "FlipGuard will ignore this program. To bring it back, add its name to the list of games in the options.";

    public virtual string RecordFrames(int seconds) => $"Record {seconds} s to CSV";

    public virtual string RecordFramesHint => "One line per frame, in PresentMon's own format. Spreadsheets and scripts made for PresentMon can read it.";

    public virtual string StopRecording => "Stop recording";

    public virtual string ShowFile => "Show file";

    public virtual string Describe(RecordingProgress recording) => recording.Phase switch
    {
        RecordingPhase.Waiting => "Go back to the game. Recording starts once it is measured: one beep means it runs, two beeps mean it is done.",
        RecordingPhase.Running => Format($"Recording, {recording.Seconds:0} of {recording.Length:0} s."),
        RecordingPhase.Finished => Format($"{recording.Frames:N0} frames saved.") + (recording.Summary is { } summary ? $" {Rates(summary)}, {Evenness(summary)}." : ""),
        RecordingPhase.Failed => $"The file could not be written. {recording.Problem}",
        _ => "",
    };

    public virtual string Average(double fps) => Format($"{fps:0} FPS on average");

    public string Rates(FrameSummary pacing) =>
        $"{Average(pacing.AverageFps)}, {Format($"{LowFps} {pacing.OnePercentLow:0}")}"
        + (pacing.PointOnePercentLow is { } lowest ? Format($", {LowestFps} {lowest:0}") : "");

    public virtual string Evenness(FrameSummary pacing) =>
        Format($"jitter {pacing.JitterMs:0.00} ms")
        + (pacing.LatencyMs is { } latency ? Format($", latency {latency:0.0} ms") : "")
        + $", {HitchCount(pacing.Hitches)}";

    protected virtual string HitchCount(long hitches) => hitches == 1 ? "1 hitch" : Format($"{hitches:N0} hitches");

    // Watched settings.
    public virtual string BeforeYouPlay => "Before you play";

    public virtual string NothingWatched => "Some updates turn overlays and hardware acceleration back on. Tick what should stay off in Watched settings, and FlipGuard will tell you here.";

    public virtual string GameInWindow => "Is your game in a window?";

    public virtual string GameInWindowHint => "Games that fill a monitor are found on their own. Pick any other once, and FlipGuard remembers it.";

    public virtual string ChooseProgram => "Choose the program";

    public virtual string MeasureProgram => "Measure it";

    public virtual string GameAdded(string process) => $"Saved. Go back to {process} and measuring begins.";

    public virtual string LastSession => "Last session";

    public virtual string SettingsIntro => "These settings can cost something while you play. Tick the ones that should stay off, and FlipGuard warns you when an update turns one back on. It never changes anything itself.";

    public virtual string CheckNow => "Check now";

    public virtual string SettingName(string id) => id switch
    {
        GuardInspector.NvidiaOverlay => "NVIDIA Overlay",
        GuardInspector.Chrome => "Chrome hardware acceleration",
        GuardInspector.Edge => "Edge hardware acceleration",
        GuardInspector.Brave => "Brave hardware acceleration",
        GuardInspector.Spotify => "Spotify hardware acceleration",
        GuardInspector.Discord => "Discord hardware acceleration",
        GuardInspector.Steam => "Steam web views on the GPU",
        GuardInspector.GameDvr => "Game Bar background recording",

        // Version 1.0 stored the name instead of the id.
        _ => id,
    };

    public virtual string SettingState(string id, GuardReading reading) => reading switch
    {
        GuardReading.Off => "off",
        GuardReading.OffByPolicy => "turned off for good by policy",
        GuardReading.On => "on",
        GuardReading.OnByPolicy => "forced on by policy",
        GuardReading.ProcessRuns => "on, its process is running",
        GuardReading.SwitchNotFound => "no such switch in its settings file",
        _ => "not found",
    };

    public virtual string SettingAdvice(string id) => id switch
    {
        GuardInspector.NvidiaOverlay => ProductAdvice("nvidia-overlay")!,
        GuardInspector.Chrome => $"{ProductAdvice("chrome")} {Policy(id)}",
        GuardInspector.Edge => $"{ProductAdvice("edge")} {Policy(id)}",
        GuardInspector.Brave => $"{ProductAdvice("brave")} {Policy(id)}",
        GuardInspector.Spotify => ProductAdvice("spotify")!,
        GuardInspector.Discord => "Discord > Settings > Advanced: turn off Hardware Acceleration.",
        GuardInspector.Steam => "Steam > Settings > Interface: turn off GPU accelerated rendering in web views.",
        GuardInspector.GameDvr => "Windows Settings > Gaming > Captures: turn off Record what happened.",
        _ => "",
    };

    protected virtual string Policy(string id) => $@"For good: HardwareAccelerationModeEnabled = 0 (DWORD) in HKCU\{GuardInspector.PolicyKeys[id]}.";

    public virtual string SwitchNotFoundHint => "If this program draws through the GPU while you play, you will still see it in the list next to the game.";

    public virtual string WindowsSwitches => "Windows switches";

    public virtual string FactName(SystemFactId id) => id switch
    {
        SystemFactId.MultiplaneOverlay => "Multiplane Overlay (MPO)",
        SystemFactId.WindowedGameOptimizations => "Optimizations for windowed games",
        SystemFactId.VariableRefreshRate => "Variable refresh rate",
        _ => "Hardware-accelerated GPU scheduling",
    };

    public virtual string FactValue(SystemFact fact) => fact switch
    {
        { Id: SystemFactId.MultiplaneOverlay, IsOn: false } => "turned off in the registry",
        { Id: SystemFactId.MultiplaneOverlay } => "not blocked in the registry",
        { IsOn: true } => "on",
        { IsOn: false } => "off",
        _ => "left to Windows",
    };

    public virtual string FactMeaning(SystemFactId id) => id switch
    {
        SystemFactId.MultiplaneOverlay => "Lets a window lie above the game on a hardware plane of its own, without DWM composing both.",
        SystemFactId.WindowedGameOptimizations => "Moves DirectX 10 and 11 games in a window from the old blt model to the flip model.",
        SystemFactId.VariableRefreshRate => "Adds variable refresh to fullscreen DirectX 11 games that do not support it themselves.",
        _ => "The graphics card manages its own queue instead of Windows.",
    };

    // Session history.
    public virtual string NoSessionsYet => "The first session is saved when you leave the game.";

    public virtual string RateSessions => "Mark the sessions in which the picture looked sharp and those in which it looked bad. FlipGuard then shows what they have in common.";

    public virtual string NoDifference => "Sharp and bad sessions do not differ in anything FlipGuard measures.";

    public virtual string WithAndWithout => "With and without an overlay";

    public virtual string WithAndWithoutHint => "Averages of your own sessions, so the matches differ too. The more you play both ways, the more this says.";

    public virtual string ContrastTitle(OverlayContrast contrast) => $"{contrast.Game}, {contrast.Overlay}";

    public virtual string With(SessionNumbers numbers) => $"with it, {Amount(numbers)}";

    public virtual string Without(SessionNumbers numbers) => $"without it, {Amount(numbers)}";

    protected static string Amount(SessionNumbers numbers) => $"{numbers.Sessions} × {Length(numbers.Seconds / numbers.Sessions)}";

    public virtual string StraightShare => "Straight to the screen";

    public virtual string VrrShare => "G-SYNC on";

    public virtual string HitchesPerHour => "Hitches per hour";

    public virtual string BadAgainstSharp => "What sets bad sessions apart";

    public virtual string BadAgainstSharpHint => "A hint, not a proof. The more sessions you rate, the more it is worth.";

    public virtual string InBad => "in bad ones";

    public virtual string InSharp => "in sharp ones";

    public virtual string CountOf(int part, int whole) => $"{part} of {whole}";

    public virtual string Describe(SessionTrait trait) => trait.Kind switch
    {
        TraitKind.PresentMode => $"mode: {ModeLabel(Enum.Parse<PresentMode>(trait.Subject))}",
        TraitKind.SomeFramesComposed => "some frames went through DWM",
        TraitKind.WindowAbove => $"{trait.Subject}: window above the game",
        TraitKind.LoadedIntoGame => $"{trait.Subject}: inside the game process",
        TraitKind.DrawsOnGpu => $"{trait.Subject}: draws through the GPU",
        TraitKind.RunsInBackground => $"{trait.Subject}: runs in the background",
        TraitKind.SettingOn => $"{SettingName(trait.Subject)}: on",
        TraitKind.VrrOn => "G-SYNC on",
        TraitKind.VrrPartlyOff => "G-SYNC off for a part of the session",
        TraitKind.InsideRefreshRange => "FPS within the refresh range",
        TraitKind.OutsideRefreshRange => "FPS outside the refresh range",
        _ => trait.Subject,
    };

    public virtual string Sharp => "Sharp";

    public virtual string SharpHint => "The picture was sharp in this session";

    public virtual string Bad => "Bad";

    public virtual string BadHint => "The picture was bad in this session";

    public virtual string Copy => "Copy";

    public virtual string CopyHint => "Copies the numbers as text, ready to paste into a post";

    public virtual string Copied => "Copied";

    public virtual string Log => "Log";

    public virtual string LogHint => "Opens the file with all numbers of this game";

    public virtual string OpenFolder => "Open game logs";

    public virtual string OpenFolderHint => "A readable file for every game, and one table with all of them for Excel";

    public virtual string NoOverlays => "no overlays";

    public virtual string Straight(double share) => $"{Percent(share)} straight";

    /// <summary>The numbers of a session as text for a post or a bug report.</summary>
    public virtual string Summary(SessionRecord session, string version)
    {
        string vrr = session.VrrShare is { } share ? $", G-SYNC on for {Percent(share)}" : "";
        string numbers = session.Pacing is { } pacing ? $"{Rates(pacing)}\n{Evenness(pacing)}" : Average(session.AverageFps);
        string screen = session.Display is { } display ? Format($"{display.Name}, {display.Width} × {display.Height}, {display.RefreshHz:0} Hz\n") : "";
        return Format($"{session.Game}, {Length(session.MeasuredSeconds)}, {session.StartedAt.ToLocalTime():d MMM yyyy}\n")
            + screen
            + $"{ModeLabel(session.MainMode)}, {Percent(session.DirectShare)} straight to the screen{vrr}\n"
            + $"{numbers}\n"
            + $"Next to the game: {OverlayNames(session)}\n"
            + $"Measured with FlipGuard {version}";
    }

    // Log of a game.
    public virtual string LogPeriod(DateTimeOffset start, DateTimeOffset end, double measuredSeconds) =>
        Format($"{start:d MMMM yyyy}, {start:HH:mm} to {end:HH:mm}, {Length(measuredSeconds)} measured");

    public virtual string LogFps => "FPS";

    public virtual string LogAverage => "Average";

    public virtual string LogNotMeasured => "FlipGuard 1.0 did not record 1% low, 0.1% low, jitter and latency.";

    public virtual string LogFrames => "Frames";

    public virtual string LogLongest => "Longest frame";

    public virtual string LogWay => "Way to the screen";

    public virtual string LogMode => "Mode";

    public virtual string LogInsideRange => "FPS within the refresh range";

    public virtual string LogMonitor => "Monitor";

    public virtual string LogRating => "Picture";

    public virtual string LogShare(double share) => $"{Percent(share)} of the time";

    public virtual string LogHappened => "What happened";

    public virtual string LogMinutes => "Minute by minute";

    public virtual string LogTime => "Time";

    /// <summary>Column names of the table with all games, in the order of <see cref="GameTable"/>.</summary>
    public virtual IReadOnlyList<string> TableColumns { get; } =
    [
        "Date", "Time", "Game", "Minutes", "FPS average", "1% low", "0.1% low", "Longest frame (ms)", "Jitter (ms)", "Latency (ms)", "Hitches",
        "Mode", "Straight to the screen (%)", "G-SYNC on (%)", "Next to the game", "Monitor", "Resolution", "Hz", "Picture",
    ];

    public string OverlayNames(SessionRecord session) => session.Overlays.Count == 0
        ? NoOverlays
        : string.Join(", ", session.Overlays.Select(overlay => overlay.Name).Distinct());

    /// <summary>Rounded down, so that 99.97% never reads as a perfect 100%.</summary>
    public string Percent(double share) => Format($"{Math.Floor(share * 1000) / 10:0.#}%");

    public static string Length(double seconds) => TimeSpan.FromSeconds(seconds) switch
    {
        { TotalHours: >= 1 } time => $"{(int)time.TotalHours} h {time.Minutes:00} min",
        { TotalMinutes: >= 1 } time => $"{time.Minutes} min",
        var time => $"{time.Seconds} s",
    };

    // Sensors and options.
    public virtual string SensorFrames => "Frames";

    public virtual string SensorLibraries => "Libraries inside the game";

    public virtual string SensorCost => "Cost of measuring";

    public virtual string Cost(double? percent) => percent is { } value ? Format($"{value:0.0}% of the processor") : "measuring";

    public virtual string Describe(SensorStatus status) => status.Note switch
    {
        SensorNote.Off => "Waits for a game.",
        SensorNote.Starting => "Starting.",
        SensorNote.MeasuringFrames => $"{status.Detail} measures frames.",
        SensorNote.WatchingLibraries => "Sees every library that games load.",
        SensorNote.ReadingVrr => "The NVIDIA driver reports the state of G-SYNC.",
        SensorNote.Simulated => "Demo, simulated.",
        SensorNote.NeedsAdministrator => "Needs administrator rights. Start FlipGuard as administrator.",
        SensorNote.ToolMissing => $"{status.Detail} is missing. Download it below.",
        SensorNote.ToolModified => $"{status.Detail} is not the official file, so FlipGuard does not start it. Delete it and download it again.",
        SensorNote.ToolStopped => $"PresentMon stopped. {status.Detail}",
        SensorNote.SessionStopped => "Another program ended the ETW session. Restart FlipGuard.",
        SensorNote.NoNvidiaDriver => "No NVIDIA driver, so the state of variable refresh is unknown.",
        SensorNote.DriverTooOld => "This NVIDIA driver is too old to report the state of G-SYNC.",
        SensorNote.DriverRefused => $"The NVIDIA driver gave no answer. {status.Detail}",
        _ => $"It does not work: {status.Detail}",
    };

    public virtual string Options => "Options";

    public virtual string SoundOnDetour => "Sound when frames start going through DWM";

    public virtual string SoundOnCaution => "Sound when an overlay shows up next to the game";

    public virtual string Play => "Play";

    public virtual string StartWithWindows => "Start with Windows, in the notification area and without a UAC prompt";

    public virtual string HasPulsar => "My monitor has G-SYNC Pulsar";

    public virtual string PulsarLowFpsHint => "The same number as Pulsar Low FPS in the menu of the monitor, 90 by default. At this rate and below Pulsar switches itself off.";

    public virtual string Language => "Language";

    public virtual string LanguageOfWindows => "Same as Windows";

    public virtual string WindowedGames => "Games that run in a window";

    public virtual string WindowedGamesHint => "Process names, separated by commas. You can also pick an open program on the first page while no game runs.";

    public virtual string SaveList => "Save list";

    public virtual string SaveReport => "Save diagnostic report";

    public virtual string ProjectPage => "Source code and help";

    public virtual string Download(string? tool) => $"Download {tool} from Intel's GitHub";

    public virtual string DownloadHint => "Less than a megabyte, the official release. FlipGuard compares its SHA-256 with the one published on GitHub before it starts the program.";

    public virtual string Downloading => "Downloading and checking the SHA-256.";

    public virtual string Downloaded => "PresentMon is ready.";

    public virtual string DownloadFailed(string problem) => $"PresentMon could not be downloaded. {problem}";

    public virtual string ReportSaved(string path) => $"Report saved: {path}";

    public virtual string ReportFailed(string problem) => $"The report could not be saved. {problem}";

    public virtual string ListSaved => "List of games saved.";

    public virtual string AutostartOn => "FlipGuard now starts when you log on, from a copy in Program Files.";

    public virtual string AutostartOff => "FlipGuard no longer starts with Windows.";

    public virtual string AutostartFailed(string problem) => $"Starting with Windows could not be changed. {problem}";

    public virtual string AutostartUpdated(string version) => $"The copy that starts with Windows is now version {version} too.";

    protected string Format(FormattableString text) => text.ToString(Culture);

    private string DescribeCompany(IReadOnlyList<OverlayFinding> overlays) => string.Join(' ', overlays
        .GroupBy(overlay => overlay.Kind)
        .OrderBy(group => group.Key)
        .Select(group => Company(group.Key, string.Join(", ", group.Select(overlay => overlay.Name)))));
}
