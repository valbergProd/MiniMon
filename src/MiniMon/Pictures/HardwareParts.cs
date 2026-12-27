using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace MiniMon;

/// <summary>One kind of memory module, from the firmware.</summary>
internal sealed record MemoryModule(string Brand, string Number, string Type, int Count, int Megabytes = 0);

/// <summary>What Windows and the firmware say about the PC, before MiniMon makes sense of it.</summary>
/// <param name="Board">Who built the graphics card (the lower half) and which of their cards it is (the upper half).</param>
internal sealed record RawHardware(string Gpu, uint Vendor, uint Device, uint Board, bool? BuiltIn, string Cpu, IReadOnlyList<MemoryModule> Memory, bool Laptop, string Maker = "", string Product = "", string Version = "");

/// <summary>Finds out what's in the PC, as exactly as a picture needs. It reads product names only: no serial numbers, and nothing leaves the PC here.</summary>
internal static class HardwareParts
{
    /// <summary>This PC's.</summary>
    /// <param name="gpu">The graphics card MiniMon shows.</param>
    public static List<HardwarePart> Read(string? gpu) => Of(ReadRaw(gpu));

    public static List<HardwarePart> Of(RawHardware raw)
    {
        var cpu = Processor(raw);
        return [Graphics(raw, cpu), Memory(raw), cpu];
    }

    // ---- Graphics ----------------------------------------------------------------------------

    private static readonly Dictionary<uint, string> Makers = new()
    {
        [0x1043] = "ASUS", [0x1462] = "MSI", [0x1458] = "Gigabyte", [0x3842] = "EVGA", [0x19DA] = "Zotac", [0x196E] = "PNY", [0x1569] = "Palit", [0x10B0] = "Gainward",
        [0x1DA2] = "Sapphire", [0x148C] = "PowerColor", [0x1682] = "XFX", [0x1EAE] = "XFX", [0x1849] = "ASRock", [0x1B4C] = "GALAX", [0x7377] = "Colorful", [0x1EF7] = "GUNNIR",
        [0x172F] = "Sparkle", [0x6688] = "MAXSUN", [0x1ED3] = "Yeston", [0x1787] = "HIS", [0x1565] = "Biostar", [0x107D] = "Leadtek", [0x1545] = "VisionTek",
    };

    /// <summary>Cards that are known by their number down to the model. All others are known by maker and chip, and the user picks the right one.</summary>
    private static readonly Dictionary<string, string> Boards = new()
    {
        ["10DE-2684-88E61043"] = "ASUS TUF Gaming GeForce RTX 4090 OG OC",
    };

    private static HardwarePart Graphics(RawHardware raw, HardwarePart cpu)
    {
        string chip = Regex.Replace(HardwareNames.Clean(raw.Gpu), @"^(NVIDIA|AMD|Intel)\s+|\s+(Graphics|GPU)$|\s+\(?\d+\s?GB\)?$", "", RegexOptions.IgnoreCase).Trim();
        string key = $"{raw.Vendor:X4}-{raw.Device:X4}-{raw.Board:X8}";
        if (chip.Length == 0)
            return new(PicturePart.Gpu, PictureKind.GraphicsCard, key, "Graphics card", [], "2 fans");

        // In a laptop it's soldered in: what the user sees of it is the laptop.
        if (raw.Laptop)
        {
            string laptop = LaptopName(raw.Maker, raw.Product, raw.Version);
            if (laptop.Length == 0)
                return new(PicturePart.Gpu, PictureKind.Laptop, key, chip, [], "laptop");
            // The code at the end is for one of its many versions ("GA403UI", "15ACH6H", "9520"): shops often leave it out.
            string brief = Regex.Replace(laptop, @"\s+(?=\S*\d)[A-Za-z0-9-]{4,}$", "");
            string[] words = brief.Length < laptop.Length && brief.Contains(' ') ? [laptop + " laptop", brief + " laptop"] : [laptop + " laptop"];
            return new(PicturePart.Gpu, PictureKind.Laptop, "laptop " + laptop, laptop, words, "laptop");
        }
        // Part of the processor: that's where it is.
        if (raw.BuiltIn ?? LooksBuiltIn(raw.Gpu))
            return cpu with { Part = PicturePart.Gpu };

        string fans = FansOf(chip);
        if (Boards.TryGetValue(key, out string? exact))
            return new(PicturePart.Gpu, PictureKind.GraphicsCard, key, exact, Searches(exact.Split(' ')[0], chip), fans);

        // The chip maker's own number is also what some card makers leave in, so it says nothing.
        uint owner = raw.Board & 0xFFFF;
        string? maker = owner == 0x174B && raw.Vendor == 0x1002 ? "Sapphire" : Makers.GetValueOrDefault(owner);
        return maker is null
            ? new(PicturePart.Gpu, PictureKind.GraphicsCard, key, chip, [$"{chip} graphics card", chip], fans)
            : new(PicturePart.Gpu, PictureKind.GraphicsCard, key, $"{maker} {chip}", Searches(maker, chip), fans);
    }

    private static string[] Searches(string maker, string chip) => [$"{maker} {chip} graphics card", $"{maker} {chip}", $"{chip} graphics card"];

    /// <summary>By its name alone, where Windows doesn't say. ("Arc" is on both kinds.)</summary>
    private static bool LooksBuiltIn(string gpu) =>
        Regex.IsMatch(gpu, @"\b(UHD|HD|Iris)\b|Radeon(\s*\(TM\))?\s+(Graphics|\d{3}M|(RX\s+)?Vega\s+\d+)\b|Arc(\s*\(TM\))?\s+(Graphics|1\d\d[TV])", RegexOptions.IgnoreCase);

    /// <summary>How many fans such a card mostly has.</summary>
    private static string FansOf(string chip)
    {
        var n = Regex.Match(chip, @"\b(RTX|GTX|GT|RX|Arc)\s*[AB]?(\d+)", RegexOptions.IgnoreCase);
        if (!n.Success || !int.TryParse(n.Groups[2].Value, out int number))
            return "2 fans";
        int size = number % 100;
        return n.Groups[1].Value.ToUpperInvariant() switch
        {
            "GT" => "1 fan",
            "RX" when number >= 5000 => (number >= 9000 ? size >= 70 : number % 1000 >= 700) ? "3 fans" : "2 fans",
            "RTX" when number is >= 2000 and < 10000 => size >= 70 ? "3 fans" : "2 fans",
            _ => "2 fans",
        };
    }

    // ---- Laptops -----------------------------------------------------------------------------

    /// <summary>"Lenovo ThinkPad L13 Yoga Gen 2" from what the makers write into three fields, each in their own way.</summary>
    internal static string LaptopName(string maker, string product, string version)
    {
        const string junk = @"System (Product Name|Manufacturer|Version)|To Be Filled|Default string|O\.E\.M|^Not |^None$|INVALID|Undefined";
        maker = HardwareNames.Tidy(Regex.Replace(maker, @"\b(Computer|Inc|Corporation|Corp|Co|Ltd|International|Technology|Electronics|COMPUTER INC|Micro-Star)\b\.?|,", " ", RegexOptions.IgnoreCase));
        maker = maker.ToUpperInvariant() switch
        {
            "ASUSTEK" => "ASUS", "HEWLETT-PACKARD" => "HP", "LENOVO" => "Lenovo", "DELL" => "Dell", "ACER" => "Acer", "RAZER" => "Razer", "" when product.Contains("MSI", StringComparison.OrdinalIgnoreCase) => "MSI",
            _ => maker,
        };
        // Lenovo has a number in the product's place, and the name in the version's.
        string name = maker == "Lenovo" && Regex.IsMatch(version, "[a-z]{3}", RegexOptions.IgnoreCase) && !Regex.IsMatch(version, junk, RegexOptions.IgnoreCase) ? version : product;
        if (Regex.IsMatch(name, junk, RegexOptions.IgnoreCase))
            return "";
        name = Regex.Replace(name, @"_.*$", ""); // "ROG Flow X13 GV301QE_GV301QE"
        name = Regex.Replace(name, @"\b(Notebook PC|Laptop PC|Notebook|Laptop)\b", " ", RegexOptions.IgnoreCase);
        name = Safe(name);
        if (name.Length < 3)
            return "";
        return name.StartsWith(maker, StringComparison.OrdinalIgnoreCase) || maker.Length == 0 ? name : Safe($"{maker} {name}");
    }

    // ---- Processor ---------------------------------------------------------------------------

    private static HardwarePart Processor(RawHardware raw)
    {
        string name = HardwareNames.Clean(raw.Cpu);
        return new(PicturePart.Cpu, PictureKind.Processor, "cpu " + Safe(name), name.Length > 0 ? name : "Processor", [], SocketOf(name, raw.Laptop));
    }

    /// <summary>What it looks like: processors for one socket are alike but for what's printed on them. "chip": soldered in, or not known.</summary>
    internal static string SocketOf(string name, bool laptop)
    {
        Match m;
        string Ending(Group g) => g.Value.ToUpperInvariant();
        if ((m = Regex.Match(name, @"\bCore Ultra \d (\d)\d\d([A-Z]*)", RegexOptions.IgnoreCase)).Success)
            return m.Groups[1].Value == "2" && Ending(m.Groups[2]) is "" or "K" or "KF" or "F" or "T" or "KS" && !laptop ? "LGA1851" : "chip";
        if ((m = Regex.Match(name, @"\bi[3579]-(\d{1,2})\d{3}([A-Z]*\d?)", RegexOptions.IgnoreCase)).Success)
        {
            if (laptop || Ending(m.Groups[2]) is not ("" or "K" or "KF" or "F" or "T" or "KS" or "S" or "P" or "R" or "C"))
                return "chip";
            return int.Parse(m.Groups[1].Value) switch { >= 12 => "LGA1700", 10 or 11 => "LGA1200", 1 => "chip", _ => "LGA1151" }; // 1: "i7-1260P" and so on, for laptops
        }
        if (!laptop && Regex.IsMatch(name, @"\b(Pentium|Celeron)\b.*\bG\d{4}", RegexOptions.IgnoreCase))
            return "LGA1151";
        if ((m = Regex.Match(name, @"\bRyzen (?:Threadripper|(?:\w+ )?\d) (?:PRO )?(\d)\d{3}([A-Z0-9]*)", RegexOptions.IgnoreCase)).Success && !name.Contains("Threadripper", StringComparison.OrdinalIgnoreCase))
        {
            if (laptop || Ending(m.Groups[2]) is not ("" or "X" or "XT" or "X3D" or "X3D2" or "G" or "GE" or "F" or "E" or "GT" or "AF"))
                return "chip";
            return m.Groups[1].Value[0] >= '7' ? "AM5" : "AM4";
        }
        return "chip";
    }

    // ---- Memory ------------------------------------------------------------------------------

    private static HardwarePart Memory(RawHardware raw)
    {
        int count = Math.Clamp(raw.Memory.Sum(m => m.Count), 1, 8);
        // Different modules: the picture is of those that are known best, and then of those that are most of the memory.
        var most = raw.Memory.OrderByDescending(m => LineOf(m).Sure).ThenByDescending(m => m.Count * m.Megabytes).FirstOrDefault();
        if (most is null)
            return new(PicturePart.Ram, PictureKind.Memory, "ram", "Memory", [], "DDR4", 1);

        string family = most.Type.Contains('5') ? "DDR5" : "DDR4";
        string number = Safe(Regex.Replace(most.Number, @"\..*$", "")); // Crucial's go on after a dot
        string name = Safe($"{most.Brand} {number}");
        string key = "ram " + (name.Length > 0 ? name : family);
        if (raw.Laptop || most.Type.StartsWith("LP", StringComparison.Ordinal) || most.Brand.Length == 0)
            return new(PicturePart.Ram, PictureKind.Memory, key, name.Length > 0 ? name : $"{most.Type} memory", [], family, count);

        string line = LineOf(most).Line;
        var words = new List<string>();
        // Corsair's and Crucial's modules mostly carry the number they're sold under. The others' have one of their own.
        if (Regex.IsMatch(number, @"^(CM[A-Z]\d+GX\dM\d|CT\d+G|BL\d+G|CP\d+G)"))
            words.Add($"{most.Brand} {number}");
        if (line.Length > 0)
            words.Add($"{line} {most.Type} desktop memory");
        return new(PicturePart.Ram, PictureKind.Memory, key, line.Length > 0 ? $"{line} {most.Type}" : name, [.. words], family, count);
    }

    /// <summary>The product line, from the letters in the part number, or "", and how sure that is: 2 when the letters say so, 1 when it's only what the brand mostly sells.</summary>
    private static (string Line, int Sure) LineOf(MemoryModule m)
    {
        string line = Line(m);
        return (line, line.Length == 0 ? 0 : m.Brand is "Corsair" or "Kingston" or "Crucial" || m.Brand == "G.Skill" && !m.Type.Contains('5') ? 2 : 1);
    }

    private static string Line(MemoryModule m)
    {
        string n = m.Number.ToUpperInvariant();
        bool five = m.Type.Contains('5');
        return m.Brand switch
        {
            "Corsair" => n.Length < 3 ? "Corsair Vengeance" : n[..3] switch
            {
                "CMK" => five ? "Corsair Vengeance" : "Corsair Vengeance LPX", "CMW" => "Corsair Vengeance RGB Pro", "CMH" => five ? "Corsair Vengeance RGB" : "Corsair Vengeance RGB Pro SL",
                "CMT" => "Corsair Dominator Platinum RGB", "CMP" => "Corsair Dominator Titanium", _ => "Corsair Vengeance",
            },
            "G.Skill" => five ? "G.Skill Trident Z5" :
                Regex.IsMatch(n, "GV[KRSB]") ? "G.Skill Ripjaws V" : n.Contains("GTZN") ? "G.Skill Trident Z Neo" : Regex.IsMatch(n, "GTR[SG]") ? "G.Skill Trident Z Royal" :
                n.Contains("GTZ") ? "G.Skill Trident Z RGB" : n.Contains("GIS") ? "G.Skill Aegis" : n.Contains("GF") ? "G.Skill Flare X" : "G.Skill Ripjaws V",
            "Kingston" => n.StartsWith("KF") ? "Kingston FURY Beast" : n.StartsWith("KHX") || n.StartsWith("HX") ? "Kingston HyperX FURY" : "",
            "Crucial" => n.StartsWith("BL") ? "Crucial Ballistix" : n.StartsWith("CP") ? "Crucial Pro" : "",
            "Team Group" => "TEAMGROUP T-Force",
            "Patriot" => five ? "Patriot Viper Venom" : "Patriot Viper Steel",
            "ADATA" => "ADATA XPG",
            _ => "", // plain modules without a heat spreader: MiniMon draws one
        };
    }

    /// <summary>A module's maker as shops write it: from its name, from the number the firmware has instead of it, or from how the part number begins.</summary>
    internal static string BrandOf(string maker, string number)
    {
        string text = Regex.Replace(maker, "[^A-Za-z0-9]", "").ToUpperInvariant();
        string n = number.Trim().ToUpperInvariant();
        (string Brand, string Name, string Codes, string Number)[] all =
        [
            ("Corsair", "CORSAIR", "029E|9E02", @"^CM[A-Z]\d+GX"), ("G.Skill", "GSKILL", "04CD|CD04", @"^F[345]-"), ("Kingston", "KINGSTON|HYPERX", "0198|9801", @"^(KF\d|KHX|KVR|HX\d)"),
            ("Crucial", "CRUCIAL", "859B|059B|9B85", @"^(CT\d+G|BL[SM]?\d+G|CP\d+G)"), ("Team Group", "TEAMGROUP|TEAM", "04EF|EF04", "^TEAM|^T-?FORCE"), ("Patriot", "PATRIOT", "8502|0502|0285", @"^PS[DP]\d|^PV"),
            ("ADATA", "ADATA|XPG", "04CB|CB04", @"^A[DX][45]U"), ("Samsung", "SAMSUNG", "80CE|00CE|CE00", @"^M[34][79425]\d"), ("SK hynix", "SKHYNIX|HYNIX|HYUNDAI", "80AD|00AD|AD00", "^HM[ACT]"), ("Micron", "MICRON", "802C|002C|2C00", @"^MT?A?\d+[A-Z]{2}F"),
        ];
        foreach (var (brand, name, codes, start) in all)
            if (Regex.IsMatch(text, $"^({name})") || Regex.IsMatch(text, $"^(0X)?({codes})0*$") || Regex.IsMatch(n, start))
                return brand;
        return HardwareNames.Brand(maker);
    }

    // ---- What Windows says -------------------------------------------------------------------

    /// <summary>Only letters, digits and what product names have: these texts go into a search and into the arguments of a program.</summary>
    internal static string Safe(string text)
    {
        text = HardwareNames.Tidy(Regex.Replace(text, @"[^A-Za-z0-9 .+\-/()&,]", " "));
        return text.Length <= 80 ? text : text[..80].TrimEnd();
    }

    private static RawHardware ReadRaw(string? gpu)
    {
        string name = gpu ?? "";
        uint vendor = 0, device = 0, board = 0;
        bool? builtIn = null;
        try
        {
            if (GpuEngineLoad.FindAdapter(name) is { } a)
                (name, vendor, device, board, builtIn) = (name.Length > 0 ? name : a.Description.Trim(), a.VendorId, a.DeviceId, a.SubSysId, IsBuiltIn(a.LuidLow, a.LuidHigh));
        }
        catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException or InvalidCastException) { }

        List<Firmware.Entry> firmware;
        try { firmware = Firmware.Read(); }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException) { firmware = []; }
        var system = firmware.FirstOrDefault(f => f.Kind == 1);
        var modules = firmware.Where(f => f.Kind == 17 && f.Data.Length >= 0x1B && f.Word(0x0C) != 0)
            .Select(f => (Number: HardwareNames.Tidy(f.Text(0x1A)), Maker: f.Text(0x17), Type: HardwareNames.TypeOf(f), Size: SizeOf(f)))
            .Select(m => (m.Number, Brand: BrandOf(m.Maker, m.Number), m.Type, m.Size))
            .GroupBy(m => m).Select(g => new MemoryModule(g.Key.Brand, Regex.IsMatch(g.Key.Number, "unknown|undefined|part ?num", RegexOptions.IgnoreCase) ? "" : g.Key.Number, g.Key.Type, g.Count(), g.Key.Size)).ToList();
        return new RawHardware(name, vendor, device, board, builtIn, HardwareNames.Cpu, modules, IsLaptop(firmware), system?.Text(4) ?? "", system?.Text(5) ?? "", system?.Text(6) ?? "");
    }

    /// <summary>In MB. What's 32 GB or larger stands in a field of its own.</summary>
    private static int SizeOf(Firmware.Entry module)
    {
        int size = module.Word(0x0C);
        return size == 0x7FFF && module.Data.Length >= 0x20 ? BitConverter.ToInt32(module.Data, 0x1C) & 0x7FFFFFFF : size == 0xFFFF ? 0 : size & 0x7FFF;
    }

    private static bool IsLaptop(List<Firmware.Entry> firmware)
    {
        // What the case is, and if that isn't said, what Windows takes the PC for (2: something to carry around).
        int box = firmware.Where(f => f.Kind == 3 && f.Data.Length > 5).Select(f => f.Data[5] & 0x7F).FirstOrDefault();
        return box is 8 or 9 or 10 or 11 or 14 or 30 or 31 or 32 || box is 0 or 1 or 2 && PowerDeterminePlatformRoleEx(1) == 2;
    }

    [DllImport("powrprof.dll")]
    private static extern int PowerDeterminePlatformRoleEx(int version);

    /// <summary>Whether it's part of the processor. Windows says so since version 2004; null before.</summary>
    private static bool? IsBuiltIn(uint low, int high)
    {
        var factoryId = typeof(IDXCoreAdapterFactory).GUID;
        try
        {
            if (DXCoreCreateAdapterFactory(ref factoryId, out var made) != 0 || made is not IDXCoreAdapterFactory factory)
                return null;
            var adapterId = typeof(IDXCoreAdapter).GUID;
            long luid = (long)high << 32 | low;
            if (factory.GetAdapterByLuid(ref luid, ref adapterId, out var found) != 0 || found is not IDXCoreAdapter adapter)
                return null;
            const uint isIntegrated = 12;
            return adapter.IsPropertySupported(isIntegrated) && adapter.GetProperty(isIntegrated, 1, out byte answer) == 0 ? answer != 0 : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or COMException or InvalidCastException)
        {
            return null;
        }
    }

    [DllImport("dxcore.dll")]
    private static extern int DXCoreCreateAdapterFactory(ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object factory);

    [ComImport, Guid("78ee5945-c36e-4b13-a669-005dd11c0f06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXCoreAdapterFactory
    {
        void CreateAdapterList();
        [PreserveSig] int GetAdapterByLuid(ref long luid, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object adapter);
    }

    [ComImport, Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDXCoreAdapter
    {
        [PreserveSig] [return: MarshalAs(UnmanagedType.U1)] bool IsValid();
        [PreserveSig] [return: MarshalAs(UnmanagedType.U1)] bool IsAttributeSupported(ref Guid attribute);
        [PreserveSig] [return: MarshalAs(UnmanagedType.U1)] bool IsPropertySupported(uint property);
        [PreserveSig] int GetProperty(uint property, nuint size, out byte value);
    }
}
