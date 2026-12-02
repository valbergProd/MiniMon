using System.Globalization;

namespace MiniMon;

/// <summary>
/// Test-only temperature override: reads "gpu=95", "cpu=93", "ram=50" lines from heat-test.txt next to
/// the exe on every poll. A missing file or line keeps the real reading.
/// </summary>
internal static class HeatTest
{
    public static Readings Apply(Readings r)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "heat-test.txt");
        if (!File.Exists(file))
            return r;
        try
        {
            foreach (var line in File.ReadAllLines(file))
            {
                var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
                if (parts.Length != 2 || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var t))
                    continue;
                r = parts[0].ToLowerInvariant() switch
                {
                    "gpu" => r with { GpuTemp = t },
                    "cpu" => r with { CpuTemp = t },
                    "ram" => r with { RamTemp = t },
                    _ => r,
                };
            }
        }
        catch
        {
            // Being rewritten by the test script: keep the real reading this time.
        }
        return r;
    }
}
