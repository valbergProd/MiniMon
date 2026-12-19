using System.Runtime.InteropServices;
using System.Text;

namespace MiniMon;

/// <summary>What NVML reports for one GPU per poll. Null fields were not available.</summary>
internal readonly record struct NvmlSample(float? Temperature, float? Load, double? MemoryUsedMB, double? MemoryTotalMB);

/// <summary>
/// Fast path for NVIDIA cards: reads only core temperature, load and VRAM through NVML
/// (nvml.dll ships with the NVIDIA driver). LibreHardwareMonitor's NVIDIA Update() refreshes every
/// sensor on the card (clocks, fans, D3D engine usage, ...), which costs far more driver time per poll.
/// </summary>
internal sealed class NvmlGpu : IDisposable
{
    private const int NVML_SUCCESS = 0;
    private const int NVML_TEMPERATURE_GPU = 0;

    private readonly IntPtr _device;
    private bool _open = true;

    private NvmlGpu(IntPtr device) => _device = device;

    /// <summary>
    /// Opens NVML and finds the single device whose name matches <paramref name="gpuName"/>.
    /// Returns null when NVML is unavailable or the match is missing or ambiguous.
    /// </summary>
    public static NvmlGpu? TryOpen(string gpuName)
    {
        try
        {
            if (nvmlInit_v2() != NVML_SUCCESS)
                return null;

            IntPtr match = IntPtr.Zero;
            int matches = 0;
            if (nvmlDeviceGetCount_v2(out uint count) == NVML_SUCCESS)
            {
                var name = new StringBuilder(96);
                for (uint i = 0; i < count; i++)
                {
                    if (nvmlDeviceGetHandleByIndex_v2(i, out var device) != NVML_SUCCESS)
                        continue;
                    name.Clear();
                    if (nvmlDeviceGetName(device, name, (uint)name.Capacity) != NVML_SUCCESS)
                        continue;
                    if (string.Equals(name.ToString().Trim(), gpuName.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        match = device;
                        matches++;
                    }
                }
            }

            if (matches == 1)
            {
                var nvml = new NvmlGpu(match);
                if (nvml.Read().Temperature is not null)
                    return nvml;
                nvml.Dispose();
                return null;
            }

            nvmlShutdown();
            return null;
        }
        catch
        {
            // nvml.dll missing (non-NVIDIA driver setups) or an incompatible export.
            return null;
        }
    }

    public NvmlSample Read()
    {
        if (!_open)
            return default;

        float? temperature = null, load = null;
        double? used = null, total = null;
        try
        {
            if (nvmlDeviceGetTemperature(_device, NVML_TEMPERATURE_GPU, out uint t) == NVML_SUCCESS)
                temperature = t;
            if (nvmlDeviceGetUtilizationRates(_device, out var util) == NVML_SUCCESS)
                load = util.gpu;
            if (nvmlDeviceGetMemoryInfo(_device, out var memory) == NVML_SUCCESS && memory.total > 0)
            {
                used = memory.used / (1024.0 * 1024.0);
                total = memory.total / (1024.0 * 1024.0);
            }
        }
        catch
        {
            // Keep whatever was read; the rest shows "—".
        }
        return new NvmlSample(temperature, load, used, total);
    }

    /// <summary>W used and allowed, MHz now and at most (of the GPU and its memory), and the fan in percent.</summary>
    public ExtraReadings ReadExtras(Reading wanted)
    {
        if (!_open)
            return default;
        float? power = null, limit = null, clock = null, clockMax = null, memClock = null, memClockMax = null, fan = null;
        try
        {
            if ((wanted & Reading.GpuPower) != 0)
            {
                if (nvmlDeviceGetPowerUsage(_device, out uint mw) == NVML_SUCCESS)
                    power = mw / 1000f;
                if (nvmlDeviceGetEnforcedPowerLimit(_device, out uint most) == NVML_SUCCESS)
                    limit = most / 1000f;
            }
            if ((wanted & Reading.GpuClock) != 0)
                (clock, clockMax) = Clock(0);
            if ((wanted & Reading.GpuMemClock) != 0)
                (memClock, memClockMax) = Clock(2);
            if ((wanted & Reading.GpuFan) != 0 && nvmlDeviceGetFanSpeed(_device, out uint speed) == NVML_SUCCESS)
                fan = speed;
        }
        catch
        {
            // As above.
        }
        return new ExtraReadings
        {
            GpuPower = power, GpuPowerLimit = limit, GpuClock = clock, GpuClockMax = clockMax,
            GpuMemClock = memClock, GpuMemClockMax = memClockMax, GpuFan = fan,
        };
    }

    private (float? Now, float? Most) Clock(int type) => (
        nvmlDeviceGetClockInfo(_device, type, out uint now) == NVML_SUCCESS ? now : null,
        nvmlDeviceGetMaxClockInfo(_device, type, out uint most) == NVML_SUCCESS ? most : null);

    public void Dispose()
    {
        if (!_open)
            return;
        _open = false;
        try { nvmlShutdown(); }
        catch { /* shutting down */ }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtilization
    {
        public uint gpu;
        public uint memory;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMemory
    {
        public ulong total;
        public ulong free;
        public ulong used;
    }

    // Load nvml.dll from System32 only, never from the application or current directory.
    private const string Nvml = "nvml.dll";

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlInit_v2();

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlShutdown();

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetCount_v2(out uint count);

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

    [DllImport(Nvml, CharSet = CharSet.Ansi), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetMemoryInfo(IntPtr device, out NvmlMemory memory);

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetEnforcedPowerLimit(IntPtr device, out uint milliwatts);

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetClockInfo(IntPtr device, int type, out uint mhz);

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetMaxClockInfo(IntPtr device, int type, out uint mhz);

    [DllImport(Nvml), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint percent);
}
