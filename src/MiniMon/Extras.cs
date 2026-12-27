using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace MiniMon;

/// <summary>The values of "Extra nerdy monitoring". Null means "not available", or not read because nobody looks at it.</summary>
internal readonly record struct ExtraReadings
{
    public float? GpuHotSpot { get; init; }
    public float? GpuMemTemp { get; init; }

    /// <summary>W, and the most the card may use.</summary>
    public float? GpuPower { get; init; }
    public float? GpuPowerLimit { get; init; }

    /// <summary>MHz, and the fastest the card can go.</summary>
    public float? GpuClock { get; init; }
    public float? GpuClockMax { get; init; }
    public float? GpuMemClock { get; init; }
    public float? GpuMemClockMax { get; init; }

    /// <summary>Percent of full speed.</summary>
    public float? GpuFan { get; init; }

    public float? CpuPower { get; init; }

    /// <summary>The fastest core's, MHz.</summary>
    public float? CpuClock { get; init; }

    /// <summary>The warmest drive's.</summary>
    public float? SsdTemp { get; init; }

    /// <summary>MB per second.</summary>
    public float? NetDown { get; init; }
    public float? NetUp { get; init; }
}

/// <summary>One of the extra values: what it's called, how it's written and how it's drawn in a graph.</summary>
/// <param name="Flag">Its bit among the readings.</param>
/// <param name="What">Its text in the look.</param>
/// <param name="Box">Itself in a frame setup's box.</param>
/// <param name="Name">In menus and lists.</param>
/// <param name="Short">Before the value, as the value has no row or column that says what it is.</param>
/// <param name="Value">Without its name.</param>
/// <param name="Widest">The largest value it has room for.</param>
/// <param name="Full">What's at the top of a graph at least; a graph goes higher if the value does.</param>
/// <param name="Read">Out of what the sensors gave; null for those the FPS meter has.</param>
/// <param name="ByValue">Colored by its value, as percent of <paramref name="Full"/>.</param>
/// <param name="IsTemperature">In °C.</param>
internal sealed record Extra(Reading Flag, LookColor What, GridItem Box, string Name, string Short, Func<float, string> Value, float Widest, float Full,
    Func<ExtraReadings, float?>? Read, bool ByValue, bool IsTemperature = false);

/// <summary>All of "Extra nerdy monitoring" (Settings → Readings): off unless chosen, and only read while it's shown somewhere.</summary>
internal static class Extras
{
    public const string Title = "Extra nerdy monitoring";

    public static readonly Extra[] All =
    {
        Temp(Reading.GpuHotSpot, LookColor.GpuHotSpot, GridItem.GpuHotSpot, "GPU hot spot", "Hot spot", r => r.GpuHotSpot),
        Temp(Reading.GpuMemTemp, LookColor.GpuMemTemp, GridItem.GpuMemTemp, "GPU memory temperature", "VRAM", r => r.GpuMemTemp),
        new(Reading.GpuPower, LookColor.GpuPower, GridItem.GpuPower, "GPU power", "GPU", Watts, 999, 300, r => r.GpuPower, ByValue: true),
        new(Reading.GpuClock, LookColor.GpuClock, GridItem.GpuClock, "GPU clock", "GPU", MHz, 3999, 2000, r => r.GpuClock, ByValue: false),
        new(Reading.GpuMemClock, LookColor.GpuMemClock, GridItem.GpuMemClock, "GPU memory clock", "VRAM", MHz, 19999, 5000, r => r.GpuMemClock, ByValue: false),
        new(Reading.GpuFan, LookColor.GpuFan, GridItem.GpuFan, "GPU fan speed", "Fan", v => $"{v:0}%", 100, 100, r => r.GpuFan, ByValue: false),
        new(Reading.CpuPower, LookColor.CpuPower, GridItem.CpuPower, "CPU power", "CPU", Watts, 999, 125, r => r.CpuPower, ByValue: true),
        new(Reading.CpuClock, LookColor.CpuClock, GridItem.CpuClock, "CPU clock (fastest core)", "CPU", MHz, 9999, 4000, r => r.CpuClock, ByValue: false),
        Temp(Reading.SsdTemp, LookColor.SsdTemp, GridItem.SsdTemp, "SSD temperature", "SSD", r => r.SsdTemp),
        new(Reading.NetDown, LookColor.NetDown, GridItem.NetDown, "Network, download", "↓", Speed, 9999, 1, r => r.NetDown, ByValue: false),
        new(Reading.NetUp, LookColor.NetUp, GridItem.NetUp, "Network, upload", "↑", Speed, 9999, 1, r => r.NetUp, ByValue: false),
        new(Reading.LowFps, LookColor.LowFps, GridItem.LowFps, "1% low FPS", "1% low", v => $"{v:0} FPS", 999, 60, null, ByValue: false),
        new(Reading.FrameTime, LookColor.FrameTime, GridItem.FrameTime, "Frame time", "Frame", v => $"{v:0.0} ms", 999.9f, 20, null, ByValue: false),
    };

    private static Extra Temp(Reading flag, LookColor what, GridItem box, string name, string shortName, Func<ExtraReadings, float?> read) =>
        new(flag, what, box, name, shortName, c => ValueFormat.Temperature(c, 0), 100, 100, read, ByValue: true, IsTemperature: true);

    private static string Watts(float v) => $"{v:0} W";
    private static string MHz(float v) => $"{v:0} MHz";
    /// <summary>In KB below 1 MB, or what's usual when nothing is being downloaded would be just 0.0.</summary>
    private static string Speed(float v) => v * 1024 < 999.5f ? $"{v * 1024:0} KB/s" : v < 99.95f ? $"{v:0.0} MB/s" : $"{v:0} MB/s";

    public static Extra? Of(LookColor what) => what >= LookColor.GpuHotSpot ? Array.Find(All, e => e.What == what) : null;

    /// <summary>Whether something in a frame setup's box is one of them.</summary>
    public static bool Has(GridItem item) => item is >= GridItem.GpuHotSpot and <= GridItem.FrameTime;

    /// <summary>Those that come from the FPS meter, which then has to run.</summary>
    public const Reading FromFrames = Reading.LowFps | Reading.FrameTime;

    /// <summary>The formats: with what it is, and just the value.</summary>
    public static string Text(Extra extra, float? value, int format)
    {
        string text = value is float v ? extra.Value(v) : View.Missing;
        return format == 0 ? $"{extra.Short} {text}" : text;
    }

    public const int Formats = 2;

    /// <summary>The value as it's shown, with its tone: how much of what's most for the part, or °C.</summary>
    public static Display Show(Extra extra, float? value, float? most, int format) =>
        new(Text(extra, value, format), value is not float v ? Tone.Missing
            : extra.ByValue ? View.Threshold((int)MathF.Round(v * 100 / Math.Max(1, most ?? extra.Full)))
            : Tone.Normal);

    /// <summary>The most a value can be, if the part says so.</summary>
    public static float? MostOf(LookColor what, in ExtraReadings r) => what switch
    {
        LookColor.GpuPower => r.GpuPowerLimit,
        LookColor.GpuClock => r.GpuClockMax,
        LookColor.GpuMemClock => r.GpuMemClockMax,
        _ => null,
    };
}

/// <summary>What the extra values show, one per <see cref="Extras.All"/>; compared by what's in it, as <see cref="View"/> is.</summary>
internal readonly struct ExtraDisplays : IEquatable<ExtraDisplays>
{
    private readonly Display[]? _items;

    private ExtraDisplays(Display[] items) => _items = items;

    public static ExtraDisplays From(in ExtraReadings readings, IReadOnlyDictionary<LookColor, int> formats)
    {
        var items = new Display[Extras.All.Length];
        for (int i = 0; i < items.Length; i++)
        {
            var extra = Extras.All[i];
            items[i] = Extras.Show(extra, extra.Read?.Invoke(readings), Extras.MostOf(extra.What, readings), formats.GetValueOrDefault(extra.What));
        }
        return new ExtraDisplays(items);
    }

    public Display this[int index] => _items is null ? Extras.Show(Extras.All[index], null, null, 0) : _items[index];

    /// <summary>The same with one of them changed.</summary>
    public ExtraDisplays With(LookColor what, Display display)
    {
        var items = new Display[Extras.All.Length];
        for (int i = 0; i < items.Length; i++)
            items[i] = Extras.All[i].What == what ? display : this[i];
        return new ExtraDisplays(items);
    }

    public bool Equals(ExtraDisplays other) => ReferenceEquals(_items, other._items)
        || (_items is not null && other._items is not null && _items.AsSpan().SequenceEqual(other._items));

    public override bool Equals(object? other) => other is ExtraDisplays d && Equals(d);

    public override int GetHashCode() => _items is null ? 0 : _items[0].GetHashCode();
}

/// <summary>
/// How much goes through the network connection the PC uses: the adapters that are up and lead
/// somewhere, so a virtual one on top of a real one isn't counted twice.
/// </summary>
internal sealed class NetworkSpeed
{
    private const long FindEveryMs = 30_000;

    private readonly List<(NetworkInterface Adapter, long Received, long Sent)> _adapters = new();
    private long _foundAt, _readAt;

    /// <summary>MB per second since the last time; null the first time.</summary>
    public (float? Down, float? Up) Read()
    {
        long now = Environment.TickCount64;
        if (_foundAt == 0 || now - _foundAt > FindEveryMs)
            Find(now);

        double seconds = (now - _readAt) / 1000.0;
        bool known = _readAt != 0 && seconds is > 0.1 and < 60;
        _readAt = now;
        long down = 0, up = 0;
        for (int i = 0; i < _adapters.Count; i++)
        {
            var (adapter, received, sent) = _adapters[i];
            try
            {
                var s = adapter.GetIPStatistics();
                if (received >= 0)
                {
                    down += Math.Max(0, s.BytesReceived - received);
                    up += Math.Max(0, s.BytesSent - sent);
                }
                _adapters[i] = (adapter, s.BytesReceived, s.BytesSent);
            }
            catch (NetworkInformationException)
            {
                _foundAt = 0; // it's gone: look again
            }
        }
        const double MB = 1024 * 1024;
        return known && _adapters.Count > 0 ? ((float)(down / MB / seconds), (float)(up / MB / seconds)) : (null, null);
    }

    private void Find(long now)
    {
        _foundAt = now;
        try
        {
            var before = _adapters.ToDictionary(a => a.Adapter.Id, a => (a.Received, a.Sent));
            var found = NetworkInterface.GetAllNetworkInterfaces()
                .Where(a => a.OperationalStatus == OperationalStatus.Up
                    && a.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp)
                    && a.GetIPProperties().GatewayAddresses.Any(g => !g.Address.Equals(System.Net.IPAddress.Any)))
                .Select(a => before.TryGetValue(a.Id, out var b) ? (a, b.Received, b.Sent) : (a, -1L, -1L)).ToList();
            _adapters.Clear();
            _adapters.AddRange(found);
        }
        catch (NetworkInformationException)
        {
            _adapters.Clear();
        }
    }
}

/// <summary>
/// The temperature the drives report to Windows. It only asks for what the drive tells about itself:
/// no administrator rights, and nothing on the drive is read.
/// </summary>
internal static class DriveTemperature
{
    private const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
    private const int StorageDeviceTemperatureProperty = 52;
    private const int MostDrives = 16;

    /// <summary>The warmest drive's, °C; null if none says.</summary>
    public static float? Warmest()
    {
        float? warmest = null;
        for (int i = 0; i < MostDrives; i++)
        {
            if (Of(i) is float t && (warmest is null || t > warmest))
                warmest = t;
        }
        return warmest;
    }

    private static float? Of(int drive)
    {
        using var handle = CreateFileW($@"\\.\PhysicalDrive{drive}", 0 /* no access to what's on it */, 3 /* shared */, IntPtr.Zero, 3 /* existing */, 0, IntPtr.Zero);
        if (handle.IsInvalid)
            return null;
        var query = new byte[12];
        BitConverter.TryWriteBytes(query, StorageDeviceTemperatureProperty);
        var answer = new byte[512];
        if (!DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, query, query.Length, answer, answer.Length, out int size, IntPtr.Zero))
            return null;

        // STORAGE_TEMPERATURE_DATA_DESCRIPTOR: 24 bytes, with the number of sensors at 12; then 16
        // bytes for each, with its temperature at 2. The first is the drive as a whole.
        int sensors = BitConverter.ToUInt16(answer, 12);
        if (sensors == 0 || size < 24 + 16)
            return null;
        short t = BitConverter.ToInt16(answer, 24 + 2);
        return t is > 0 and < 120 ? t : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);
}
