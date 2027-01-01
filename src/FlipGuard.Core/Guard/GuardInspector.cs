using FlipGuard.Core.Diagnosis;

namespace FlipGuard.Core.Guard;

/// <summary>Reads settings of other programs that cost something while gaming, and the Windows switches that shape the presentation mode.</summary>
public sealed class GuardInspector(ISystemProbe probe)
{
    public const string NvidiaOverlay = "nvidia-overlay";
    public const string Chrome = "chrome-gpu";
    public const string Edge = "edge-gpu";
    public const string Brave = "brave-gpu";
    public const string Spotify = "spotify-gpu";
    public const string Discord = "discord-gpu";
    public const string Steam = "steam-gpu";
    public const string GameDvr = "game-dvr";

    /// <summary>Where Chromium browsers look for policies, by setting id. Also shown to the user as the permanent way out.</summary>
    public static IReadOnlyDictionary<string, string> PolicyKeys { get; } = new Dictionary<string, string>
    {
        [Chrome] = @"SOFTWARE\Policies\Google\Chrome",
        [Edge] = @"SOFTWARE\Policies\Microsoft\Edge",
        [Brave] = @"SOFTWARE\Policies\BraveSoftware\Brave",
    };

    private const string DirectXKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
    private const string DirectXValue = "DirectXUserGlobalSettings";
    private const string GraphicsDriversKey = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string DwmKey = @"SOFTWARE\Microsoft\Windows\Dwm";

    private static readonly string[] NvidiaOverlayProcesses = ["NVIDIA Overlay", "NVIDIA Share", "nvsphelper64"];

    public IReadOnlyList<GuardResult> Inspect(IReadOnlySet<string> watched)
    {
        ArgumentNullException.ThrowIfNull(watched);
        (string Id, GuardReading Reading)[] readings =
        [
            (NvidiaOverlay, NvidiaOverlayProcesses.Any(probe.IsProcessRunning) ? GuardReading.ProcessRuns : GuardReading.Off),
            (Chrome, Chromium(Chrome, @"%LOCALAPPDATA%\Google\Chrome\User Data\Local State")),
            (Edge, Chromium(Edge, @"%LOCALAPPDATA%\Microsoft\Edge\User Data\Local State")),
            (Brave, Chromium(Brave, @"%LOCALAPPDATA%\BraveSoftware\Brave-Browser\User Data\Local State")),
            (Spotify, FromFiles(
                SettingReaders.SpotifyHardwareAcceleration,
                @"%APPDATA%\Spotify\prefs",
                @"%APPDATA%\Spotify\Users\*\prefs",
                @"%LOCALAPPDATA%\Packages\SpotifyAB.SpotifyMusic_zpdnekdrzrea0\LocalState\Spotify\prefs")),
            (Discord, FromFiles(SettingReaders.DiscordHardwareAcceleration, @"%APPDATA%\discord\settings.json")),
            (Steam, SteamWebViews()),
            (GameDvr, Dword(RegistryRoot.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "HistoricalCaptureEnabled") == 1
                ? GuardReading.On
                : GuardReading.Off),
        ];
        return [.. readings.Select(entry => new GuardResult(entry.Id, entry.Reading, watched.Contains(entry.Id)))];
    }

    public SystemSwitches ReadSwitches() => new(IsMultiplaneOverlayDisabled(), ReadDirectXSwitch("SwapEffectUpgradeEnable"));

    public IReadOnlyList<SystemFact> ReadFacts() =>
    [
        new(SystemFactId.MultiplaneOverlay, !IsMultiplaneOverlayDisabled()),
        new(SystemFactId.WindowedGameOptimizations, ReadDirectXSwitch("SwapEffectUpgradeEnable")),
        new(SystemFactId.VariableRefreshRate, ReadDirectXSwitch("VRROptimizeEnable")),
        new(SystemFactId.GpuScheduling, Dword(RegistryRoot.LocalMachine, GraphicsDriversKey, "HwSchMode") switch
        {
            2 => true,
            1 => false,
            _ => null,
        }),
    ];

    private GuardReading Chromium(string id, string localStatePath)
    {
        int? policy = Dword(RegistryRoot.LocalMachine, PolicyKeys[id], "HardwareAccelerationModeEnabled")
            ?? Dword(RegistryRoot.CurrentUser, PolicyKeys[id], "HardwareAccelerationModeEnabled");
        return policy switch
        {
            null => FromFiles(SettingReaders.ChromiumHardwareAcceleration, localStatePath),
            0 => GuardReading.OffByPolicy,
            _ => GuardReading.OnByPolicy,
        };
    }

    private GuardReading SteamWebViews()
    {
        var values = probe.ReadRegistryValues(RegistryRoot.CurrentUser, @"Software\Valve\Steam");
        if (values.Count == 0)
        {
            return GuardReading.AppNotFound;
        }

        // Steam renames the value with every generation (GPUAccelWebViewsV2, V3); the newest one counts.
        object? newest = values
            .Where(pair => pair.Key.StartsWith("GPUAccelWebViews", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
            .Select(pair => pair.Value)
            .FirstOrDefault();
        return newest is 0 ? GuardReading.Off : GuardReading.On;
    }

    private GuardReading FromFiles(Func<string, bool?> read, params string[] paths)
    {
        var contents = paths.SelectMany(probe.ReadTextFiles).ToList();
        return contents.Count == 0
            ? GuardReading.AppNotFound
            : contents.Select(read).FirstOrDefault(value => value is not null) switch
            {
                true => GuardReading.On,
                false => GuardReading.Off,
                null => GuardReading.SwitchNotFound,
            };
    }

    private bool IsMultiplaneOverlayDisabled() =>
        Dword(RegistryRoot.LocalMachine, DwmKey, "OverlayTestMode") == 5
        || Dword(RegistryRoot.LocalMachine, GraphicsDriversKey, "DisableOverlays") == 1;

    private bool? ReadDirectXSwitch(string name) =>
        SettingReaders.DirectXSwitch(probe.ReadRegistryValue(RegistryRoot.CurrentUser, DirectXKey, DirectXValue) as string, name);

    private int? Dword(RegistryRoot root, string key, string name) => probe.ReadRegistryValue(root, key, name) as int?;
}
