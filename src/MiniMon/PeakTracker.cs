using System.Globalization;

namespace MiniMon;

/// <summary>Highest temperatures in the chosen period. Null = no reading in that time.</summary>
internal readonly record struct Peaks(float? Gpu, float? Cpu, float? Ram);

/// <summary>
/// Tracks the highest GPU, CPU and RAM temperature per 10-minute slot for the last 24 hours (144
/// slots per sensor), so a "last N hours" peak costs a few comparisons per poll and no growing
/// history. The period is whole slots: it covers the current slot plus the ones before it, so the
/// window is accurate to 10 minutes. Saved to %APPDATA%\MiniMon\peaks.ini once an hour and on exit,
/// so a restart keeps the peaks. Not thread-safe: use from the sensor thread only.
/// </summary>
internal sealed class PeakTracker
{
    private const int SlotSeconds = 600;
    private const int SlotsPerHour = 3600 / SlotSeconds;
    private const int Slots = 24 * SlotsPerHour; // the longest period offered
    private static readonly string[] Names = { "GPU", "CPU", "RAM" };

    // Per series: the slot number (Unix time / 10 min) each ring entry belongs to, and its highest value.
    private readonly long[][] _slot = { new long[Slots], new long[Slots], new long[Slots] };
    private readonly float[][] _max = { new float[Slots], new float[Slots], new float[Slots] };
    private long _savedHour;

    private static string FilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniMon", "peaks.ini");

    private static long NowSlot => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / SlotSeconds;

    /// <summary>
    /// Adds this poll's temperatures and returns the peaks over the last <paramref name="hours"/>
    /// (1–24); saves when a new hour has started.
    /// </summary>
    public Peaks Record(Readings r, int hours)
    {
        long now = NowSlot;
        Add(0, r.GpuTemp, now);
        Add(1, r.CpuTemp, now);
        Add(2, r.RamTemp, now);
        if (now / SlotsPerHour != _savedHour)
            Save();
        int span = Math.Clamp(hours, 1, 24) * SlotsPerHour;
        return new Peaks(Peak(0, now, span), Peak(1, now, span), Peak(2, now, span));
    }

    private void Add(int series, float? value, long now)
    {
        if (value is not float v)
            return;
        int i = (int)(now % Slots);
        if (_slot[series][i] != now)
        {
            _slot[series][i] = now; // entry held a slot that is 24 h old (or nothing): start over
            _max[series][i] = v;
        }
        else if (v > _max[series][i])
        {
            _max[series][i] = v;
        }
    }

    private float? Peak(int series, long now, int span)
    {
        float? peak = null;
        for (int i = 0; i < Slots; i++)
            if (_slot[series][i] > now - span && _slot[series][i] <= now && (peak is null || _max[series][i] > peak))
                peak = _max[series][i];
        return peak;
    }

    public static PeakTracker Load()
    {
        var tracker = new PeakTracker();
        try
        {
            if (!File.Exists(FilePath))
                return tracker;
            long now = NowSlot;
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var parts = line.Split('=', 2);
                int series = Array.IndexOf(Names, parts[0]);
                if (series < 0 || parts.Length != 2)
                    continue;
                // "slot:value;slot:value;..." (slot = Unix time / 10 min). Anything older than 24 h is dropped.
                foreach (var entry in parts[1].Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var sv = entry.Split(':');
                    if (sv.Length == 2 &&
                        long.TryParse(sv[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var slot) &&
                        float.TryParse(sv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var value) &&
                        slot > now - Slots && slot <= now)
                    {
                        int i = (int)(slot % Slots);
                        tracker._slot[series][i] = slot;
                        tracker._max[series][i] = value;
                    }
                }
            }
            tracker._savedHour = now / SlotsPerHour;
        }
        catch
        {
            // Unreadable file: start with no peaks.
        }
        return tracker;
    }

    public void Save()
    {
        long now = NowSlot;
        _savedHour = now / SlotsPerHour;
        try
        {
            var lines = new List<string>();
            for (int s = 0; s < Names.Length; s++)
            {
                var entries = Enumerable.Range(0, Slots)
                    .Where(i => _slot[s][i] > now - Slots)
                    .Select(i => FormattableString.Invariant($"{_slot[s][i]}:{_max[s][i]:0.#}"));
                lines.Add($"{Names[s]}={string.Join(';', entries)}");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, lines);
        }
        catch
        {
            // Not being able to persist peaks must never break the monitor.
        }
    }
}
