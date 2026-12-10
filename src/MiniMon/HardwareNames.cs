using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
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

    private static string Tidy(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    /// <summary>Without "(R)", "@ 3.60GHz" and so on.</summary>
    private static string Clean(string name)
    {
        name = Regex.Replace(name, @"\((R|TM|C)\)|[®™]", " ", RegexOptions.IgnoreCase);
        name = Regex.Replace(name, @"@.*$|\b\d+th Gen\b|\b\d+-Core\b|\bProcessor\b|\bCPU\b|\bwith Radeon.*$", " ", RegexOptions.IgnoreCase);
        return Tidy(name);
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

    private static string Cpu =>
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
        const uint smbios = 0x52534D42; // 'RSMB'
        int size = GetSystemFirmwareTable(smbios, 0, null, 0);
        if (size <= 8)
            return ("", "");
        var table = new byte[size];
        size = Math.Min(size, GetSystemFirmwareTable(smbios, 0, table, size));

        var brands = new List<string>();
        var parts = new List<string>();
        string type = "";
        int speed = 0;
        for (int at = 8; at + 4 <= size;) // after the table's own header
        {
            int start = at, length = table[at + 1];
            if (length < 4 || at + length > size)
                break;
            // Texts follow the structure, each ended by a 0, the last by two.
            var texts = new List<string>();
            int end = at + length;
            while (end < size && table[end] != 0)
            {
                int zero = Array.IndexOf(table, (byte)0, end, size - end);
                if (zero < 0)
                    zero = size;
                texts.Add(Encoding.ASCII.GetString(table, end, zero - end).Trim());
                end = zero + 1;
            }
            end += texts.Count == 0 ? 2 : 1;

            string TextAt(int offset)
            {
                int n = offset < length ? table[start + offset] : 0;
                return n > 0 && n <= texts.Count ? texts[n - 1] : "";
            }
            int Word(int offset) => offset + 2 <= length ? BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(start + offset)) : 0;
            if (table[at] == 17 && length >= 0x1B && Word(0x0C) != 0) // a memory module, in its slot
            {
                string brand = Tidy(Regex.Replace(TextAt(0x17), @"\(.*?\)|\b(Memory|Technology|Electronics|International|Corporation|Corp|Semiconductor|Inc|Co|Ltd)\b\.?|,", " ", RegexOptions.IgnoreCase));
                if (brand.Length > 0 && !Regex.IsMatch(brand, @"^(0x)?[0-9A-F]{4,}$|unknown|undefined|manufacturer", RegexOptions.IgnoreCase) && !brands.Contains(brand))
                    brands.Add(brand);
                string part = Tidy(TextAt(0x1A));
                if (!parts.Contains(part))
                    parts.Add(part);
                type = table[at + 0x12] switch { 0x18 => "DDR3", 0x1A => "DDR4", 0x1B => "LPDDR", 0x1C => "LPDDR2", 0x1D => "LPDDR3", 0x1E => "LPDDR4", 0x22 => "DDR5", 0x23 => "LPDDR5", _ => "" };
                int running = Word(0x20); // what it runs at, not what it could
                speed = running is > 0 and < 0xFFFF ? running : Word(0x15);
            }
            if (table[at] == 127)
                break;
            at = end;
        }

        string brief = type.Length > 0 && speed > 0 ? $"{type}-{speed}" : type;
        // The part number only if all the modules are the same.
        string number = parts.Count == 1 && !parts[0].Contains("unknown", StringComparison.OrdinalIgnoreCase) ? parts[0] : "";
        string full = Tidy($"{string.Join(" + ", brands)} {number} {brief}");
        return (full, brief.Length > 0 ? brief : full);
    }

    [DllImport("kernel32.dll")]
    private static extern int GetSystemFirmwareTable(uint provider, uint id, byte[]? buffer, int size);
}
