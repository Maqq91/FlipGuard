using System.Runtime.InteropServices;
using System.Text;
using FlipGuard.Core.Diagnosis;
using FlipGuard.Core.Engine;

namespace FlipGuard.Windows.Nvidia;

/// <summary>
/// Asks the NVIDIA driver whether a display runs in variable-refresh mode. Function ids and structures come from the
/// public NVAPI SDK (github.com/NVIDIA/nvapi, MIT). The SDK has no call for Pulsar itself, only for VRR.
/// </summary>
public sealed unsafe class NvApiVrrProbe : IVrrProbe, IDisposable
{
    private const uint InitializeId = 0x0150E828;
    private const uint UnloadId = 0xD22BDD7E;
    private const uint GetDisplayIdByDisplayNameId = 0xAE457190;
    private const uint GetVrrInfoId = 0xDF8FDA57;
    private const int Ok = 0;

    private readonly nint _library;
    private readonly delegate* unmanaged[Cdecl]<int> _unload;
    private readonly delegate* unmanaged[Cdecl]<byte*, uint*, int> _getDisplayId;
    private readonly delegate* unmanaged[Cdecl]<uint, VrrInfo*, int> _getVrrInfo;

    public NvApiVrrProbe()
    {
        if (!NativeLibrary.TryLoad("nvapi64.dll", typeof(NvApiVrrProbe).Assembly, DllImportSearchPath.System32, out _library)
            || !NativeLibrary.TryGetExport(_library, "nvapi_QueryInterface", out nint export))
        {
            Status = SensorStatus.Failed(SensorNote.NoNvidiaDriver);
            return;
        }

        var query = (delegate* unmanaged[Cdecl]<uint, nint>)export;
        var initialize = (delegate* unmanaged[Cdecl]<int>)query(InitializeId);
        _unload = (delegate* unmanaged[Cdecl]<int>)query(UnloadId);
        _getDisplayId = (delegate* unmanaged[Cdecl]<byte*, uint*, int>)query(GetDisplayIdByDisplayNameId);
        _getVrrInfo = (delegate* unmanaged[Cdecl]<uint, VrrInfo*, int>)query(GetVrrInfoId);

        if (initialize is null || _getDisplayId is null || _getVrrInfo is null)
        {
            _getVrrInfo = null;
            Status = SensorStatus.Failed(SensorNote.DriverTooOld);
            return;
        }

        int result = initialize();
        if (result != Ok)
        {
            _getVrrInfo = null;
            Status = SensorStatus.Failed(SensorNote.DriverRefused, $"NvAPI_Initialize, code {result}");
            return;
        }

        Status = Reading;
    }

    public SensorStatus Status { get; private set; }

    private static SensorStatus Reading { get; } = new(SensorState.Running, SensorNote.ReadingVrr);

    public VrrReading? Read(string deviceName)
    {
        ArgumentNullException.ThrowIfNull(deviceName);
        if (_getVrrInfo is null)
        {
            return null;
        }

        uint displayId;
        fixed (byte* name = Encoding.ASCII.GetBytes(deviceName + '\0'))
        {
            if (_getDisplayId(name, &displayId) != Ok)
            {
                return null;
            }
        }

        var info = new VrrInfo { Version = VrrInfo.Version1 };
        int result = _getVrrInfo(displayId, &info);
        if (result != Ok)
        {
            Status = SensorStatus.Failed(SensorNote.DriverRefused, $"NvAPI_Disp_GetVRRInfo, code {result}");
            return null;
        }

        Status = Reading;
        return new VrrReading(
            IsActive: info.Has(VrrFlags.Enabled) && info.Has(VrrFlags.DisplayInVrrMode),
            IsRequested: info.Has(VrrFlags.Requested),
            IsPossible: info.Has(VrrFlags.Possible));
    }

    public void Dispose()
    {
        if (_getVrrInfo is not null && _unload is not null)
        {
            _ = _unload();
        }
    }

    /// <summary>Bit order of NV_GET_VRR_INFO_V1.</summary>
    [Flags]
    internal enum VrrFlags : uint
    {
        Enabled = 1 << 0,
        Possible = 1 << 1,
        Requested = 1 << 2,
        IndicatorEnabled = 1 << 3,
        DisplayInVrrMode = 1 << 4,
    }

    /// <summary>NV_GET_VRR_INFO_V1.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    internal struct VrrInfo
    {
        public static readonly uint Version1 = (uint)sizeof(VrrInfo) | (1u << 16);

        public uint Version;
        public VrrFlags Flags;
        public fixed uint Reserved[4];

        public readonly bool Has(VrrFlags flag) => (Flags & flag) != 0;
    }
}
