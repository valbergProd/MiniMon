using System.Globalization;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// How much of the graphics card's own memory each process uses, from the same Windows counters as Task
/// Manager's "Dedicated GPU memory". Only open while the process list is. Not thread-safe: use from the sensor
/// thread only.
/// </summary>
internal sealed class GpuProcessMemory : IDisposable
{
    private const string CounterPath = @"\GPU Process Memory(*)\Dedicated Usage";
    private const uint PdhFmtLarge = 0x00000400;

    private IntPtr _query;
    private readonly IntPtr _counter;
    private readonly string _luid;
    private byte[] _buffer = new byte[64 * 1024];

    private GpuProcessMemory(IntPtr query, IntPtr counter, string luid) => (_query, _counter, _luid) = (query, counter, luid);

    /// <summary>For the graphics adapter MiniMon watches; null when there are no such counters.</summary>
    public static GpuProcessMemory? TryOpen(string gpuName)
    {
        try
        {
            if (GpuEngineLoad.FindAdapterLuid(gpuName) is not string luid || GpuEngineLoad.PdhOpenQuery(null, IntPtr.Zero, out var query) != 0)
                return null;
            if (GpuEngineLoad.PdhAddEnglishCounter(query, CounterPath, IntPtr.Zero, out var counter) == 0)
                return new GpuProcessMemory(query, counter, luid);
            GpuEngineLoad.PdhCloseQuery(query);
        }
        catch { /* not there, then */ }
        return null;
    }

    /// <summary>Bytes by process ID, of those that use any; null if it can't be read.</summary>
    public Dictionary<int, long>? Read()
    {
        if (_query == IntPtr.Zero || GpuEngineLoad.PdhCollectQueryData(_query) != 0)
            return null;
        var handle = default(GCHandle);
        try
        {
            uint count;
            while (true)
            {
                uint size = (uint)_buffer.Length;
                handle = GCHandle.Alloc(_buffer, GCHandleType.Pinned);
                int status = GpuEngineLoad.PdhGetFormattedCounterArray(_counter, PdhFmtLarge, ref size, out count, handle.AddrOfPinnedObject());
                if (status == 0)
                    break;
                handle.Free();
                if (status != GpuEngineLoad.PdhMoreData)
                    return null;
                _buffer = new byte[Math.Max(size, (uint)_buffer.Length * 2) + 16 * 1024];
            }
            var used = new Dictionary<int, long>();
            for (int i = 0; i < count; i++)
            {
                // Name pointer, then { status, padding, long }; the name is "pid_1234_luid_0x..._0x..._phys_0".
                IntPtr item = handle.AddrOfPinnedObject() + i * 24;
                if (Marshal.ReadInt32(item, 8) is not (0 or 1) || Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) is not string name)
                    continue; // the process has just ended
                int luidAt = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
                if (luidAt < 5 || string.Compare(name, luidAt + 1, _luid, 0, _luid.Length, StringComparison.OrdinalIgnoreCase) != 0
                    || !int.TryParse(name.AsSpan(4, luidAt - 4), NumberStyles.None, CultureInfo.InvariantCulture, out int pid))
                    continue;
                used[pid] = used.GetValueOrDefault(pid) + Marshal.ReadInt64(item, 16);
            }
            return used;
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
            GpuEngineLoad.PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }
}
