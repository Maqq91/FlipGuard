using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Xml.Linq;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Presentation;
using FlipGuard.Windows.Capture;
using FlipGuard.Windows.Desktop;
using FlipGuard.Windows.Nvidia;
using FlipGuard.Windows.Platform;

namespace FlipGuard.Tests;

/// <summary>Runs the real process handling against a stand-in for PresentMon.</summary>
public sealed class PresentMonCaptureTests
{
    private static readonly string FakeFile = OperatingSystem.IsWindows() ? "FakePresentMon.exe" : "FakePresentMon";

    private static PresentMonRelease FakeRelease()
    {
        string path = Path.Combine(AppContext.BaseDirectory, FakeFile);
        return new PresentMonRelease(
            "test", FakeFile, new Uri("https://example.invalid/"), Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))), new FileInfo(path).Length);
    }

    private static (PresentMonCapture Capture, PresentTelemetry Telemetry) Create(
        string session, string scenario, PresentMonRelease? release = null, FrameRecording? recording = null)
    {
        Environment.SetEnvironmentVariable("FAKE_PRESENTMON", scenario);
        var telemetry = new PresentTelemetry(TimeProvider.System);
        var capture = new PresentMonCapture(
            new PresentMonBinary(AppContext.BaseDirectory, release ?? FakeRelease()),
            telemetry,
            recording ?? new FrameRecording(TimeProvider.System, Path.GetTempPath()),
            ["--output_stdout", "--session_name", session],
            ["--terminate_existing_session", "--session_name", session]);
        return (capture, telemetry);
    }

    private static async Task<bool> Eventually(Func<bool> condition, double seconds = 15)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        return condition();
    }

    [Fact]
    public async Task Frames_flow_and_the_session_ends_cleanly()
    {
        var (capture, telemetry) = Create("clean", "clean");
        capture.Start();
        capture.Start();
        Assert.True(await Eventually(() => capture.Status.State == SensorState.Running && telemetry.Snapshot(TimeSpan.FromSeconds(2)).Count > 0));

        var view = Assert.Single(telemetry.Snapshot(TimeSpan.FromSeconds(2)));
        Assert.Equal(PresentMode.HardwareIndependentFlip, view.Mode);
        Assert.Equal(250, view.Fps, 0.5);
        Assert.Contains(capture.RecentOutput, line => line.StartsWith("Application,", StringComparison.Ordinal));

        Assert.True(capture.ProcessorTime > TimeSpan.Zero);
        capture.Dispose();
        Assert.Equal(SensorState.Off, capture.Status.State);
        Assert.True(File.Exists(Path.Combine(Path.GetTempPath(), "fake-presentmon-clean.stop")), "The ETW session has to be ended by PresentMon itself.");
    }

    [Fact]
    public async Task Recording_gets_the_lines_of_the_game_as_they_are()
    {
        string folder = Directory.CreateTempSubdirectory("flipguard-lines").FullName;
        using var recording = new FrameRecording(TimeProvider.System, folder);
        var (capture, telemetry) = Create("recording", "clean", recording: recording);
        recording.Request(TimeSpan.FromMinutes(1));
        capture.Start();
        Assert.True(await Eventually(() => telemetry.Snapshot(TimeSpan.FromSeconds(2)).Count > 0
            && recording.Update(4242, "cs2", isMeasured: true, new FrameStats()).Phase == RecordingPhase.Running));
        Assert.True(await Eventually(() => recording.Update(4242, "cs2", true, new FrameStats()).Frames > 100));
        recording.Cancel();
        capture.Dispose();

        string[] lines = File.ReadAllLines(recording.Progress.Path!);
        Assert.StartsWith("Application,ProcessID,", lines[0], StringComparison.Ordinal);
        Assert.All(lines[1..], line => Assert.StartsWith("cs2.exe,4242,0x1F00A2B0,DXGI,", line, StringComparison.Ordinal));
        Assert.Equal(recording.Progress.Frames, lines.Length - 1);
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public async Task Missing_rights_are_explained()
    {
        var (capture, _) = Create("denied", "denied");
        using (capture)
        {
            capture.Start();
            Assert.True(await Eventually(() => capture.Status.State == SensorState.Failed));
            Assert.Equal(SensorNote.NeedsAdministrator, capture.Status.Note);
        }
    }

    [Fact]
    public async Task Crash_is_reported_with_its_exit_code()
    {
        var (capture, _) = Create("crash", "crash");
        using (capture)
        {
            capture.Start();
            Assert.True(await Eventually(() => capture.Status.State == SensorState.Failed));
            Assert.Equal(SensorStatus.Failed(SensorNote.ToolStopped, "PresentMon, exit code 3. error: something broke"), capture.Status);
        }
    }

    [Fact]
    public async Task Unknown_output_format_is_a_failure_not_a_silence()
    {
        var (capture, telemetry) = Create("format", "format");
        using (capture)
        {
            capture.Start();
            Assert.True(await Eventually(() => capture.Status.State == SensorState.Failed));
            Assert.Contains("without the required columns", capture.Status.Detail, StringComparison.Ordinal);
            Assert.Null(telemetry.SinceLastSample);
        }
    }

    [Fact]
    public async Task Tampered_binary_is_never_started()
    {
        var (capture, telemetry) = Create("tampered", "clean", FakeRelease() with { Sha256 = new string('0', 64) });
        using (capture)
        {
            capture.Start();
            Assert.True(await Eventually(() => capture.Status.State == SensorState.Failed));
            Assert.Equal(SensorNote.ToolModified, capture.Status.Note);
            Assert.Null(telemetry.SinceLastSample);
        }
    }

    [Fact]
    public async Task Missing_binary_tells_where_to_get_it()
    {
        var (capture, _) = Create("missing", "clean", FakeRelease() with { FileName = "NotThere.exe" });
        using (capture)
        {
            capture.Start();
            Assert.True(await Eventually(() => capture.Status.State == SensorState.Failed));
            Assert.Equal(SensorStatus.Failed(SensorNote.ToolMissing, "PresentMon test"), capture.Status);
        }
    }
}

public sealed class PresentMonBinaryTests : IDisposable
{
    private static readonly byte[] Payload = [.. Enumerable.Range(0, 200_000).Select(i => (byte)(i * 31))];

    private readonly string _folder = Directory.CreateTempSubdirectory("flipguard-binary").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private PresentMonBinary Binary(string? hash = null, long? size = null) => new(_folder, new PresentMonRelease(
        "1", "tool.exe", new Uri("https://example.invalid/tool.exe"), hash ?? Convert.ToHexStringLower(SHA256.HashData(Payload)), size ?? Payload.Length));

    /// <summary>The release brings PresentMon along, and the build file has to name the same program as the code.</summary>
    [Fact]
    public void Bundled_PresentMon_is_the_pinned_release()
    {
        var targets = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "PresentMon.targets"));
        string Value(string name) => Assert.Single(targets.Descendants(name)).Value;
        Assert.Equal(PresentMonRelease.Pinned.Version, Value("PresentMonVersion"));
        Assert.Equal(PresentMonRelease.Pinned.Sha256, Value("PresentMonSha256"));
    }

    [Fact]
    public async Task Downloads_and_verifies()
    {
        var binary = Binary();
        using var client = new HttpClient(new StaticHandler(Payload));
        await binary.DownloadAsync(client, TestContext.Current.CancellationToken);

        Assert.True(binary.Exists);
        using var opened = binary.TryOpenVerified();
        Assert.Equal(Payload.Length, opened?.Length);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Rejects_anything_else_and_leaves_nothing_behind(bool wrongHash, bool wrongSize)
    {
        var binary = Binary(wrongHash ? new string('a', 64) : null, wrongSize ? Payload.Length - 1 : null);
        using var client = new HttpClient(new StaticHandler(Payload));
        await Assert.ThrowsAsync<InvalidDataException>(() => binary.DownloadAsync(client, TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void Refuses_a_modified_file()
    {
        var binary = Binary();
        byte[] modified = [.. Payload];
        modified[1000] ^= 1;
        File.WriteAllBytes(binary.FilePath, modified);
        Assert.Null(binary.TryOpenVerified());
    }

    [Fact]
    public void Pinned_release_is_well_formed()
    {
        var release = PresentMonRelease.Pinned;
        Assert.Equal(64, release.Sha256.Length);
        Assert.True(release.Sha256.All(char.IsAsciiHexDigitLower));
        Assert.Equal("github.com", release.DownloadUri.Host);
        Assert.EndsWith(release.FileName, release.DownloadUri.AbsolutePath, StringComparison.Ordinal);
    }

    private sealed class StaticHandler(byte[] payload) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(payload) });
    }
}

public sealed class PlatformTests
{
    [Fact]
    public void Autostart_task_is_valid_and_never_times_out()
    {
        var task = XDocument.Parse(Autostart.BuildTask(@"C:\Program Files\FlipGuard & Co\FlipGuard.exe", "S-1-5-21-1", @"PC\anna").Replace("UTF-16", "UTF-8", StringComparison.Ordinal));
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        string Value(string name) => task.Descendants(ns + name).First().Value;

        Assert.Equal(@"C:\Program Files\FlipGuard & Co\FlipGuard.exe", Value("Command"));
        Assert.Equal("--minimized", Value("Arguments"));
        Assert.Equal("PT0S", Value("ExecutionTimeLimit"));
        Assert.Equal("HighestAvailable", Value("RunLevel"));
        Assert.Equal([@"PC\anna", "S-1-5-21-1"], task.Descendants(ns + "UserId").Select(user => user.Value));
    }

    [Fact]
    public void Install_copies_only_its_own_files()
    {
        string from = Directory.CreateTempSubdirectory("flipguard-from").FullName, to = Path.Combine(from, "installed");
        File.WriteAllText(Path.Combine(from, "FlipGuard.exe"), "app");
        File.WriteAllText(Path.Combine(from, "private-photo.jpg"), "not ours");
        Autostart.Copy(from, to, ["FlipGuard.exe", "missing.dll"]);
        Assert.Equal(["FlipGuard.exe"], Directory.GetFiles(to).Select(Path.GetFileName));
        Directory.Delete(from, recursive: true);
    }

    [Fact]
    public void Only_a_newer_version_replaces_the_installed_copy()
    {
        string app = typeof(AlertSounds).Assembly.Location, other = typeof(FactAttribute).Assembly.Location;
        Assert.False(Autostart.IsNewer(app, than: app));
        Assert.False(Autostart.IsNewer(app, than: Path.Combine(Path.GetTempPath(), "not-installed.exe")));
        Assert.True(Autostart.IsNewer(other, than: app) ^ Autostart.IsNewer(app, than: other));
    }

    [Fact]
    public void Star_folder_expands_to_every_profile()
    {
        string root = Directory.CreateTempSubdirectory("flipguard-star").FullName;
        foreach (string profile in new[] { "anna", "tom" })
        {
            Directory.CreateDirectory(Path.Combine(root, "Users", profile));
            File.WriteAllText(Path.Combine(root, "Users", profile, "prefs"), profile);
        }

        var probe = new WindowsSystemProbe();
        Assert.Equal(["anna", "tom"], probe.ReadTextFiles(Path.Combine(root, "Users", "*", "prefs")).Order());
        Assert.Empty(probe.ReadTextFiles(Path.Combine(root, "Nobody", "*", "prefs")));
        Assert.Empty(probe.ReadTextFiles(Path.Combine(root, "missing.txt")));
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void NVAPI_structure_matches_the_SDK_header() =>
        // MAKE_NVAPI_VERSION(NV_GET_VRR_INFO_V1, 1): six 32-bit fields, version 1.
        Assert.Equal(0x0001_0018u, NvApiVrrProbe.VrrInfo.Version1);

    [Fact]
    public void Alert_wave_is_a_valid_quiet_WAV()
    {
        byte[] wave = AlertSounds.BuildWave(440, 660);
        Assert.Equal("RIFF"u8.ToArray(), wave[..4]);
        Assert.Equal(wave.Length - 8, BitConverter.ToInt32(wave, 4));
        Assert.Equal(wave.Length - 44, BitConverter.ToInt32(wave, 40));
        short peak = Enumerable.Range(0, (wave.Length - 44) / 2).Select(i => Math.Abs(BitConverter.ToInt16(wave, 44 + (i * 2)))).Max();
        Assert.InRange(peak, 5_000, 8_000);
        Assert.Equal(0, BitConverter.ToInt16(wave, 44));
    }
}
