namespace FlipGuard.Core.Overlays;

public enum OverlayKind
{
    /// <summary>A window drawn above the game.</summary>
    WindowAbove,

    /// <summary>A hook library loaded into the game process.</summary>
    LoadedIntoGame,

    /// <summary>Another process that keeps presenting frames through the GPU while the game runs.</summary>
    DrawsOnGpu,

    /// <summary>An overlay program is running, although none of the stronger traces was found.</summary>
    Running,
}

/// <summary>What exactly was seen. Every kind of overlay leaves different facts.</summary>
public abstract record OverlayEvidence;

/// <param name="IsShell">The taskbar, a notification or a menu of Windows itself.</param>
public sealed record WindowEvidence(string Title, int Width, int Height, bool CoversGame, bool IsClickThrough, bool IsShell) : OverlayEvidence;

/// <param name="IsProxy">A graphics library of Windows loaded from somewhere else, as ReShade and similar mods do.</param>
/// <param name="IsLeftover">The library stays in games although the overlay it belongs to is off.</param>
public sealed record LibraryEvidence(string File, string Path, bool IsProxy, bool IsLeftover = false) : OverlayEvidence;

public sealed record PresenterEvidence(int FramesPerSecond) : OverlayEvidence;

public sealed record ProcessEvidence(string Process) : OverlayEvidence;

/// <param name="Key">Stable identity used for "accept" and for session statistics.</param>
/// <param name="Name">Name of the product or the process, the same in every language.</param>
/// <param name="ProductId">Id in <see cref="OverlayCatalog"/>, or null for unknown programs.</param>
/// <param name="IsMinor">Shell windows, leftovers and occasional redraws: worth listing, not worth a warning.</param>
public sealed record OverlayFinding(
    string Key,
    string Name,
    OverlayKind Kind,
    string? ProductId,
    OverlayEvidence Evidence,
    bool IsMinor = false,
    bool IsAccepted = false)
{
    public bool RaisesCaution => !IsMinor && !IsAccepted;

    public static string KeyOf(OverlayKind kind, string id) => kind switch
    {
        OverlayKind.WindowAbove => "window:",
        OverlayKind.LoadedIntoGame => "module:",
        OverlayKind.DrawsOnGpu => "gpu:",
        _ => "running:",
    } + id.ToLowerInvariant();
}
