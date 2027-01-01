using System.Runtime.InteropServices;
using FlipGuard.Core.Desktop;
using Windows.Win32;
using Windows.Win32.Devices.Display;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace FlipGuard.Windows.Desktop;

/// <summary>
/// Describes the connected monitors. Positions are read every time because it is cheap; names and connectors come from
/// QueryDisplayConfig, which takes a system-wide display lock, so they are asked for only when the layout changes.
/// </summary>
internal sealed class MonitorCatalog(TimeProvider time)
{
    private static readonly TimeSpan RefreshRateInterval = TimeSpan.FromSeconds(10);

    private List<Placement> _layout = [];
    private IReadOnlyList<MonitorInfo> _monitors = [];
    private long _readAt;

    public IReadOnlyList<MonitorInfo> Read()
    {
        var layout = ReadLayout();
        if (!layout.SequenceEqual(_layout))
        {
            var details = ReadDetails();
            _layout = layout;
            _monitors = [.. layout.Select(item => details.TryGetValue(item.Device, out var known)
                ? new MonitorInfo(item.Device, known.Name, item.Bounds, ReadRefreshRate(item.Device), known.Connection)
                : new MonitorInfo(item.Device, item.Device, item.Bounds, ReadRefreshRate(item.Device), "unknown port"))];
            _readAt = time.GetTimestamp();
        }
        else if (time.GetElapsedTime(_readAt) > RefreshRateInterval)
        {
            _monitors = [.. _monitors.Select(monitor => monitor with { RefreshHz = ReadRefreshRate(monitor.DeviceName) })];
            _readAt = time.GetTimestamp();
        }

        return _monitors;
    }

    private static unsafe List<Placement> ReadLayout()
    {
        var layout = new List<Placement>();
        MONITORENUMPROC visit = (monitor, _, _, _) =>
        {
            var info = new MONITORINFOEXW();
            info.monitorInfo.cbSize = (uint)sizeof(MONITORINFOEXW);
            if (PInvoke.GetMonitorInfo(monitor, (MONITORINFO*)&info))
            {
                var area = info.monitorInfo.rcMonitor;
                layout.Add(new Placement(info.szDevice.ToString(), new ScreenRect(area.left, area.top, area.right, area.bottom)));
            }

            return true;
        };
        PInvoke.EnumDisplayMonitors(default, null, visit, 0);
        GC.KeepAlive(visit);
        return layout;
    }

    private static double ReadRefreshRate(string device)
    {
        var mode = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };

        // 0 and 1 mean "default of the hardware", not a real rate.
        return PInvoke.EnumDisplaySettings(device, ENUM_DISPLAY_SETTINGS_MODE.ENUM_CURRENT_SETTINGS, ref mode) && mode.dmDisplayFrequency > 1
            ? mode.dmDisplayFrequency
            : 0;
    }

    /// <summary>Friendly name and connector by GDI device name. Empty when Windows refuses, for example over RDP.</summary>
    private static unsafe Dictionary<string, (string Name, string Connection)> ReadDetails()
    {
        const QUERY_DISPLAY_CONFIG_FLAGS Active = QUERY_DISPLAY_CONFIG_FLAGS.QDC_ONLY_ACTIVE_PATHS;
        var details = new Dictionary<string, (string, string)>();
        if (PInvoke.GetDisplayConfigBufferSizes(Active, out uint pathCount, out uint modeCount) != WIN32_ERROR.ERROR_SUCCESS)
        {
            return details;
        }

        var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
        var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
        if (PInvoke.QueryDisplayConfig(Active, ref pathCount, paths, ref modeCount, modes) != WIN32_ERROR.ERROR_SUCCESS)
        {
            return details;
        }

        foreach (var path in paths.AsSpan(0, (int)pathCount))
        {
            var source = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
            source.header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
            source.header.size = (uint)sizeof(DISPLAYCONFIG_SOURCE_DEVICE_NAME);
            source.header.adapterId = path.sourceInfo.adapterId;
            source.header.id = path.sourceInfo.id;

            var target = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
            target.header.type = DISPLAYCONFIG_DEVICE_INFO_TYPE.DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME;
            target.header.size = (uint)sizeof(DISPLAYCONFIG_TARGET_DEVICE_NAME);
            target.header.adapterId = path.targetInfo.adapterId;
            target.header.id = path.targetInfo.id;

            if (PInvoke.DisplayConfigGetDeviceInfo(&source.header) == 0 && PInvoke.DisplayConfigGetDeviceInfo(&target.header) == 0)
            {
                string device = source.viewGdiDeviceName.ToString();
                string name = target.monitorFriendlyDeviceName.ToString();
                details[device] = (name.Length > 0 ? name : device, $"{ConnectorName(target.outputTechnology)} {target.connectorInstance}");
            }
        }

        return details;
    }

    private static string ConnectorName(DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY technology) => technology switch
    {
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DISPLAYPORT_EXTERNAL => "DisplayPort",
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_HDMI => "HDMI",
        DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY.DISPLAYCONFIG_OUTPUT_TECHNOLOGY_DVI => "DVI",
        _ => "port",
    };

    private readonly record struct Placement(string Device, ScreenRect Bounds);
}
