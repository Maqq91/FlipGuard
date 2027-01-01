namespace FlipGuard.Core.Presentation;

/// <summary>
/// The one PresentMon build FlipGuard is allowed to start. The hash is the SHA-256 digest GitHub publishes for the
/// release asset; anything else is refused, because the binary runs with the same rights as FlipGuard.
/// </summary>
public sealed record PresentMonRelease(string Version, string FileName, Uri DownloadUri, string Sha256, long SizeInBytes)
{
    public static PresentMonRelease Pinned { get; } = new(
        "2.6.1",
        "PresentMon-2.6.1-x64.exe",
        new Uri("https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/PresentMon-2.6.1-x64.exe"),
        "809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a",
        980_320);

    public const string SessionName = "FlipGuard";

    /// <summary>
    /// GPU and input tracking stay off: they are the most frequent ETW events and FlipGuard does not use them.
    /// DWM is excluded because its own presents say nothing about the game.
    /// </summary>
    public static IReadOnlyList<string> CaptureArguments { get; } =
    [
        "--output_stdout",
        "--session_name", SessionName,
        "--stop_existing_session",
        "--no_track_gpu",
        "--no_track_input",
        "--write_display_metadata",
        "--exclude", "dwm.exe",
    ];

    public static IReadOnlyList<string> StopArguments { get; } =
        ["--terminate_existing_session", "--session_name", SessionName];
}
