using System.Text.RegularExpressions;
using LibreHardwareMonitor.Hardware;

namespace MiniMon;

/// <summary>What the motherboard's own sensors say.</summary>
/// <param name="Chipset">°C; null if it doesn't say. <paramref name="Power"/> is the power stage, that makes the processor's voltage.</param>
/// <param name="Fans">The fans it has connectors for, by the sensors' names: turns a minute, or 0 if it stands still or there's none.</param>
internal sealed record BoardReading(float? Chipset, float? Power, IReadOnlyList<(string Name, float Rpm)> Fans);

/// <summary>
/// The motherboard's own sensors, from the chip on it that looks after the fans. As the CPU's temperature, that needs an
/// administrator's rights and PawnIO. It's only opened when the live motherboard is shown.
/// </summary>
internal sealed class BoardSensors : IDisposable
{
    private readonly Computer _computer = new() { IsMotherboardEnabled = true };
    private readonly List<IHardware> _chips = new();
    private readonly List<ISensor> _chipset, _power, _fans;

    /// <summary>Null if there's nothing it could say.</summary>
    public static BoardSensors? TryOpen()
    {
        BoardSensors? sensors = null;
        try
        {
            sensors = new BoardSensors();
            if (sensors._chipset.Count + sensors._power.Count + sensors._fans.Count > 0)
                return sensors;
        }
        catch { /* the library doesn't know this board's chip, or can't get to it */ }
        sensors?.Dispose();
        return null;
    }

    private BoardSensors()
    {
        try
        {
            _computer.Open();
            _chips.AddRange(_computer.Hardware.SelectMany(All));
            foreach (var chip in _chips)
                chip.Update(); // some only have their sensors after the first time
        }
        catch
        {
            Dispose();
            throw;
        }
        var all = _chips.SelectMany(c => c.Sensors).ToList();
        List<ISensor> Temperatures(Func<string, bool> isIt) => all.Where(s => s.SensorType == SensorType.Temperature && isIt(s.Name)).ToList();
        (_chipset, _power) = (Temperatures(IsChipset), Temperatures(IsPower));
        _fans = all.Where(s => s.SensorType == SensorType.Fan).DistinctBy(s => s.Name).ToList();
    }

    private static IEnumerable<IHardware> All(IHardware hardware) => hardware.SubHardware.SelectMany(All).Prepend(hardware);

    /// <summary>The makers call these differently.</summary>
    internal static bool IsChipset(string name) => Regex.IsMatch(name, @"\b(PCH|Chipset|South ?bridge)\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(name, "limit|max", RegexOptions.IgnoreCase);
    internal static bool IsPower(string name) => Regex.IsMatch(name, @"\b(VRM|MOS|MOSFET|VR T)", RegexOptions.IgnoreCase) && !Regex.IsMatch(name, "limit|max", RegexOptions.IgnoreCase);

    /// <summary>What a fan is called where people read it: "System Fan #2" is "Case fan 2".</summary>
    internal static string NameOf(string fan)
    {
        string name = Regex.Replace(fan.Replace("#", " "), @"\s+", " ").Trim();
        name = Regex.Replace(name, @"^(System|Chassis|SYS|CHA|Case)(?= |_|\d|$)", "Case", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"^(.*\bPump)( Fan)\b", "$1", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"\bFan\b", "fan");
        return name.Length == 0 ? "Fan" : char.ToUpperInvariant(name[0]) + name[1..];
    }

    public BoardReading Read()
    {
        foreach (var chip in _chips)
        {
            try { chip.Update(); }
            catch { /* the next time, then */ }
        }
        // What nothing is connected to says 0, or something that can't be.
        static float? Warm(IEnumerable<ISensor> sensors) => sensors.Select(s => s.Value).FirstOrDefault(v => v is > 5 and < 125);
        return new BoardReading(Warm(_chipset), Warm(_power), _fans.Select(f => (f.Name, f.Value is > 60 and < 20_000 and float rpm ? rpm : 0)).ToList());
    }

    public void Dispose()
    {
        try { _computer.Close(); }
        catch { /* nothing useful to do */ }
    }
}
