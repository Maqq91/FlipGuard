using System.Collections.Frozen;
using FlipGuard.Core.Desktop;

namespace FlipGuard.Core.Overlays;

/// <param name="PathContains">Extra condition for file names that are too generic on their own.</param>
public sealed record LibraryPattern(string FileName, string? PathContains = null);

/// <param name="IsActiveWhenRunning">
/// The process exists only while the overlay is on. Not true for programs such as Discord, which run without theirs.
/// </param>
/// <param name="IsMinor">Loaded into games even when its overlay is off, or not an overlay at all.</param>
public sealed record OverlayProduct(
    string Id,
    string Name,
    IReadOnlyList<string> Processes,
    IReadOnlyList<LibraryPattern> Libraries,
    IReadOnlyList<string> WindowClasses,
    bool IsMinor,
    bool IsActiveWhenRunning);

/// <summary>
/// Known overlays and programs that draw through the GPU. Unknown windows and hooks are still reported, just without
/// tailored advice. The advice for each id lives with the other sentences in the app.
/// </summary>
public static class OverlayCatalog
{
    public static IReadOnlyList<OverlayProduct> Products { get; } =
    [
        // Graphics cards
        Define("nvidia-overlay", "NVIDIA Overlay",
            processes: ["NVIDIA Overlay", "NVIDIA Share", "nvsphelper64"],
            libraries: ["nvspcap64.dll", "nvspcap.dll"],
            classes: ["CEF-OSC-WIDGET"],
            isActiveWhenRunning: true),
        Define("nvidia-filters", "NVIDIA Game Filters", libraries: ["NvCamera64.dll", "NvCamera32.dll"]),
        Define("amd-software", "AMD Software", processes: ["RadeonSoftware"], libraries: ["amdihk64.dll", "amdihk32.dll"], isMinor: true),

        // Stores and launchers
        Define("steam", "Steam Overlay",
            processes: ["gameoverlayui", "gameoverlayui64"],
            libraries: ["GameOverlayRenderer64.dll", "GameOverlayRenderer.dll", "SteamOverlayVulkanLayer64.dll", "SteamOverlayVulkanLayer.dll"],
            isActiveWhenRunning: true),
        Define("epic", "Epic Games Overlay",
            processes: ["EOSOverlayRenderer-Win64-Shipping"],
            libraries: ["EOSOVH-Win64-Shipping.dll", "EOSOVH-Win32-Shipping.dll"],
            isActiveWhenRunning: true),
        Define("ubisoft", "Ubisoft Connect Overlay", patterns: [new("overlay64.dll", "Ubisoft"), new("overlay.dll", "Ubisoft")]),
        Define("ea", "EA App Overlay", processes: ["IGOProxy64"], libraries: ["IGO64.dll", "IGO32.dll"], isActiveWhenRunning: true),

        // Chat, recording and tuning
        Define("discord", "Discord", processes: ["Discord", "DiscordPTB", "DiscordCanary"], libraries: ["DiscordHook64.dll", "DiscordHook.dll"]),
        Define("xbox-game-bar", "Xbox Game Bar", processes: ["GameBar", "GameBarFTServer", "GameBarPresenceWriter", "XboxGameBarWidgets"]),
        Define("rtss", "RivaTuner Statistics Server",
            processes: ["RTSS", "RTSSHooksLoader64"],
            libraries: ["RTSSHooks64.dll", "RTSSHooks.dll", "RTSSVkLayer64.dll", "RTSSVkLayer32.dll"],
            isActiveWhenRunning: true),
        Define("obs", "OBS", processes: ["obs64"], libraries: ["graphics-hook64.dll", "graphics-hook32.dll"]),
        Define("overwolf", "Overwolf",
            processes: ["Overwolf", "OverwolfBrowser", "OverwolfHelper64"],
            libraries: ["OWClient.dll", "OWExplorer.dll", "OWUtils.dll"],
            isActiveWhenRunning: true),
        Define("medal", "Medal", processes: ["Medal", "MedalEncoder"], libraries: ["medal-hook64.dll"], isActiveWhenRunning: true),
        Define("nahimic", "Nahimic", processes: ["NahimicSvc64", "nahimicNotifSys"], libraries: ["NahimicOSD.dll"]),
        Define("capframex", "CapFrameX", processes: ["CapFrameX"]),
        Define("frameview", "NVIDIA FrameView", processes: ["FrameView_x64", "FrameView"]),
        Define("presentmon-app", "Intel PresentMon", processes: ["PresentMon"]),

        // Mods and upscalers
        Define("reshade", "ReShade", libraries: ["ReShade64.dll", "ReShade32.dll"]),
        Define("special-k", "Special K", processes: ["SKIF"], libraries: ["SpecialK64.dll", "SpecialK32.dll"]),
        Define("csp", "Custom Shaders Patch", patterns: [new("dwrite.dll", "assettocorsa")], isMinor: true),
        Define("lossless-scaling", "Lossless Scaling", processes: ["LosslessScaling"], isActiveWhenRunning: true),

        // Sim racing
        Define("simhub", "SimHub", processes: ["SimHubWPF"]),
        Define("racelab", "RaceLab", processes: ["RacelabApps", "Racelab"]),
        Define("tinypedal", "TinyPedal", processes: ["tinypedal"]),

        // Programs that draw through the GPU next to the game
        Define("chrome", "Chrome", processes: ["chrome"]),
        Define("edge", "Edge", processes: ["msedge"]),
        Define("brave", "Brave", processes: ["brave"]),
        Define("firefox", "Firefox", processes: ["firefox"]),
        Define("spotify", "Spotify", processes: ["Spotify"]),
        Define("steam-client", "Steam client", processes: ["steamwebhelper", "steam"]),
        Define("league-client", "League of Legends client", processes: ["LeagueClientUxRender", "LeagueClientUx"]),
        Define("teams", "Teams", processes: ["ms-teams", "Teams"]),
        Define("nvidia-app", "NVIDIA App", processes: ["NVIDIA App"]),
        Define("wallpaper-engine", "Wallpaper Engine", processes: ["wallpaper32", "wallpaper64"]),
        Define("webview", "WebView2", processes: ["msedgewebview2"]),
    ];

    private static readonly HashSet<string> ShellProcesses = ProcessNames.ToSet(
    [
        "explorer", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "TextInputHost", "LockApp",
        "ShellHost", "Widgets", "WidgetBoard", "ctfmon",
    ]);

    /// <summary>Graphics libraries ship with Windows. A copy loaded from anywhere else is a proxy that hooks the game.</summary>
    private static readonly HashSet<string> SystemGraphicsLibraries =
        new(["dxgi.dll", "d3d9.dll", "d3d10.dll", "d3d11.dll", "d3d12.dll", "opengl32.dll"], StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, (OverlayProduct Product, string? PathContains)[]> ProductsByLibrary =
        Products
            .SelectMany(product => product.Libraries.Select(library => (library.FileName, Product: product, library.PathContains)))
            .GroupBy(entry => entry.FileName, StringComparer.OrdinalIgnoreCase)
            .ToFrozenDictionary(
                group => group.Key,
                group => group.Select(entry => (entry.Product, entry.PathContains)).ToArray(),
                StringComparer.OrdinalIgnoreCase);

    public static OverlayProduct? FindByProcess(string processName)
    {
        string name = ProcessNames.Normalize(processName);
        return Products.FirstOrDefault(product => product.Processes.Contains(name, ProcessNames.Comparer));
    }

    public static OverlayProduct? FindByWindow(string processName, string className) =>
        Products.FirstOrDefault(product => product.WindowClasses.Contains(className, StringComparer.OrdinalIgnoreCase))
        ?? FindByProcess(processName);

    /// <param name="path">Windows path of a loaded library, in drive-letter or device form.</param>
    public static OverlayFinding? MatchLibrary(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string file = path[(path.LastIndexOf('\\') + 1)..];

        if (ProductsByLibrary.TryGetValue(file, out var candidates))
        {
            foreach (var (product, pathContains) in candidates)
            {
                if (pathContains is null || path.Contains(pathContains, StringComparison.OrdinalIgnoreCase))
                {
                    return new OverlayFinding(
                        OverlayFinding.KeyOf(OverlayKind.LoadedIntoGame, product.Id),
                        product.Name,
                        OverlayKind.LoadedIntoGame,
                        product.Id,
                        new LibraryEvidence(file, path, IsProxy: false),
                        product.IsMinor);
                }
            }
        }

        if (SystemGraphicsLibraries.Contains(file) && !path.Contains(@"\Windows\", StringComparison.OrdinalIgnoreCase))
        {
            return new OverlayFinding(
                OverlayFinding.KeyOf(OverlayKind.LoadedIntoGame, "proxy-" + file),
                file,
                OverlayKind.LoadedIntoGame,
                ProductId: null,
                new LibraryEvidence(file, path, IsProxy: true));
        }

        return null;
    }

    public static OverlayFinding DescribeWindow(WindowInfo window, ScreenRect overlap, bool coversGame)
    {
        ArgumentNullException.ThrowIfNull(window);
        var product = FindByWindow(window.ProcessName, window.ClassName);
        string name = ProcessNames.Normalize(window.ProcessName);
        bool isShell = product is null && ShellProcesses.Contains(name);
        return new OverlayFinding(
            OverlayFinding.KeyOf(OverlayKind.WindowAbove, product?.Id ?? name),
            product?.Name ?? (isShell ? $"Windows ({name})" : name),
            OverlayKind.WindowAbove,
            product?.Id,
            new WindowEvidence(Shorten(window.Title), overlap.Width, overlap.Height, coversGame, window.IsClickThrough, isShell),
            IsMinor: isShell);
    }

    public static OverlayFinding DescribePresenter(string processName, double framesPerSecond, bool isMinor)
    {
        string name = ProcessNames.Normalize(processName);
        var product = FindByProcess(name);
        return new OverlayFinding(
            OverlayFinding.KeyOf(OverlayKind.DrawsOnGpu, product?.Id ?? name),
            product?.Name ?? name,
            OverlayKind.DrawsOnGpu,
            product?.Id,
            new PresenterEvidence((int)Math.Max(1, Math.Round(framesPerSecond))),
            isMinor);
    }

    public static OverlayFinding DescribeRunning(OverlayProduct product, string processName)
    {
        ArgumentNullException.ThrowIfNull(product);
        return new OverlayFinding(
            OverlayFinding.KeyOf(OverlayKind.Running, product.Id),
            product.Name,
            OverlayKind.Running,
            product.Id,
            new ProcessEvidence(processName));
    }

    private static string Shorten(string title) => title.Length <= 40 ? title : title[..39] + "…";

    private static OverlayProduct Define(
        string id,
        string name,
        string[]? processes = null,
        string[]? libraries = null,
        string[]? classes = null,
        LibraryPattern[]? patterns = null,
        bool isMinor = false,
        bool isActiveWhenRunning = false) =>
        new(
            id,
            name,
            processes ?? [],
            patterns ?? [.. (libraries ?? []).Select(file => new LibraryPattern(file))],
            classes ?? [],
            isMinor,
            isActiveWhenRunning);
}
