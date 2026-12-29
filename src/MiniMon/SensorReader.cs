using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;

namespace MiniMon;

/// <summary>One snapshot of the values MiniMon shows. Null means "not available" and is drawn as "—".</summary>
internal readonly record struct Readings(
    float? GpuTemp, float? GpuLoad, double? VramUsedMB, double? VramTotalMB,
    float? CpuTemp, float? CpuLoad,
    double? RamUsedMB, double? RamTotalMB, float? RamTemp)
{
    public float? VramLoad => Percent(VramUsedMB, VramTotalMB);
    public float? RamLoad => Percent(RamUsedMB, RamTotalMB);

    /// <summary>The values of "Extra nerdy monitoring" that are shown somewhere.</summary>
    public ExtraReadings Extra { get; init; }

    /// <summary>What the drives say that are shown somewhere.</summary>
    public PerDrive<DriveReading> Drives { get; init; }

    /// <summary>What the motherboard's own sensors say, if the live one is shown; null if they aren't open (yet), or can't be.</summary>
    public BoardReading? Board { get; init; }

    /// <summary>They can't be: without a driver or an administrator's rights, or because MiniMon doesn't know their chip.</summary>
    public bool LacksBoard { get; init; }

    private static float? Percent(double? used, double? total) =>
        used is double u && total is double t && t > 0 ? (float)(u * 100.0 / t) : null;
}

/// <summary>
/// Owns the LibreHardwareMonitor <see cref="Computer"/> instances, each opened once: one for GPU + CPU
/// (fast, <see cref="Open"/>) and one for DIMM temperatures (<see cref="OpenDimms"/>, slow because it
/// scans the SMBus for memory modules). Only the selected devices are ever updated, and a library
/// instance is closed entirely when nothing it provides is needed.
/// Not thread-safe: call everything from one worker thread. <see cref="Read"/> works before, between
/// and after the Open calls, returning whatever is available so far.
/// </summary>
internal sealed class SensorReader : IDisposable
{
    // DIMM temperatures change slowly, and the SMBus is shared with RGB/fan software (e.g. iCUE).
    private const long DimmIntervalMs = 10_000;

    private Computer? _computer;
    private Computer? _memoryComputer;
    private IHardware? _gpu;
    private IHardware? _cpu;
    private GpuSensors _gpuSensors;
    private ISensor? _cpuTemp;
    private NvmlGpu? _nvml;

    // GPU load as Task Manager shows it (busiest engine). Opened by OpenGpuEngines; until it has been
    // tried, GPU load shows "—" rather than briefly showing a different metric.
    private GpuEngineLoad? _engineLoad;
    private bool _engineLoadTried;
    private string? _gpuName;

    private readonly List<IHardware> _dimmHardware = new();
    private readonly List<ISensor> _dimmTemps = new();
    private long _nextDimmUpdate; // Environment.TickCount64 deadline; 0 = update on the first read
    private float? _ramTemp;
    private ulong _lastIdle, _lastTotal; // GetSystemTimes from the previous read (0 = none yet)

    // Extra nerdy monitoring. Asking the library for everything the card has takes far longer than NVML does.
    private const long GpuLibraryIntervalMs = 4000, DriveIntervalMs = 10_000;
    private const Reading FromGpuLibrary = Reading.GpuHotSpot | Reading.GpuMemTemp;
    private Computer? _gpuComputer;
    private IHardware? _gpuInLibrary;
    private bool _gpuLibraryTried;
    private long _nextGpuLibrary, _nextDrives;
    private float? _hotSpot, _gpuMemTemp, _driveTemp;
    private readonly NetworkSpeed _network = new();
    private readonly DriveSensors _drives = new();
    private BoardSensors? _board;
    private bool _boardTried;
    private volatile int _wantedExtras, _wantedDrives;
    private volatile bool _wantsBoard;

    /// <summary>Which of the extra values to read; only those shown somewhere are worth the time. Set from any thread.</summary>
    public Reading WantedExtras
    {
        get => (Reading)_wantedExtras;
        set => _wantedExtras = (int)value;
    }

    /// <summary>Which of the drives to read (see <see cref="Drives.All"/>), a bit for each; as with those, only what's shown. Set from any thread.</summary>
    public int WantedDrives
    {
        get => _wantedDrives;
        set => _wantedDrives = value;
    }

    /// <summary>Whether to read the motherboard's own sensors, which only the live one shows. They're opened when they're first wanted. Set from any thread.</summary>
    public bool WantsBoard
    {
        get => _wantsBoard;
        set => _wantsBoard = value;
    }

    /// <summary>The graphics card's name, once it's known.</summary>
    public string? GpuName => _gpuName;

    public string GpuDescription { get; private set; } = "none";
    public string CpuDescription { get; private set; } = "none";
    public int DimmSensorCount => _dimmTemps.Count;

    public void Open()
    {
        _computer = new Computer
        {
            IsGpuEnabled = true,
            IsCpuEnabled = true,
        };
        _computer.Open();

        var all = _computer.Hardware.SelectMany(Flatten).ToList();

        // Prime every device once so lazily-created sensors exist before we pick from them.
        foreach (var hw in all)
            TryUpdate(hw);

        _gpu = SelectGpu(all);
        _gpuName = _gpu?.Name;
        _gpuSensors = _gpu is null ? default : SelectGpuSensors(_gpu);
        GpuDescription = _gpu is null ? "none" : $"{_gpu.Name} [{_gpu.HardwareType}] / {_gpuSensors}";
        if (_gpu?.HardwareType == HardwareType.GpuNvidia)
        {
            _nvml = NvmlGpu.TryOpen(_gpu.Name);
            if (_nvml is not null)
                GpuDescription = $"{_gpu.Name} [GpuNvidia] / NVML: temperature, load, memory";
        }

        _cpu = all.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
        _cpuTemp = _cpu is null ? null : SelectCpuTemp(_cpu);
        CpuDescription = _cpu is null ? "none" : $"{_cpu.Name} / temp: {_cpuTemp?.Name ?? "none"}";
        if (_cpu is not null && _cpuTemp is not null)
        {
            // CPU temperature needs the PawnIO driver and admin rights. Without them the sensors
            // exist but never get a value, so don't keep paying for the CPU's Update().
            TryUpdate(_cpu);
            if (ValidTemp(_cpuTemp.Value) is null)
            {
                CpuDescription += " (no value: needs administrator + PawnIO)";
                _cpuTemp = null;
            }
        }

        // Nothing left that needs the library (typical: NVIDIA GPU via NVML, no admin rights):
        // close it now to release its devices and memory instead of holding them while idle.
        bool needLibrary = (_gpu is not null && _nvml is null) || _cpuTemp is not null;
        if (!needLibrary)
        {
            _gpu = null;
            _gpuSensors = default;
            _cpu = null;
            Close(ref _computer);
        }
    }

    /// <summary>
    /// Opens Windows' GPU engine counters for the selected GPU, so GPU load matches Task Manager.
    /// Takes most of a second the first time, so it runs after the first values are on screen.
    /// Without them, GPU load falls back to the driver's own utilization (NVML or the sensor library).
    /// </summary>
    public void OpenGpuEngines()
    {
        if (_gpuName is not null)
            _engineLoad = GpuEngineLoad.TryOpen(_gpuName);
        _engineLoadTried = true;
    }

    /// <summary>Whether the driver is installed that the temperatures of the CPU and the memory need.</summary>
    public static bool HasDriver => LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled;

    /// <summary>
    /// Finds genuine DIMM temperature sensors (SPD thermal sensors; needs administrator + PawnIO).
    /// Takes several seconds, so it runs after the first values are already on screen.
    /// </summary>
    public void OpenDimms()
    {
        _memoryComputer = new Computer { IsMemoryEnabled = true };
        _memoryComputer.Open();

        foreach (var hw in _memoryComputer.Hardware.SelectMany(Flatten).Where(h => h.HardwareType == HardwareType.Memory))
        {
            TryUpdate(hw);
            // A DIMM also reports "Temperature Sensor Resolution" and "Thermal Sensor ... Limit"
            // as temperature-typed values; only the module's actual reading counts.
            var temps = hw.Sensors.Where(s => s.SensorType == SensorType.Temperature &&
                                              !s.Name.Contains("Resolution", StringComparison.OrdinalIgnoreCase) &&
                                              !s.Name.Contains("Limit", StringComparison.OrdinalIgnoreCase))
                                  .ToList();
            if (temps.Count == 0)
                continue;
            _dimmHardware.Add(hw);
            _dimmTemps.AddRange(temps);
        }

        if (_dimmTemps.Count == 0)
            Close(ref _memoryComputer);
    }

    public Readings Read()
    {
        float? gpuTemp = null, gpuLoad = null;
        double? vramUsed = null, vramTotal = null;
        if (_nvml is not null)
        {
            var s = _nvml.Read();
            gpuTemp = ValidTemp(s.Temperature);
            gpuLoad = ValidPercent(s.Load);
            vramUsed = s.MemoryUsedMB;
            vramTotal = s.MemoryTotalMB;
        }
        else if (_gpu is not null)
        {
            TryUpdate(_gpu);
            gpuTemp = ValidTemp(_gpuSensors.Temp?.Value);
            gpuLoad = ValidPercent(_gpuSensors.Load?.Value);
            vramUsed = _gpuSensors.MemoryUsed?.Value;
            vramTotal = _gpuSensors.MemoryTotal?.Value;
        }
        if (vramUsed is null || vramTotal is null || vramTotal <= 0)
            vramUsed = vramTotal = null;

        // GPU load as Task Manager shows it, once its counters are open; the driver's utilization
        // (a different, higher-reading metric) only when those counters aren't available.
        if (_engineLoad is not null)
            gpuLoad = ValidPercent(_engineLoad.Read());
        else if (!_engineLoadTried && _gpuName is not null)
            gpuLoad = null;

        float? cpuTemp = null;
        if (_cpu is not null && _cpuTemp is not null)
        {
            TryUpdate(_cpu);
            cpuTemp = ValidTemp(_cpuTemp.Value);
        }

        if (_dimmTemps.Count > 0 && Environment.TickCount64 >= _nextDimmUpdate)
        {
            _nextDimmUpdate = Environment.TickCount64 + DimmIntervalMs;
            foreach (var hw in _dimmHardware) TryUpdate(hw);

            float? hottest = null;
            foreach (var s in _dimmTemps)
            {
                var v = ValidTemp(s.Value);
                if (v is not null && (hottest is null || v > hottest))
                    hottest = v;
            }
            _ramTemp = hottest;
        }

        var (ramUsed, ramTotal) = Memory();
        var r = new Readings(gpuTemp, gpuLoad, vramUsed, vramTotal,
                             cpuTemp, CpuLoad(),
                             ramUsed, ramTotal, _ramTemp)
        {
            LacksBoard = _boardTried && _board is null,
        };
        // What's extra, each by itself: if one of them can't be read, it's the only one that's missing.
        try { r = r with { Extra = ReadExtras() }; } catch { }
        try { r = r with { Drives = _drives.Read(_wantedDrives) }; } catch { }
        try { r = r with { Board = ReadBoard() }; } catch { }
        return r;
    }

    private BoardReading? ReadBoard()
    {
        if (!_wantsBoard)
            return null; // They stay open for the next time: a look can be changed back and forth.
        if (!_boardTried)
        {
            _boardTried = true;
            _board = HasDriver && Environment.IsPrivilegedProcess ? BoardSensors.TryOpen() : null;
        }
        return _board?.Read();
    }

    private ExtraReadings ReadExtras()
    {
        var wanted = WantedExtras & ~Extras.FromFrames;
        if (wanted == Reading.None)
            return default;
        bool Want(Reading what) => (wanted & what) != 0;

        long now = Environment.TickCount64;
        ExtraReadings r = default;
        if (_nvml is not null)
        {
            r = _nvml.ReadExtras(wanted);
            if (Want(FromGpuLibrary) && now >= _nextGpuLibrary)
            {
                _nextGpuLibrary = now + GpuLibraryIntervalMs;
                if (GpuInLibrary() is IHardware gpu)
                {
                    TryUpdate(gpu);
                    (_hotSpot, _gpuMemTemp) = HotTemps(gpu);
                }
            }
            r = r with { GpuHotSpot = _hotSpot, GpuMemTemp = _gpuMemTemp };
        }
        else if (_gpu is not null)
        {
            // Updated just now, with the rest.
            var (hotSpot, memory) = HotTemps(_gpu);
            r = new ExtraReadings
            {
                GpuHotSpot = hotSpot, GpuMemTemp = memory,
                GpuPower = Positive(Named(_gpu, SensorType.Power, "GPU Package", "GPU Core", "GPU Power", "GPU")),
                GpuClock = Positive(Named(_gpu, SensorType.Clock, "GPU Core")),
                GpuMemClock = Positive(Named(_gpu, SensorType.Clock, "GPU Memory")),
                GpuFan = ValidPercent(Named(_gpu, SensorType.Control, "GPU Fan", "GPU Fan 1")),
            };
        }

        if (_cpu is not null && _cpuTemp is not null) // updated just now, for its temperature
        {
            if (Want(Reading.CpuPower))
                r = r with { CpuPower = Positive(Named(_cpu, SensorType.Power, "CPU Package", "Package")) };
            if (Want(Reading.CpuClock))
            {
                float fastest = _cpu.Sensors.Where(s => s.SensorType == SensorType.Clock && !s.Name.Contains("Bus", StringComparison.OrdinalIgnoreCase))
                    .Max(s => Positive(s.Value)) ?? 0;
                r = r with { CpuClock = Positive(fastest) };
            }
        }

        if (Want(Reading.SsdTemp))
        {
            if (now >= _nextDrives)
            {
                _nextDrives = now + DriveIntervalMs;
                _driveTemp = Drives.Warmest();
            }
            r = r with { SsdTemp = _driveTemp };
        }
        if (Want(Reading.NetDown | Reading.NetUp))
        {
            var (down, up) = _network.Read();
            r = r with { NetDown = down, NetUp = up };
        }
        return r;
    }

    /// <summary>The card in the sensor library, which is opened for it if it isn't already: NVML doesn't have all temperatures.</summary>
    private IHardware? GpuInLibrary()
    {
        if (_gpu is not null)
            return _gpu;
        if (!_gpuLibraryTried)
        {
            _gpuLibraryTried = true;
            try
            {
                _gpuComputer = new Computer { IsGpuEnabled = true };
                _gpuComputer.Open();
                _gpuInLibrary = _gpuComputer.Hardware.SelectMany(Flatten).FirstOrDefault(h => h.Name == _gpuName);
            }
            catch
            {
                _gpuInLibrary = null;
            }
            if (_gpuInLibrary is null)
                Close(ref _gpuComputer);
        }
        return _gpuInLibrary;
    }

    private static (float? HotSpot, float? Memory) HotTemps(IHardware gpu) => (
        ValidTemp(Named(gpu, SensorType.Temperature, "GPU Hot Spot")),
        ValidTemp(Named(gpu, SensorType.Temperature, "GPU Memory Junction", "GPU Memory")));

    /// <summary>The value of the first of these sensors there is.</summary>
    private static float? Named(IHardware hw, SensorType type, params string[] names)
    {
        var sensors = Of(hw, type);
        return names.Select(n => ByName(sensors, n)).FirstOrDefault(s => s?.Value is not null)?.Value;
    }

    private static float? Positive(float? v) => v is float f && float.IsFinite(f) && f > 0 ? f : null;

    public void Dispose()
    {
        _nvml?.Dispose();
        _nvml = null;
        _engineLoad?.Dispose();
        _engineLoad = null;
        _board?.Dispose();
        _board = null;
        Close(ref _computer);
        Close(ref _memoryComputer);
        Close(ref _gpuComputer);
    }

    private static void Close(ref Computer? computer)
    {
        try { computer?.Close(); }
        catch { /* nothing useful to do */ }
        computer = null;
    }

    // ---- selection -------------------------------------------------------------------------

    /// <summary>GPU sensors used when NVML isn't available (AMD, Intel, or NVML missing).</summary>
    private readonly record struct GpuSensors(ISensor? Temp, ISensor? Load, ISensor? MemoryUsed, ISensor? MemoryTotal)
    {
        public override string ToString() =>
            $"temp: {Temp?.Name ?? "none"}, load: {Load?.Name ?? "none"}, memory: {MemoryUsed?.Name ?? "none"}";
    }

    private static IEnumerable<IHardware> Flatten(IHardware hw) =>
        new[] { hw }.Concat(hw.SubHardware.SelectMany(Flatten));

    /// <summary>
    /// Discrete NVIDIA first, then AMD, then Intel. Within a vendor, the card with the most
    /// dedicated memory wins, so an AMD APU or Intel iGPU never beats a discrete card.
    /// </summary>
    private static IHardware? SelectGpu(List<IHardware> all) =>
        all.Where(h => VendorRank(h.HardwareType) > 0)
           .OrderByDescending(h => VendorRank(h.HardwareType))
           .ThenByDescending(h => h.Sensors.Any(s => s.SensorType == SensorType.Temperature))
           .ThenByDescending(DedicatedMemory)
           .FirstOrDefault();

    private static int VendorRank(HardwareType t) => t switch
    {
        HardwareType.GpuNvidia => 3,
        HardwareType.GpuAmd => 2,
        HardwareType.GpuIntel => 1,
        _ => 0,
    };

    private static float DedicatedMemory(IHardware gpu) =>
        gpu.Sensors.Where(s => s.SensorType == SensorType.SmallData &&
                               (s.Name.Equals("GPU Memory Total", StringComparison.OrdinalIgnoreCase) ||
                                s.Name.Equals("D3D Dedicated Memory Total", StringComparison.OrdinalIgnoreCase)))
                   .Select(s => s.Value ?? 0f)
                   .DefaultIfEmpty(0f)
                   .Max();

    private static GpuSensors SelectGpuSensors(IHardware gpu)
    {
        var temps = Of(gpu, SensorType.Temperature);
        var temp = ByName(temps, "GPU Core")
            ?? temps.FirstOrDefault(s => s.Name.Contains("Core", StringComparison.OrdinalIgnoreCase))
            ?? temps.FirstOrDefault(s => !s.Name.Contains("Hot Spot", StringComparison.OrdinalIgnoreCase) &&
                                         !s.Name.Contains("Memory", StringComparison.OrdinalIgnoreCase) &&
                                         !s.Name.Contains("Junction", StringComparison.OrdinalIgnoreCase));

        var loads = Of(gpu, SensorType.Load);
        var load = ByName(loads, "GPU Core") ?? ByName(loads, "D3D 3D");

        // Values in MB. Prefer the card's own counters, fall back to what Windows (D3D) reports.
        var data = Of(gpu, SensorType.SmallData);
        var used = ByName(data, "GPU Memory Used") ?? ByName(data, "D3D Dedicated Memory Used");
        var total = used?.Name.StartsWith("D3D", StringComparison.OrdinalIgnoreCase) == true
            ? ByName(data, "D3D Dedicated Memory Total")
            : ByName(data, "GPU Memory Total");

        return new GpuSensors(temp, load, used, total);
    }

    private static ISensor? SelectCpuTemp(IHardware cpu)
    {
        var temps = Of(cpu, SensorType.Temperature);
        return ByName(temps, "CPU Package")
            ?? ByName(temps, "Core (Tctl/Tdie)")
            ?? ByName(temps, "Core (Tdie)")
            ?? ByName(temps, "Core (Tctl)")
            ?? temps.FirstOrDefault(s => s.Name.Contains("Package", StringComparison.OrdinalIgnoreCase))
            ?? ByName(temps, "Core Max")
            ?? ByName(temps, "Core Average")
            ?? temps.FirstOrDefault(s => s.Name.StartsWith("CPU Core", StringComparison.OrdinalIgnoreCase))
            ?? temps.FirstOrDefault(s => !s.Name.Contains("Distance", StringComparison.OrdinalIgnoreCase));
    }

    private static List<ISensor> Of(IHardware hw, SensorType type) =>
        hw.Sensors.Where(s => s.SensorType == type).ToList();

    private static ISensor? ByName(List<ISensor> sensors, string name) =>
        sensors.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    // ---- reading ---------------------------------------------------------------------------

    private static void TryUpdate(IHardware hw)
    {
        try { hw.Update(); }
        catch { /* a failed device read just yields "—" for that value */ }
    }

    /// <summary>Rejects missing, NaN and physically implausible values so we never show a fake 0 °C.</summary>
    private static float? ValidTemp(float? v) =>
        v is float f && !float.IsNaN(f) && f > 0f && f < 150f ? f : null;

    private static float? ValidPercent(float? v) =>
        v is float f && !float.IsNaN(f) && f >= 0f && f <= 100f ? f : null;

    /// <summary>
    /// Total CPU load since the previous read, from GetSystemTimes: works without admin rights
    /// and costs nothing. The first call has no previous sample and returns null.
    /// </summary>
    private float? CpuLoad()
    {
        if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
            return null;
        ulong idle = ToUlong(idleFt), total = ToUlong(kernelFt) + ToUlong(userFt); // kernel time includes idle

        float? load = null;
        if (_lastTotal != 0 && total > _lastTotal)
        {
            double busy = (total - _lastTotal) - (double)(idle - _lastIdle);
            load = (float)Math.Clamp(busy * 100.0 / (total - _lastTotal), 0, 100);
        }
        _lastIdle = idle;
        _lastTotal = total;
        return load;
    }

    private static ulong ToUlong(System.Runtime.InteropServices.ComTypes.FILETIME ft) =>
        ((ulong)(uint)ft.dwHighDateTime << 32) | (uint)ft.dwLowDateTime;

    /// <summary>Physical RAM in use and installed, in MB (as Windows counts it).</summary>
    private static (double? Used, double? Total) Memory()
    {
        var status = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref status) || status.ullTotalPhys == 0)
            return (null, null);
        const double MB = 1024.0 * 1024.0;
        return ((status.ullTotalPhys - status.ullAvailPhys) / MB, status.ullTotalPhys / MB);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(
        out System.Runtime.InteropServices.ComTypes.FILETIME idle,
        out System.Runtime.InteropServices.ComTypes.FILETIME kernel,
        out System.Runtime.InteropServices.ComTypes.FILETIME user);
}
