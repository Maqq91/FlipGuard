namespace FlipGuard.Core.Presentation;

/// <summary>Presentation modes as PresentMon classifies them from DxgKrnl, Win32k and DWM events.</summary>
public enum PresentMode
{
    Unknown = 0,
    HardwareIndependentFlip,
    HardwareComposedIndependentFlip,
    HardwareLegacyFlip,
    HardwareLegacyCopy,
    ComposedFlip,
    ComposedCopyGpu,
    ComposedCopyCpu,
}

/// <summary>How the swap chain hands frames over.</summary>
public enum PresentModel
{
    Unknown = 0,

    /// <summary>DXGI flip model: buffers are exchanged, not copied.</summary>
    Flip,

    /// <summary>Legacy blt model: every frame is copied.</summary>
    Blt,

    /// <summary>Classic exclusive fullscreen with buffer flips.</summary>
    ExclusiveFlip,
}

public enum PresentRuntime
{
    Other = 0,
    Dxgi,
    D3D9,
}

/// <param name="IsClean">
/// True when frames are flipped straight to the display. False when they are copied (blt) or composed by DWM.
/// </param>
public sealed record PresentModeInfo(
    PresentMode Mode,
    string PresentMonName,
    PresentModel Model,
    bool BypassesDwm,
    bool IsClean);

public static class PresentModes
{
    private static readonly PresentModeInfo[] Catalog =
    [
        new(PresentMode.Unknown, "Other", PresentModel.Unknown, BypassesDwm: false, IsClean: false),
        new(PresentMode.HardwareIndependentFlip, "Hardware: Independent Flip", PresentModel.Flip, BypassesDwm: true, IsClean: true),
        new(PresentMode.HardwareComposedIndependentFlip, "Hardware Composed: Independent Flip", PresentModel.Flip, BypassesDwm: true, IsClean: true),

        // "Legacy" is only the name: the game owns the screen and swaps its buffer, so nothing is copied.
        new(PresentMode.HardwareLegacyFlip, "Hardware: Legacy Flip", PresentModel.ExclusiveFlip, BypassesDwm: true, IsClean: true),
        new(PresentMode.HardwareLegacyCopy, "Hardware: Legacy Copy to front buffer", PresentModel.Blt, BypassesDwm: true, IsClean: false),
        new(PresentMode.ComposedFlip, "Composed: Flip", PresentModel.Flip, BypassesDwm: false, IsClean: false),
        new(PresentMode.ComposedCopyGpu, "Composed: Copy with GPU GDI", PresentModel.Blt, BypassesDwm: false, IsClean: false),
        new(PresentMode.ComposedCopyCpu, "Composed: Copy with CPU GDI", PresentModel.Blt, BypassesDwm: false, IsClean: false),
    ];

    public static int Count => Catalog.Length;

    public static PresentModeInfo Describe(PresentMode mode) => Catalog[(int)mode];

    public static bool IsClean(PresentMode mode) => Describe(mode).IsClean;

    public static PresentMode Parse(ReadOnlySpan<char> presentMonName)
    {
        foreach (var info in Catalog)
        {
            if (presentMonName.Equals(info.PresentMonName, StringComparison.OrdinalIgnoreCase))
            {
                return info.Mode;
            }
        }

        return PresentMode.Unknown;
    }
}
