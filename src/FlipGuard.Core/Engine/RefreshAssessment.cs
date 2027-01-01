using FlipGuard.Core.Desktop;

namespace FlipGuard.Core.Engine;

public enum RefreshRange
{
    /// <summary>Variable refresh can follow this frame rate.</summary>
    Inside,

    /// <summary>The same, on a monitor with G-SYNC Pulsar.</summary>
    InsidePulsar,

    /// <summary>More frames than the monitor can show.</summary>
    AboveRefreshRate,

    /// <summary>Variable refresh works, but Pulsar switches itself off.</summary>
    BelowPulsar,
}

/// <summary>Whether the frame rate lies where variable refresh, and Pulsar on supported monitors, can work.</summary>
/// <param name="From">Lowest frame rate of the range, 0 when there is no lower limit.</param>
/// <param name="To">Refresh rate of the monitor.</param>
public sealed record RefreshAssessment(RefreshRange Range, double Fps, double From, double To)
{
    /// <summary>Frame rates jitter around the cap; two percent above the refresh rate is still "at" it.</summary>
    private const double Tolerance = 1.02;

    public bool IsInside => Range is RefreshRange.Inside or RefreshRange.InsidePulsar;

    public static RefreshAssessment? For(double fps, MonitorInfo? monitor, AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (monitor is null || monitor.RefreshHz <= 0 || fps <= 0)
        {
            return null;
        }

        bool hasPulsar = settings.HasPulsar ?? PulsarMonitors.IsKnown(monitor.Name);
        double from = hasPulsar ? settings.PulsarLowFps + 1 : 0;
        var range = (fps, hasPulsar) switch
        {
            _ when fps > monitor.RefreshHz * Tolerance => RefreshRange.AboveRefreshRate,
            (_, false) => RefreshRange.Inside,
            _ when fps < from => RefreshRange.BelowPulsar,
            _ => RefreshRange.InsidePulsar,
        };
        return new RefreshAssessment(range, fps, from, monitor.RefreshHz);
    }
}

/// <summary>NVIDIA offers no way to ask a monitor whether it has Pulsar, so known models are recognised by name.</summary>
public static class PulsarMonitors
{
    private static readonly string[] Models = ["XB273UF5", "XB323QX", "XG27AQNGV", "AG276QSG2", "272QRFX36"];

    public static bool IsKnown(string monitorName)
    {
        ArgumentNullException.ThrowIfNull(monitorName);
        string name = monitorName.Replace(" ", "", StringComparison.Ordinal);
        return Models.Any(model => name.Contains(model, StringComparison.OrdinalIgnoreCase));
    }
}
