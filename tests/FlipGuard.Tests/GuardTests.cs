using FlipGuard.Core.Guard;

namespace FlipGuard.Tests;

public sealed class GuardInspectorTests
{
    private const string ChromeState = @"%LOCALAPPDATA%\Google\Chrome\User Data\Local State";
    private const string ChromePolicy = @"SOFTWARE\Policies\Google\Chrome";
    private const string DirectXKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    private readonly FakeProbe _probe = new();
    private readonly HashSet<string> _watched = [GuardInspector.NvidiaOverlay, GuardInspector.Chrome, GuardInspector.Spotify];

    private GuardResult Result(string id) => new GuardInspector(_probe).Inspect(_watched).Single(result => result.Id == id);

    [Theory]
    [InlineData("""{"hardware_acceleration_mode":{"enabled":false},"hardware_acceleration_mode_previous":false}""", GuardStatus.Good)]
    [InlineData("""{"hardware_acceleration_mode":{"enabled":true}}""", GuardStatus.Bad)]
    [InlineData("""{"hardware_acceleration_mode_previous":true}""", GuardStatus.Bad)]
    [InlineData("{ broken", GuardStatus.Unknown)]
    public void Chrome_switch_comes_from_Local_State(string json, GuardStatus expected)
    {
        _probe.Files[ChromeState] = json;
        Assert.Equal(expected, Result(GuardInspector.Chrome).Status);
    }

    [Fact]
    public void Chrome_policy_wins_over_the_file()
    {
        _probe.Files[ChromeState] = """{"hardware_acceleration_mode":{"enabled":true}}""";
        _probe.Registry[(RegistryRoot.CurrentUser, ChromePolicy, "HardwareAccelerationModeEnabled")] = 0;
        var result = Result(GuardInspector.Chrome);
        Assert.Equal(GuardReading.OffByPolicy, result.Reading);
        Assert.False(result.HasDrifted);
    }

    [Theory]
    [InlineData("app.window.position.saved=true\nui.hardware_acceleration=false\n", GuardStatus.Good)]
    [InlineData("ui.hardware_acceleration=true\r\n", GuardStatus.Bad)]
    [InlineData("autologin.username=\"x\"\n", GuardStatus.Unknown)]
    public void Spotify_switch_comes_from_prefs(string prefs, GuardStatus expected)
    {
        _probe.Files[@"%APPDATA%\Spotify\prefs"] = prefs;
        Assert.Equal(expected, Result(GuardInspector.Spotify).Status);
    }

    [Theory]
    [InlineData("""{"enableHardwareAcceleration":false}""", GuardStatus.Good)]
    [InlineData("""{"HARDWARE_ACCELERATION":true}""", GuardStatus.Bad)]
    [InlineData("""{"MINIMIZE_TO_TRAY":true}""", GuardStatus.Unknown)]
    public void Discord_switch_comes_from_settings_json(string json, GuardStatus expected)
    {
        _probe.Files[@"%APPDATA%\discord\settings.json"] = json;
        Assert.Equal(expected, Result(GuardInspector.Discord).Status);
    }

    [Fact]
    public void Spotify_switch_may_live_in_the_profile_of_a_user()
    {
        _probe.Files[@"%APPDATA%\Spotify\prefs"] = "app.window.position.saved=true\n";
        _probe.Files[@"%APPDATA%\Spotify\Users\*\prefs"] = "ui.hardware_acceleration=true\n";
        Assert.True(Result(GuardInspector.Spotify).HasDrifted);
    }

    [Fact]
    public void Steam_uses_the_newest_generation_of_the_switch()
    {
        _probe.Registry[(RegistryRoot.CurrentUser, @"Software\Valve\Steam", "GPUAccelWebViewsV2")] = 1;
        _probe.Registry[(RegistryRoot.CurrentUser, @"Software\Valve\Steam", "GPUAccelWebViewsV3")] = 0;
        Assert.Equal(GuardStatus.Good, Result(GuardInspector.Steam).Status);
    }

    [Fact]
    public void Missing_programs_are_absent_and_never_drift()
    {
        var results = new GuardInspector(_probe).Inspect(_watched);
        Assert.Equal(GuardStatus.Absent, results.Single(result => result.Id == GuardInspector.Chrome).Status);
        Assert.DoesNotContain(results, result => result.HasDrifted);
    }

    [Fact]
    public void Running_overlay_process_is_a_drift()
    {
        _probe.Processes.Add("NVIDIA Overlay");
        Assert.True(Result(GuardInspector.NvidiaOverlay).HasDrifted);
    }

    [Fact]
    public void Unwatched_setting_does_not_drift()
    {
        _watched.Clear();
        _probe.Processes.Add("NVIDIA Overlay");
        Assert.False(Result(GuardInspector.NvidiaOverlay).HasDrifted);
    }

    [Theory]
    [InlineData("SwapEffectUpgradeEnable=1;VRROptimizeEnable=0;", true)]
    [InlineData("AutoHDREnable=1;SwapEffectUpgradeEnable=0;", false)]
    [InlineData("VRROptimizeEnable=1;", null)]
    public void Windowed_optimizations_come_from_DirectX_settings(string value, bool? expected)
    {
        _probe.Registry[(RegistryRoot.CurrentUser, DirectXKey, "DirectXUserGlobalSettings")] = value;
        Assert.Equal(expected, new GuardInspector(_probe).ReadSwitches().WindowedGameOptimizations);
    }

    [Theory]
    [InlineData(@"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 5, true)]
    [InlineData(@"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode", 0, false)]
    [InlineData(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "DisableOverlays", 1, true)]
    public void MPO_switch_is_read_from_both_places(string key, string name, int value, bool disabled)
    {
        _probe.Registry[(RegistryRoot.LocalMachine, key, name)] = value;
        Assert.Equal(disabled, new GuardInspector(_probe).ReadSwitches().MultiplaneOverlayDisabled);
        Assert.Contains(new SystemFact(SystemFactId.MultiplaneOverlay, !disabled), new GuardInspector(_probe).ReadFacts());
    }
}
