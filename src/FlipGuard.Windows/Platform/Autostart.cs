using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;
using FlipGuard.Core.Presentation;

namespace FlipGuard.Windows.Platform;

/// <summary>
/// Starts FlipGuard at logon through a scheduled task with administrator rights, so no UAC prompt appears. The task runs
/// a copy in Program Files: a program that starts elevated must not live where ordinary programs can replace it.
/// </summary>
public static class Autostart
{
    public const string TaskName = "FlipGuard";

    public static string InstallFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "FlipGuard");

    public static bool IsInstalled => RunTaskScheduler("/Query", "/TN", TaskName).ExitCode == 0;

    public static bool RunsFromInstallFolder =>
        Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory).Equals(InstallFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Everything that belongs to FlipGuard, relative to the program folder. An explicit list, because the archive may
    /// have been unpacked straight into Downloads, next to files that have no business in Program Files.
    /// </summary>
    private static readonly string[] OwnFiles =
    [
        "libSkiaSharp.dll", "libHarfBuzzSharp.dll", "LICENSE", "THIRD-PARTY-NOTICES.md",
        Path.Combine("tools", PresentMonRelease.Pinned.FileName),
        Path.Combine("tools", "PresentMon-LICENSE.txt"),
    ];

    /// <summary>Copies the program and registers the task.</summary>
    /// <exception cref="InvalidOperationException">Task Scheduler rejected the task.</exception>
    public static void Install()
    {
        if (!RunsFromInstallFolder)
        {
            CopyProgram();
        }

        using var user = WindowsIdentity.GetCurrent();
        string program = Path.Combine(InstallFolder, Path.GetFileName(Environment.ProcessPath!));
        string definition = Path.Combine(InstallFolder, "autostart.xml");
        File.WriteAllText(definition, BuildTask(program, user.User!.Value, user.Name), Encoding.Unicode);
        try
        {
            var (exitCode, output) = RunTaskScheduler("/Create", "/TN", TaskName, "/XML", definition, "/F");
            if (exitCode != 0)
            {
                throw new InvalidOperationException("Task Scheduler: " + output.Trim());
            }
        }
        finally
        {
            File.Delete(definition);
        }
    }

    /// <summary>
    /// A newer version started from another folder replaces the copy that starts with Windows. Without this the old one
    /// would be back after the next logon. Returns true when the copy was replaced.
    /// </summary>
    public static bool UpdateCopy()
    {
        string installed = Path.Combine(InstallFolder, Path.GetFileName(Environment.ProcessPath!));
        if (RunsFromInstallFolder || !IsNewer(Environment.ProcessPath!, installed) || !IsInstalled)
        {
            return false;
        }

        CopyProgram();
        return true;
    }

    /// <summary>Compares the file versions. False when the second file does not exist.</summary>
    internal static bool IsNewer(string program, string than) => File.Exists(than) && VersionOf(program) > VersionOf(than);

    public static void Remove() => RunTaskScheduler("/Delete", "/TN", TaskName, "/F");

    /// <summary>Task definition. The execution time limit is off, because its default of three days would end the app.</summary>
    internal static string BuildTask(string program, string userSid, string userName) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo>
            <Description>FlipGuard watches how the frames of a game reach the screen.</Description>
          </RegistrationInfo>
          <Triggers>
            <LogonTrigger>
              <Enabled>true</Enabled>
              <UserId>{SecurityElement.Escape(userName)}</UserId>
              <Delay>PT10S</Delay>
            </LogonTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author">
              <UserId>{SecurityElement.Escape(userSid)}</UserId>
              <LogonType>InteractiveToken</LogonType>
              <RunLevel>HighestAvailable</RunLevel>
            </Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <AllowHardTerminate>true</AllowHardTerminate>
            <StartWhenAvailable>true</StartWhenAvailable>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
            <Priority>7</Priority>
            <Enabled>true</Enabled>
          </Settings>
          <Actions Context="Author">
            <Exec>
              <Command>{SecurityElement.Escape(program)}</Command>
              <Arguments>--minimized</Arguments>
            </Exec>
          </Actions>
        </Task>
        """;

    private static void CopyProgram() =>
        Copy(AppContext.BaseDirectory, InstallFolder, [Path.GetFileName(Environment.ProcessPath!), .. OwnFiles]);

    private static Version VersionOf(string program)
    {
        var info = FileVersionInfo.GetVersionInfo(program);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
    }

    internal static void Copy(string from, string to, IEnumerable<string> files)
    {
        foreach (string file in files)
        {
            string source = Path.Combine(from, file);
            if (File.Exists(source))
            {
                string target = Path.Combine(to, file);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target, overwrite: true);
            }
        }
    }

    private static (int ExitCode, string Output) RunTaskScheduler(params string[] arguments)
    {
        // Full path: an elevated program must not search the current folder for its tools.
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("Windows did not start schtasks.exe.");
        var output = process.StandardOutput.ReadToEndAsync();
        string errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, errors + output.Result);
    }
}
