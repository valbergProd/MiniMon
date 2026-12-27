using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// GPU load the way Task Manager shows it: Windows' "GPU Engine" performance counters give each
/// process's use of each engine (3D, copy, video encode, ...); summing the processes per engine and
/// taking the busiest engine gives Task Manager's GPU %. Only the counters of the selected graphics
/// adapter are used, found through DXGI. NVML's "utilization" is a different metric (the share of
/// time any work ran on the GPU) and reads much higher, often 100% at partial load.
/// Not thread-safe: use from the sensor thread only.
/// </summary>
internal sealed class GpuEngineLoad : IDisposable
{
    private const string CounterPath = @"\GPU Engine(*)\Utilization Percentage";
    internal const uint PdhFmtDouble = 0x00000200, PdhFmtNoCap100 = 0x00008000;
    internal const int PdhMoreData = unchecked((int)0x800007D2);

    private IntPtr _query;
    private IntPtr _counter;
    private readonly string _luid; // "luid_0x0000ABCD_0x00001234", as in the counter instance names
    private byte[] _buffer = new byte[256 * 1024];
    private readonly Dictionary<string, double> _engines = new();
    private long _lastCollect = Environment.TickCount64;
    private float? _last;

    /// <summary>Engines seen in the last read (for diagnostics).</summary>
    public int EngineCount { get; private set; }

    private GpuEngineLoad(IntPtr query, IntPtr counter, string luid)
    {
        _query = query;
        _counter = counter;
        _luid = luid;
    }

    /// <summary>
    /// Opens the counters for the graphics adapter called <paramref name="gpuName"/> (or, failing
    /// that, the one with the most dedicated memory). Null when the counters aren't available.
    /// </summary>
    public static GpuEngineLoad? TryOpen(string gpuName)
    {
        try
        {
            if (FindAdapterLuid(gpuName) is not string luid)
                return null;
            if (PdhOpenQuery(null, IntPtr.Zero, out var query) != 0)
                return null;
            if (PdhAddEnglishCounter(query, CounterPath, IntPtr.Zero, out var counter) != 0)
            {
                PdhCloseQuery(query);
                return null;
            }
            PdhCollectQueryData(query); // rate counters need a first sample to compare against
            return new GpuEngineLoad(query, counter, luid);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Busiest engine's utilization since the previous read, in percent (0–100). Reads less than
    /// half a second apart return the previous value: a rate over a few milliseconds is just noise.
    /// </summary>
    public float? Read()
    {
        if (Environment.TickCount64 - _lastCollect < 500)
            return _last;
        _lastCollect = Environment.TickCount64;
        return _last = Collect();
    }

    private float? Collect()
    {
        if (_query == IntPtr.Zero || PdhCollectQueryData(_query) != 0)
            return null;

        int status;
        uint size, count;
        var handle = default(GCHandle);
        try
        {
            while (true)
            {
                size = (uint)_buffer.Length;
                handle = GCHandle.Alloc(_buffer, GCHandleType.Pinned);
                status = PdhGetFormattedCounterArray(_counter, PdhFmtDouble | PdhFmtNoCap100, ref size, out count, handle.AddrOfPinnedObject());
                if (status != PdhMoreData)
                    break;
                handle.Free();
                _buffer = new byte[Math.Max(size, (uint)_buffer.Length * 2) + 16 * 1024];
            }
            if (status != 0)
                return null;

            // PDH_FMT_COUNTERVALUE_ITEM_W: name pointer, then { status, padding, double }.
            _engines.Clear();
            IntPtr items = handle.AddrOfPinnedObject();
            for (int i = 0; i < count; i++)
            {
                IntPtr item = items + i * 24;
                if (Marshal.ReadInt32(item, 8) != 0)
                    continue; // invalid value for this instance (e.g. the process just ended)
                string? name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
                if (name is null)
                    continue;
                // "pid_1234_luid_0x..._0x..._phys_0_eng_3_engtype_3D": sum all processes per engine.
                int luidAt = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                if (luidAt < 0 || string.Compare(name, luidAt, _luid, 0, _luid.Length, StringComparison.OrdinalIgnoreCase) != 0)
                    continue;
                string engine = name[luidAt..];
                double value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16));
                _engines[engine] = _engines.GetValueOrDefault(engine) + value;
            }
            EngineCount = _engines.Count;
            return _engines.Count == 0 ? 0f : (float)Math.Clamp(_engines.Values.Max(), 0, 100);
        }
        catch
        {
            return null;
        }
        finally
        {
            if (handle.IsAllocated)
                handle.Free();
        }
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero)
            PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }

    // ---- finding the adapter ---------------------------------------------------------------

    internal static string? FindAdapterLuid(string gpuName) =>
        FindAdapter(gpuName) is DXGI_ADAPTER_DESC1 d ? $"luid_0x{d.LuidHigh:X8}_0x{d.LuidLow:X8}" : null;

    /// <summary>The adapter with this name or, failing that, the one with the most memory of its own.</summary>
    internal static DXGI_ADAPTER_DESC1? FindAdapter(string gpuName)
    {
        var iid = typeof(IDXGIFactory1).GUID;
        if (CreateDXGIFactory1(ref iid, out var obj) != 0 || obj is not IDXGIFactory1 factory)
            return null;
        try
        {
            DXGI_ADAPTER_DESC1? byName = null, biggest = null;
            for (uint i = 0; factory.EnumAdapters1(i, out var adapter) == 0; i++)
            {
                try
                {
                    if (adapter.GetDesc1(out var desc) != 0 || (desc.Flags & 2) != 0) // 2 = DXGI_ADAPTER_FLAG_SOFTWARE
                        continue;
                    if (string.Equals(desc.Description.Trim(), gpuName.Trim(), StringComparison.OrdinalIgnoreCase))
                        byName ??= desc;
                    if (biggest is null || desc.DedicatedVideoMemory > biggest.Value.DedicatedVideoMemory)
                        biggest = desc;
                }
                finally
                {
                    Marshal.ReleaseComObject(adapter);
                }
            }
            return byName ?? biggest;
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIFactory1
    {
        // IDXGIObject
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        // IDXGIFactory
        void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation(); void CreateSwapChain(); void CreateSoftwareAdapter();
        // IDXGIFactory1
        [PreserveSig] int EnumAdapters1(uint index, out IDXGIAdapter1 adapter);
        [PreserveSig] int IsCurrent();
    }

    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXGIAdapter1
    {
        // IDXGIObject
        void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();
        // IDXGIAdapter
        void EnumOutputs(); void GetDesc(); void CheckInterfaceSupport();
        // IDXGIAdapter1
        [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 desc);
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object factory);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    internal static extern int PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    internal static extern int PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    internal static extern int PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    internal static extern int PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr items);

    [DllImport("pdh.dll")]
    internal static extern int PdhCloseQuery(IntPtr query);
}
