using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MiniMon;

/// <summary>What the PC's parts are called, as their makers do and for short ("NVIDIA GeForce RTX 4090", "RTX 4090").</summary>
internal static class HardwareNames
{
    private static string? _cpu;
    private static (string Full, string Short)? _ram;

    /// <summary>The name of the GPU, RAM or CPU (by its label), or null if it isn't known.</summary>
    /// <param name="gpu">The graphics card's, from the sensors.</param>
    public static string? Of(LookColor label, string? gpu, bool brief)
    {
        string name = label switch
        {
            LookColor.GpuLabel => brief ? ShortGpu(gpu ?? "") : Clean(gpu ?? ""),
            LookColor.CpuLabel => brief ? ShortCpu(Cpu) : Clean(Cpu),
            LookColor.RamLabel => brief ? Ram.Short : Ram.Full,
            _ => "",
        };
        return name.Length > 0 ? name : null;
    }

    // ---- shortening ------------------------------------------------------------------------

    internal static string Tidy(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    /// <summary>Without "(R)", "@ 3.60GHz" and so on.</summary>
    internal static string Clean(string name)
    {
        name = Regex.Replace(name, @"\((R|TM|C)\)|[®™]", " ", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"@.*$|\b\d+th Gen\b|\b(\d+|Dual|Triple|Quad|Six|Eight)[- ]Cores?\b|\bProcessor\b|\b[CA]PU\b|\b(with |w/|(?<=\bA\d+-\d+\w* ))\s*Radeon.*$", " ", RegexOptions.IgnoreCase);
        return Regex.Replace(Tidy(name), @"\bFX (?=-\d)", "FX"); // "AMD FX(tm)-8350"
    }

    private static string ShortGpu(string name)
    {
        name = Clean(name);
        string brief = Tidy(Regex.Replace(name, @"\b(NVIDIA|AMD|Intel|GeForce|Radeon|Graphics)\b", " ", RegexOptions.IgnoreCase));
        return brief.Length > 0 ? brief : name;
    }

    private static string ShortCpu(string name)
    {
        name = Clean(name);
        string brief = Regex.Replace(name, @"\bRyzen (\d) ", "R$1 ", RegexOptions.IgnoreCase);
        brief = Tidy(Regex.Replace(brief, @"\b(Intel|AMD|Core)\b", " ", RegexOptions.IgnoreCase));
        return brief.Length > 0 ? brief : name;
    }

    // ---- where they come from --------------------------------------------------------------

    internal static string Cpu =>
        _cpu ??= Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", null) as string ?? "";

    private static (string Full, string Short) Ram
    {
        get
        {
            if (_ram is null)
            {
                try { _ram = ReadRam(); }
                catch { _ram = ("", ""); } // whatever is wrong with the firmware's table: it's only a name
            }
            return _ram.Value;
        }
    }

    /// <summary>"Corsair CMK32GX4M2B3200C16 DDR4-3200" ("DDR4-3200" for short), from the firmware's list of memory modules.</summary>
    private static (string Full, string Short) ReadRam()
    {
        var brands = new List<string>();
        var parts = new List<string>();
        string type = "";
        int speed = 0;
        foreach (var module in Firmware.Read())
        {
            if (module.Kind != 17 || module.Data.Length < 0x1B || module.Word(0x0C) == 0) // a memory module, in its slot
                continue;
            string brand = Brand(module.Text(0x17));
            if (brand.Length > 0 && !brands.Contains(brand))
                brands.Add(brand);
            string part = Tidy(module.Text(0x1A));
            if (!parts.Contains(part))
                parts.Add(part);
            type = TypeOf(module);
            speed = SpeedOf(module);
        }

        string brief = type.Length > 0 && speed > 0 ? $"{type}-{speed}" : type;
        // The part number only if all the modules are the same.
        string number = parts.Count == 1 && !parts[0].Contains("unknown", StringComparison.OrdinalIgnoreCase) ? parts[0] : "";
        string full = Tidy($"{string.Join(" + ", brands)} {number} {brief}");
        return (full, brief.Length > 0 ? brief : full);
    }

    /// <summary>A module's maker without "Technology Corp." and so on, or "" if the firmware only has a number for it.</summary>
    internal static string Brand(string maker)
    {
        string brand = Tidy(Regex.Replace(maker, @"\(.*?\)|\b(Memory|Technology|Electronics|International|Corporation|Corp|Semiconductor|Inc|Co|Ltd)\b\.?|,", " ", RegexOptions.IgnoreCase));
        return Regex.IsMatch(brand, @"^(0x)?[0-9A-F]{4,}$|unknown|undefined|manufacturer", RegexOptions.IgnoreCase) ? "" : brand;
    }

    internal static string TypeOf(Firmware.Entry module) =>
        module.Data[0x12] switch { 0x18 => "DDR3", 0x1A => "DDR4", 0x1B => "LPDDR", 0x1C => "LPDDR2", 0x1D => "LPDDR3", 0x1E => "LPDDR4", 0x22 => "DDR5", 0x23 => "LPDDR5", _ => "" };

    internal static int SpeedOf(Firmware.Entry module)
    {
        int running = module.Word(0x20); // what it runs at, not what it could
        return running is > 0 and < 0xFFFF ? running : module.Word(0x15);
    }
}
