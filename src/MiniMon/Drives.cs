using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace MiniMon;

/// <summary>A drive in the PC, as Windows describes it. Its serial number isn't among that: MiniMon doesn't take it.</summary>
/// <param name="Number">Windows' own for it, as in Disk Management.</param>
/// <param name="Vendor">Mostly empty, or what it's connected with ("ATA", "NVMe").</param>
/// <param name="Product">The model, as its maker wrote it into it: "Samsung SSD 990 PRO 2TB", "WDC WD10EZEX-08WN4A0".</param>
/// <param name="Bus">How it's connected (see <see cref="Drives.Nvme"/>).</param>
/// <param name="Spins">Whether it's a hard disk; null if it doesn't say.</param>
/// <param name="Bytes">How much goes on it.</param>
/// <param name="Letters">Of what's on it: "C", or "DE".</param>
internal sealed record Drive(int Number, string Vendor, string Product, int Bus, bool? Spins, long Bytes, string Letters)
{
    /// <summary>Whether it says how warm it is.</summary>
    public bool HasTemperature { get; init; } = true;

    public bool IsHardDisk => Spins ?? Regex.IsMatch(Product, @"^(WDC? ?)?WD\d{2,4}[A-Z]{2}|^ST\d{3,}[A-Z]{2}|^(TOSHIBA )?(HDW|DT01|MQ0)|^(HGST|Hitachi)\b", RegexOptions.IgnoreCase);

    /// <summary>"SSD C:", "HDD D: E:", or just "SSD" with nothing on it that has a letter.</summary>
    internal string Kind => $"{(IsHardDisk ? "HDD" : "SSD")} {string.Join(' ', Letters.Take(2).Select(l => l + ":"))}{(Letters.Length > 2 ? "…" : "")}".TrimEnd();
}

/// <summary>The same thing for each of the drives that are shown; compared by what's in it.</summary>
internal readonly record struct PerDrive<T>(T First, T Second, T Third, T Fourth)
{
    public T this[int drive] => drive switch { 0 => First, 1 => Second, 2 => Third, _ => Fourth };
    public static PerDrive<T> Of(Func<int, T> of) => new(of(0), of(1), of(2), of(3));
}

/// <summary>One drive's values: °C, percent of the time it had something to do, and how much is on it.</summary>
internal readonly record struct DriveReading(float? Temp, float? Load, double? UsedMB, double? TotalMB)
{
    /// <summary>Percent.</summary>
    public float? Full => UsedMB is double used && TotalMB is > 0 and double total ? (float)(used * 100 / total) : null;
}

/// <summary>
/// The drives that are built into the PC, up to four of them, and which texts and boxes are theirs: each has its own, in the same order.
/// What's asked of them is what they tell about themselves. That needs no administrator's rights, and nothing that's stored on them is read.
/// </summary>
internal static class Drives
{
    public const int Most = 4;

    // How a drive can be connected, as Windows counts.
    public const int Nvme = 17, Sata = 11, Raid = 8;
    private static readonly int[] BuiltIn = { 1 /* SCSI: what some makers' drivers say */, 3 /* ATA */, Raid, 10 /* SAS */, Sata, 12 /* SD */, 13 /* eMMC */, Nvme, 19 /* UFS */ };

    private static readonly Lazy<IReadOnlyList<Drive>> Found = new(() => Choose(Find(), Path.GetPathRoot(Environment.SystemDirectory)?[..1] ?? "C"));

    /// <summary>This PC's, the one with Windows on it first. They're looked for once: one that's built in doesn't come while the PC is on.</summary>
    public static IReadOnlyList<Drive> All => Instead ?? Found.Value;

    /// <summary>Other drives than this PC's, for the tests.</summary>
    internal static IReadOnlyList<Drive>? Instead { get; set; }

    /// <summary>Those that are shown. A USB stick isn't, nor what only passes for a drive: a virtual one, or several that are joined.</summary>
    internal static IReadOnlyList<Drive> Choose(IEnumerable<Drive> all, string windows) => all
        .Where(d => BuiltIn.Contains(d.Bus) && d.Bytes > 0 && !Regex.IsMatch($"{d.Vendor} {d.Product}", @"\b(virtual|vmware|vbox|virtualbox|qemu|xen|msft|storage space|raid|array|volume|logical|optane memory)\b", RegexOptions.IgnoreCase))
        .OrderByDescending(d => d.Letters.Contains(windows, StringComparison.OrdinalIgnoreCase)).ThenBy(d => d.IsHardDisk ? 2 : d.Bus == Nvme ? 0 : 1)
        .ThenByDescending(d => d.Bytes).ThenBy(d => d.Number).Take(Most).ToList();

    /// <summary>What a drive is called if not by its product: "SSD C:". Those that would be called the same are numbered.</summary>
    public static string TitleOf(int drive)
    {
        string kind = All[drive].Kind;
        return All.Count(d => d.Kind == kind) == 1 ? kind : $"{kind} {All.Take(drive + 1).Count(d => d.Kind == kind)}";
    }

    // ---- whose a text or a box is ----------------------------------------------------------

    private const int Texts = LookColor.Drive2Label - LookColor.Drive1Label, Items = GridItem.Drive2Name - GridItem.Drive1Name;

    public static bool Has(LookColor what) => what is >= LookColor.Drive1Label and <= LookColor.Drive4Free;
    public static bool Has(GridItem item) => item is >= GridItem.Drive1Name and <= GridItem.Drive4Picture;

    /// <summary>Which drive it's about, from 0.</summary>
    public static int Of(LookColor what) => (what - LookColor.Drive1Label) / Texts;
    public static int Of(GridItem item) => (item - GridItem.Drive1Name) / Items;

    /// <summary>The same of the first drive: what kind of text it is.</summary>
    public static LookColor Kind(LookColor what) => Has(what) ? LookColor.Drive1Label + (what - LookColor.Drive1Label) % Texts : what;
    public static GridItem Kind(GridItem item) => Has(item) ? GridItem.Drive1Name + (item - GridItem.Drive1Name) % Items : item;

    /// <summary>The same as the first drive's, of another.</summary>
    public static LookColor At(LookColor first, int drive) => first + drive * Texts;
    public static GridItem At(GridItem first, int drive) => first + drive * Items;

    // ---- which there are -------------------------------------------------------------------

    private const uint QueryProperty = 0x002D1400, Geometry = 0x000700A0, Performance = 0x00070020, VolumeExtents = 0x00560000;
    private const int AboutTheDrive = 0, SeekPenalty = 7, Protocol = 50, Temperatures = 52;
    private const int Numbers = 32; // as far as it's looked for them

    private static List<Drive> Find()
    {
        var letters = Letters();
        var found = new List<Drive>();
        for (int i = 0; i < Numbers; i++)
        {
            using var drive = Open(i);
            // STORAGE_DEVICE_DESCRIPTOR: whether it can be taken out at 10, where its vendor's and its model's names are at 12 and 16, how it's connected at 28.
            if (drive.IsInvalid || Ask(drive, QueryProperty, Property(AboutTheDrive), 1024) is not { } about || about[10] != 0)
                continue;
            string Text(int at) => BitConverter.ToInt32(about, at) is > 0 and < 1024 and var from ? Encoding.ASCII.GetString(about, from, Math.Max(0, Array.IndexOf(about, (byte)0, from) - from)).Trim() : "";
            bool? spins = Ask(drive, QueryProperty, Property(SeekPenalty), 64) is { } seek ? seek[8] != 0 : null;
            long bytes = Ask(drive, Geometry, [], 256) is { } geometry ? BitConverter.ToInt64(geometry, 24) : 0;
            found.Add(new Drive(i, Text(12), Text(16), BitConverter.ToInt32(about, 28), spins, bytes, letters.GetValueOrDefault(i, "")) { HasTemperature = !IsAwake(drive) || TemperatureOf(drive) is not null });
        }
        return found;
    }

    /// <summary>The letters of what's on each drive, by its number. What's spread over several drives counts for the first.</summary>
    private static Dictionary<int, string> Letters()
    {
        var letters = new Dictionary<int, string>();
        foreach (string root in Environment.GetLogicalDrives().Order(StringComparer.OrdinalIgnoreCase))
        {
            if (GetDriveTypeW(root) != 3 /* fixed */)
                continue;
            using var volume = CreateFileW($@"\\.\{root[..2]}", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (!volume.IsInvalid && Ask(volume, VolumeExtents, [], 1024) is { } extents && BitConverter.ToInt32(extents, 0) > 0)
                letters[BitConverter.ToInt32(extents, 8)] = letters.GetValueOrDefault(BitConverter.ToInt32(extents, 8), "") + root[..1].ToUpperInvariant();
        }
        return letters;
    }

    // ---- what they say ---------------------------------------------------------------------

    internal static SafeFileHandle Open(int number) => CreateFileW($@"\\.\PhysicalDrive{number}", 0 /* no access to what's on it */, 3 /* shared */, IntPtr.Zero, 3 /* existing */, 0, IntPtr.Zero);

    /// <summary>The warmest of all drives, also those that aren't shown, °C; null if none says.</summary>
    public static float? Warmest()
    {
        float? warmest = null;
        for (int i = 0; i < Numbers; i++)
        {
            using var drive = Open(i);
            if (!drive.IsInvalid && IsAwake(drive) && TemperatureOf(drive) is float t && (warmest is null || t > warmest))
                warmest = t;
        }
        return warmest;
    }

    /// <summary>Whether a hard disk is turning. One that sleeps isn't asked for anything: that could wake it.</summary>
    internal static bool IsAwake(SafeFileHandle drive) => !GetDevicePowerState(drive, out bool on) || on;

    internal static float? TemperatureOf(SafeFileHandle drive)
    {
        // STORAGE_TEMPERATURE_DATA_DESCRIPTOR: 24 bytes, with the number of sensors at 12; then 16 bytes for each, with its temperature at 2. The first is the drive as a whole.
        float? t = Ask(drive, QueryProperty, Property(Temperatures), 512) is { } answer && BitConverter.ToUInt16(answer, 12) > 0 ? BitConverter.ToInt16(answer, 24 + 2) : HealthReport(drive);
        return t is > 0 and < 120 ? t : null;
    }

    /// <summary>
    /// The temperature from an NVMe drive's own health report: not all of them answer Windows' question (Kingston's KC3000, for one).
    /// STORAGE_PROPERTY_QUERY with STORAGE_PROTOCOL_SPECIFIC_DATA; the report comes back in the same place, with the temperature in kelvins at 1.
    /// </summary>
    private static float? HealthReport(SafeFileHandle drive)
    {
        const int head = 8, specific = 40, report = 512;
        var query = new byte[head + specific + report];
        foreach (var (at, value) in new[] { (0, Protocol), (head, 3 /* NVMe */), (head + 4, 2 /* a report */), (head + 8, 2 /* on its health */), (head + 16, specific), (head + 20, report) })
            BitConverter.TryWriteBytes(query.AsSpan(at), value);
        if (Ask(drive, QueryProperty, query, query.Length) is not { } answer || BitConverter.ToInt32(answer, head + 16) is not (>= specific and <= specific + 64 and var from))
            return null;
        return BitConverter.ToUInt16(answer, head + from + 1) - 273;
    }

    /// <summary>How long it had nothing to do, and since when it's been counting: Windows' own counters.</summary>
    internal static (long Idle, long Total)? TimesOf(SafeFileHandle drive) =>
        Ask(drive, Performance, [], 128) is { } p ? (BitConverter.ToInt64(p, 32), BitConverter.ToInt64(p, 56)) : null; // DISK_PERFORMANCE

    /// <summary>What's on it that has a letter, and how much would go on that, MB.</summary>
    internal static (double Used, double Total)? SpaceOf(string letters)
    {
        double used = 0, total = 0;
        const double MB = 1024 * 1024;
        foreach (char letter in letters)
            if (GetDiskFreeSpaceExW($@"{letter}:\", out _, out ulong all, out ulong free))
                (used, total) = (used + (all - free) / MB, total + all / MB);
        return total > 0 ? (used, total) : null;
    }

    private static byte[] Property(int id)
    {
        var query = new byte[12];
        BitConverter.TryWriteBytes(query, id);
        return query;
    }

    private static byte[]? Ask(SafeFileHandle device, uint code, byte[] question, int room)
    {
        var answer = new byte[room];
        question.CopyTo(answer, 0); // what's asked for a report goes where the answer comes
        return DeviceIoControl(device, code, question, question.Length, answer, room, out _, IntPtr.Zero) ? answer : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDevicePowerState(SafeFileHandle device, [MarshalAs(UnmanagedType.Bool)] out bool on);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetDriveTypeW(string root);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceExW(string root, out ulong freeForUser, out ulong total, out ulong free);
}

/// <summary>Reads the drives that are shown somewhere: how busy they are every time, how warm and how full now and then.</summary>
internal sealed class DriveSensors
{
    private const long SlowMs = 10_000;

    private readonly (long Idle, long Total)?[] _times = new (long, long)?[Drives.Most];
    private readonly DriveReading[] _last = new DriveReading[Drives.Most];
    private readonly long[] _next = new long[Drives.Most]; // Environment.TickCount64 from which its temperature and space are read again

    /// <param name="wanted">Which of <see cref="Drives.All"/>, a bit for each.</param>
    public PerDrive<DriveReading> Read(int wanted)
    {
        if (wanted == 0)
        {
            Array.Clear(_next);
            return default;
        }
        long now = Environment.TickCount64;
        for (int i = 0; i < Drives.Most; i++)
        {
            bool isWanted = (wanted >> i & 1) != 0 && i < Drives.All.Count;
            if (!isWanted)
                _next[i] = 0; // shown again, it has all its values at once
            _last[i] = isWanted ? Read(i, Drives.All[i], now) : default;
        }
        return PerDrive<DriveReading>.Of(i => _last[i]);
    }

    private DriveReading Read(int i, Drive drive, long now)
    {
        using var handle = Drives.Open(drive.Number);
        if (handle.IsInvalid)
        {
            _next[i] = 0;
            return default;
        }
        var before = _times[i];
        _times[i] = Drives.TimesOf(handle);
        float? load = before is var (idle, total) && _times[i] is var (idleNow, totalNow) && totalNow > total ? (float)Math.Clamp(100 - (idleNow - idle) * 100.0 / (totalNow - total), 0, 100) : null;
        if (now < _next[i])
            return _last[i] with { Load = load };
        _next[i] = now + SlowMs;
        var space = Drives.SpaceOf(drive.Letters);
        return new DriveReading(Drives.IsAwake(handle) ? Drives.TemperatureOf(handle) : null, load, space?.Used, space?.Total);
    }
}
