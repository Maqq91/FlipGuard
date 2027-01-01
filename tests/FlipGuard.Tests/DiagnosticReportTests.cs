using FlipGuard.App;
using FlipGuard.Core.Desktop;
using FlipGuard.Core.Overlays;

namespace FlipGuard.Tests;

public sealed class DiagnosticReportTests
{
    [Fact]
    public void Keeps_private_details_out_of_a_public_bug_report()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var browser = Make.Window(10, "chrome.exe", title: "My bank - Google Chrome");
        var widget = Make.Window(11, "widget.exe", title: "Stats") with { IsTopmost = true };

        string report = DiagnosticReport.Build(
            null, Make.Desktop([widget, browser]), [$"cannot open {Path.Combine(home, "AppData", "file")}"], new ModuleTracker(), logPath: "");

        Assert.Contains("chrome.exe", report, StringComparison.Ordinal);
        Assert.DoesNotContain("My bank", report, StringComparison.Ordinal);
        Assert.Contains("widget.exe [] \"Stats\" 2560x1440", report, StringComparison.Ordinal);
        Assert.Contains("cannot open %USERPROFILE%", report, StringComparison.Ordinal);
        Assert.DoesNotContain(home, report, StringComparison.OrdinalIgnoreCase);
    }
}
