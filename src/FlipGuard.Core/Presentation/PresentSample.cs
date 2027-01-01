namespace FlipGuard.Core.Presentation;

/// <summary>One frame reported by PresentMon.</summary>
/// <param name="Displayed">
/// False for frames that never reached the screen. Their <paramref name="Mode"/> must not be trusted: PresentMon
/// labels every flip-model present "Composed: Flip" first and corrects it only once the frame is on its way to the
/// display, so a frame discarded at 700 FPS on a 360 Hz panel keeps the wrong label.
/// </param>
/// <param name="MsBetweenDisplays">Time since the previous frame appeared on the screen, null for dropped frames.</param>
/// <param name="MsToScreen">Time from the moment the CPU started this frame until it appeared on the screen.</param>
public readonly record struct PresentSample(
    string Process,
    int ProcessId,
    ulong SwapChain,
    PresentRuntime Runtime,
    PresentMode Mode,
    bool Displayed,
    int SyncInterval,
    bool AllowsTearing,
    double MsBetweenPresents,
    int? DisplayLayer = null,
    double? MsBetweenDisplays = null,
    double? MsToScreen = null);
