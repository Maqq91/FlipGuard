namespace FlipGuard.Core.Desktop;

/// <param name="FilledMonitors">0 for a windowed game, 1 for fullscreen or borderless, more when one window spans displays.</param>
public sealed record ActiveGame(
    int ProcessId,
    string ProcessName,
    nint Window,
    ScreenRect Bounds,
    MonitorInfo? Monitor,
    int FilledMonitors,
    bool IsFocused);

/// <param name="Candidate">A window that fills a monitor but has not been seen presenting frames yet.</param>
public sealed record GameDetection(ActiveGame? Game, WindowInfo? Candidate);

/// <summary>A program with an open window that the user can name as a game.</summary>
public sealed record OpenProgram(string Process, string Title);

/// <summary>
/// Decides which process is the game: a listed one, or any process whose foreground window fills a monitor and presents
/// frames continuously. The choice sticks until the process is gone, so Alt+Tab does not end a session.
/// </summary>
public sealed class GameDetector(TimeProvider time)
{
    private static readonly TimeSpan ExitGrace = TimeSpan.FromSeconds(5);

    /// <summary>Nobody plays in a smaller window. Launchers and tool windows often are.</summary>
    private const int SmallestWidth = 480, SmallestHeight = 360;

    private static readonly HashSet<string> BuiltInNeverGames = ProcessNames.ToSet(
    [
        "FlipGuard", "explorer", "dwm", "ApplicationFrameHost", "LockApp", "LogonUI", "SearchHost", "StartMenuExperienceHost",
        "ShellExperienceHost", "TextInputHost", "SystemSettings", "Taskmgr", "ScreenClippingHost", "SnippingTool", "mstsc",
        "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "msedgewebview2",
        "Spotify", "vlc", "mpv", "mpc-hc64", "mpc-be64", "PotPlayerMini64", "Photos", "Video.UI",
        "Code", "devenv", "rider64", "webstorm64", "phpstorm64", "idea64", "WindowsTerminal", "Claude",
        "Discord", "ms-teams", "Teams", "slack", "Zoom", "POWERPNT", "obs64",
        "steam", "steamwebhelper", "EpicGamesLauncher", "GalaxyClient", "EADesktop", "UbisoftConnect", "upc", "Battle.net", "XboxPcApp",
        "Riot Client", "RiotClientUx", "LeagueClientUx", "LeagueClientUxRender",
        "NVIDIA App", "NVIDIA Overlay", "wallpaper32", "wallpaper64",
        "LosslessScaling", "CapFrameX", "SimHubWPF",
    ]);

    private int _processId;
    private string _processName = "";
    private long _lastSeen;

    public GameDetection Update(
        DesktopSnapshot desktop,
        IReadOnlySet<string> knownGames,
        IReadOnlySet<string> neverGames,
        Func<int, bool> presentsFrames)
    {
        ArgumentNullException.ThrowIfNull(desktop);
        ArgumentNullException.ThrowIfNull(knownGames);
        ArgumentNullException.ThrowIfNull(neverGames);
        ArgumentNullException.ThrowIfNull(presentsFrames);

        ForgetWhenGone(desktop);
        if (_processId != 0 && neverGames.Contains(ProcessNames.Normalize(_processName)))
        {
            _processId = 0;
        }

        WindowInfo? candidate = null;
        var foreground = desktop.Windows.FirstOrDefault(window => window.Handle == desktop.ForegroundWindow);
        if (foreground is not null && foreground.ProcessId != _processId)
        {
            string name = ProcessNames.Normalize(foreground.ProcessName);
            bool known = knownGames.Contains(name);
            bool looksLikeGame = !BuiltInNeverGames.Contains(name)
                && foreground.IsBorderless
                && desktop.CountMonitorsFilledBy(foreground.Bounds) > 0;

            if (neverGames.Contains(name))
            {
                // The user said so.
            }
            else if (known || (looksLikeGame && presentsFrames(foreground.ProcessId)))
            {
                Adopt(foreground);
            }
            else if (looksLikeGame)
            {
                candidate = foreground;
            }
        }

        return new GameDetection(_processId == 0 ? null : Describe(desktop), candidate);
    }

    /// <summary>
    /// Programs that could be a game in a window, by name. Only the user can tell which one is, because a game in a window
    /// looks like any other program.
    /// </summary>
    public static IReadOnlyList<OpenProgram> ListPrograms(DesktopSnapshot desktop, IReadOnlySet<string> knownGames)
    {
        ArgumentNullException.ThrowIfNull(desktop);
        ArgumentNullException.ThrowIfNull(knownGames);
        return [.. desktop.Windows
            .Where(window => !window.IsClickThrough && window.Bounds.Width >= SmallestWidth && window.Bounds.Height >= SmallestHeight)
            .Select(window => new OpenProgram(ProcessNames.Normalize(window.ProcessName), window.Title))
            .Where(program => program.Process.Length > 0 && !BuiltInNeverGames.Contains(program.Process) && !knownGames.Contains(program.Process))
            .DistinctBy(program => program.Process, ProcessNames.Comparer)
            .OrderBy(program => program.Process, ProcessNames.Comparer)];
    }

    /// <summary>Accepts a candidate without frame evidence, used when frames cannot be measured at all.</summary>
    public ActiveGame Confirm(WindowInfo candidate, DesktopSnapshot desktop)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(desktop);
        Adopt(candidate);
        return Describe(desktop);
    }

    private void Adopt(WindowInfo window)
    {
        _processId = window.ProcessId;
        _processName = window.ProcessName;
        _lastSeen = time.GetTimestamp();
    }

    private void ForgetWhenGone(DesktopSnapshot desktop)
    {
        if (_processId == 0)
        {
            return;
        }

        if (desktop.ProcessesWithWindows.Contains(_processId))
        {
            _lastSeen = time.GetTimestamp();
        }
        else if (time.GetElapsedTime(_lastSeen) > ExitGrace)
        {
            _processId = 0;
        }
    }

    private ActiveGame Describe(DesktopSnapshot desktop)
    {
        var window = desktop.Windows.FirstOrDefault(w => w.Handle == desktop.ForegroundWindow && w.ProcessId == _processId)
            ?? desktop.Windows.Where(w => w.ProcessId == _processId).MaxBy(w => w.Bounds.Area);

        return new ActiveGame(
            _processId,
            _processName,
            window?.Handle ?? 0,
            window?.Bounds ?? default,
            window is null ? null : desktop.MonitorOf(window.Bounds),
            window is null ? 0 : desktop.CountMonitorsFilledBy(window.Bounds),
            desktop.ForegroundProcessId == _processId);
    }
}
