using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using FlipGuard.App.Localization;
using FlipGuard.Core.Desktop;
using FlipGuard.Core.Engine;
using FlipGuard.Core.Overlays;

namespace FlipGuard.App;

/// <summary>
/// Everything needed to find out why a sensor misbehaves on a particular PC, as plain text. It is meant for public bug
/// reports: always in English, and without the titles of ordinary windows and the name of the user's folder.
/// </summary>
internal static class DiagnosticReport
{
    private const int LogLines = 60;

    public static string Build(
        EngineSnapshot? snapshot, DesktopSnapshot desktop, IReadOnlyList<string> captureOutput, ModuleTracker modules, string logPath)
    {
        var text = new StringBuilder();
        void Line(FormattableString line) => text.AppendLine(line.ToString(CultureInfo.InvariantCulture));
        void Section(string title) => text.AppendLine().Append("== ").AppendLine(title);

        Line($"FlipGuard {AppVersion.Short}, {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        Line($"{RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}");
        Line($"administrator: {Environment.IsPrivilegedProcess}, logical processors: {Environment.ProcessorCount}");
        text.AppendLine("This report names running programs and the titles of windows that stay on top. Read it before you share it.");

        if (snapshot is not null)
        {
            AddSnapshot(snapshot, modules, Line, Section);
        }

        Section("Monitors");
        foreach (var monitor in desktop.Monitors)
        {
            Line($"{monitor.DeviceName}: {monitor.Name}, {Describe(monitor.Bounds)}, {monitor.RefreshHz} Hz, {monitor.Connection}");
        }

        Section("Visible windows, topmost first");
        foreach (var window in desktop.Windows)
        {
            Line($"{window.ProcessName} [{window.ClassName}] {(window.IsTopmost ? $"\"{window.Title}\" " : "")}{Describe(window.Bounds)} topmost={window.IsTopmost} borderless={window.IsBorderless} clickthrough={window.IsClickThrough} alpha={window.Opacity}{(window.Handle == desktop.ForegroundWindow ? " <- focus" : "")}");
        }

        Section("Last output of PresentMon");
        foreach (string line in captureOutput)
        {
            text.AppendLine(line);
        }

        Section("End of the log");
        if (File.Exists(logPath))
        {
            foreach (string line in File.ReadLines(logPath).TakeLast(LogLines))
            {
                text.AppendLine(line);
            }
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return home.Length == 0 ? text.ToString() : text.ToString().Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
    }

    private static void AddSnapshot(EngineSnapshot snapshot, ModuleTracker modules, Action<FormattableString> line, Action<string> section)
    {
        var (english, verdict) = (Texts.English, snapshot.Verdict);
        section("Verdict");
        line($"{verdict.Level}, {verdict.Reason}: {english.Headline(verdict)}. {english.Detail(verdict)}");
        foreach (var cause in verdict.Causes)
        {
            line($"  {english.CauseTitle(cause.Kind, cause.Overlay?.Name, cause.Monitors)}");
        }

        if (snapshot.Game is { } game)
        {
            line($"game: {game.ProcessName}, {Describe(game.Bounds)}, fills {game.FilledMonitors} monitors, focused={game.IsFocused}");
        }

        if (snapshot.Frames is { } frames)
        {
            line($"frames: {frames.Mode}, {frames.Fps:0} FPS, {frames.DisplayedFrames} displayed, clean {frames.CleanShare:P1}, {frames.Runtime}, sync interval {frames.SyncInterval}, tearing {frames.AllowsTearing}, layer {frames.DisplayLayer}");
            line($"refresh: {snapshot.Refresh?.Range}, G-SYNC: {snapshot.Vrr}");
        }

        if (snapshot.Session?.Pacing is { } pacing)
        {
            line($"session: {english.Rates(pacing)}, {english.Evenness(pacing)}");
        }

        section("Sensors");
        line($"frames: {snapshot.Sensors.Frames.State}, {english.Describe(snapshot.Sensors.Frames)}");
        line($"libraries: {snapshot.Sensors.Modules.State}, {english.Describe(snapshot.Sensors.Modules)} Events: {modules.EventsSeen}");
        line($"G-SYNC: {snapshot.Sensors.Vrr.State}, {english.Describe(snapshot.Sensors.Vrr)}");
        line($"cost: {snapshot.Sensors.CpuPercent:0.00}% CPU");

        section("Overlays");
        foreach (var overlay in snapshot.Overlays)
        {
            line($"{overlay.Key}: {overlay.Name}, {english.Describe(overlay.Evidence)}{(overlay.IsMinor ? " (minor)" : "")}{(overlay.IsAccepted ? " (accepted)" : "")}");
        }

        section("Settings");
        foreach (var guard in snapshot.Guards)
        {
            line($"{guard.Id}: {guard.Reading}{(guard.IsWatched ? " (watched)" : "")}");
        }

        foreach (var fact in snapshot.Facts)
        {
            line($"{fact.Id}: {english.FactValue(fact)}");
        }
    }

    private static string Describe(ScreenRect bounds) => $"{bounds.Width}x{bounds.Height} at {bounds.Left},{bounds.Top}";
}
