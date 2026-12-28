using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace MiniMon;

/// <summary>One kind of memory module, from the firmware.</summary>
internal sealed record MemoryModule(string Brand, string Number, string Type, int Count, int Megabytes = 0);

/// <summary>What Windows and the firmware say about the PC, before MiniMon makes sense of it.</summary>
/// <param name="Board">Who built the graphics card (the lower half) and which of their cards it is (the upper half).</param>
internal sealed record RawHardware(string Gpu, uint Vendor, uint Device, uint Board, bool? BuiltIn, string Cpu, IReadOnlyList<MemoryModule> Memory, bool Laptop, string Maker = "", string Product = "", string Version = "")
{
    /// <summary>What's built in, in the order MiniMon has them.</summary>
    public IReadOnlyList<Drive> Drives { get; init; } = [];

    /// <summary>The motherboard, as <see cref="HardwareNames.Board"/>.</summary>
    public string? MainBoard { get; init; }

    /// <summary>As <see cref="HardwarePart.Slots"/>.</summary>
    public string Slots { get; init; } = "";
}

/// <summary>Finds out what's in the PC, as exactly as a picture needs. It reads product names only: no serial numbers, and nothing leaves the PC here.</summary>
internal static class HardwareParts
{
    /// <summary>This PC's.</summary>
    /// <param name="gpu">The graphics card MiniMon shows.</param>
    public static List<HardwarePart> Read(string? gpu) => Of(ReadRaw(gpu));

    public static List<HardwarePart> Of(RawHardware raw)
    {
        var cpu = Processor(raw);
        return [Graphics(raw, cpu), Memory(raw) with { Slots = raw.Slots }, cpu, .. raw.Drives.Take(Drives.Most).Select(DriveOf), .. raw.MainBoard is { } board ? new[] { BoardOf(board) } : []];
    }

    // ---- Graphics ----------------------------------------------------------------------------

    private static readonly Dictionary<uint, string> Makers = new()
    {
        [0x1043] = "ASUS", [0x1462] = "MSI", [0x1458] = "Gigabyte", [0x3842] = "EVGA", [0x19DA] = "Zotac", [0x196E] = "PNY", [0x1569] = "Palit", [0x10B0] = "Gainward",
        [0x1DA2] = "Sapphire", [0x148C] = "PowerColor", [0x1682] = "XFX", [0x1EAE] = "XFX", [0x1849] = "ASRock", [0x1B4C] = "GALAX", [0x7377] = "Colorful", [0x1EF7] = "GUNNIR",
        [0x172F] = "Sparkle", [0x6688] = "MAXSUN", [0x1ED3] = "Yeston", [0x1787] = "HIS", [0x1565] = "Biostar", [0x107D] = "Leadtek", [0x1545] = "VisionTek",
    };

    /// <summary>Who built a card. (174B is PC Partner, where Sapphire's come from.)</summary>
    internal static string? MakerOf(uint vendor, uint owner) => owner == 0x174B && vendor == 0x1002 ? "Sapphire" : Makers.GetValueOrDefault(owner);

    /// <summary>Cards that are known by their number down to the model, as their owners say. For the others there are <see cref="CardLists"/>, or it's the maker and the chip.</summary>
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
            if (laptop.Length == 0) // then one with the same graphics is the closest there is
            {
                string inside = HardwareNames.Tidy(Regex.Replace(chip, @"\b(GeForce|Radeon|Laptop|Mobile|with|Max-Q)\b", " ", RegexOptions.IgnoreCase));
                return new(PicturePart.Gpu, PictureKind.Laptop, key, chip, Regex.IsMatch(inside, @"\d{3}") ? [$"{inside} laptop"] : [], "laptop", IsExact: false);
            }
            // The code at the end is for one of its many versions ("GA403UI", "15ACH6H", "9520"): shops often leave it out.
            // If that isn't sold either, another of the same line ("Lenovo ThinkPad") looks much like it.
            string brief = Regex.Replace(laptop, @"[\s-]+(?=\S*\d)[A-Za-z0-9-]{4,}$", ""), line = Regex.Match(brief, @"^\S+ ((ROG|TUF) )?[A-Za-z]{3,}(?= )").Value;
            return new(PicturePart.Gpu, PictureKind.Laptop, "laptop " + laptop, laptop,
                [.. new[] { laptop, brief, line }.Where(w => w.Contains(' ') || w == laptop).Distinct().Select(w => w + " laptop")], "laptop");
        }
        // Part of the processor: that's where it is.
        if (raw.BuiltIn ?? LooksBuiltIn(raw.Gpu))
            return cpu with { Part = PicturePart.Gpu };

        // The chip maker's own number is also what some card makers leave in, so it says nothing.
        string? maker = MakerOf(raw.Vendor, raw.Board & 0xFFFF);
        var card = new HardwarePart(PicturePart.Gpu, PictureKind.GraphicsCard, key, maker is null ? chip : $"{maker} {chip}",
            maker is null ? [$"{chip} graphics card", chip] : [$"{maker} {chip} graphics card", $"{maker} {chip}", $"{chip} graphics card"], FansOf(chip), Chip: chip, IsExact: false);
        return Boards.TryGetValue(key, out string? model) ? Known(card, model) : card;
    }

    /// <summary>The same card, now that its model is known: that's what's searched for first. Not all shops write "OC".</summary>
    internal static HardwarePart Known(HardwarePart card, string model) =>
        card with { Name = model, Words = [Regex.Replace(model, @"\sOC( Edition)?\b", ""), .. card.Words], Chip = "", IsExact = true };

    /// <summary>What the card is called by the one who made it, as far as that's known. The driver only knows the chip.</summary>
    internal static string CardName(HardwarePart card, string driver) =>
        card.Kind == PictureKind.GraphicsCard && !driver.Contains(card.Name, StringComparison.OrdinalIgnoreCase) ? card.Name : driver;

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
        maker = HardwareNames.Tidy(Regex.Replace(maker, @"\b(Computer|Inc|Corporation|Corp|Co|Ltd|International|Technology|Electronics|COMPUTER INC|Micro-Star)\b\.?|,", " ", RegexOptions.IgnoreCase));
        maker = maker.ToUpperInvariant() switch
        {
            "ASUSTEK" => "ASUS", "HEWLETT-PACKARD" => "HP", "LENOVO" => "Lenovo", "DELL" => "Dell", "ACER" => "Acer", "RAZER" => "Razer", "" when product.Contains("MSI", StringComparison.OrdinalIgnoreCase) => "MSI",
            _ => maker,
        };
        // Lenovo has a number in the product's place, and the name in the version's.
        string name = maker == "Lenovo" && Regex.IsMatch(version, "[a-z]{3}", RegexOptions.IgnoreCase) && !HardwareNames.IsFiller(version) ? version : product;
        if (HardwareNames.IsFiller(name))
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

    /// <summary>
    /// What it looks like: processors for one socket are alike but for what's printed on them. For an old one, that's the socket whose processors
    /// look most like it. "chip": soldered in, or not known.
    /// </summary>
    internal static string SocketOf(string name, bool laptop)
    {
        Match m;
        bool Is(string pattern) => !laptop && Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase);
        string Ending(Group g) => g.Value.ToUpperInvariant();
        if ((m = Regex.Match(name, @"\bCore Ultra \d (\d)\d\d([A-Z]*)", RegexOptions.IgnoreCase)).Success)
            return m.Groups[1].Value == "2" && Ending(m.Groups[2]) is "" or "K" or "KF" or "F" or "T" or "KS" && !laptop ? "LGA1851" : "chip";
        // The large ones, for workstations: "i7-5820K", "i9-10980XE".
        if (Is(@"\bi7-[3-6][89]\d\d[KX]?\b|\bi[579]-(7|9|10)\d{3}XE?\b|\bXeon\b(?!.*\bE3-)"))
            return "LGA2011";
        if ((m = Regex.Match(name, @"\bi[3579]-(\d{1,2})\d{3}([A-Z]*\d?)", RegexOptions.IgnoreCase)).Success)
        {
            if (laptop || Ending(m.Groups[2]) is not ("" or "K" or "KF" or "F" or "T" or "KS" or "S" or "P" or "R" or "C"))
                return "chip";
            return int.Parse(m.Groups[1].Value) switch { >= 12 => "LGA1700", 10 or 11 => "LGA1200", 1 => "chip", >= 6 => "LGA1151", _ => "LGA1155" }; // 1: "i7-1260P" and so on, for laptops
        }
        if (Is(@"\b(Pentium|Celeron)\b.*\bG[4-7]\d{3}"))
            return Is(@"\bG7\d{3}") ? "LGA1700" : "LGA1151";
        if (Is(@"\b(Pentium|Celeron)\b.*\b[GE]\d{3,4}|\bi[3579][- ]\d{3}[KSX]?\b|\bXeon\b|\bCore ?2 .*\b[EQX]{1,2}\d{4}"))
            return "LGA1155";
        if (Is(@"\bThreadripper\b|\bEPYC\b"))
            return "Threadripper";
        if (Is(@"\bFX-?\d{4}|\bPhenom\b|\bAthlon\b.*\d(GE?|K)?\b|\bA\d{1,2}-\d{4}[KBG]*\b"))
            return "AM3";
        if ((m = Regex.Match(name, @"\bRyzen (?:\w+ )?\d (?:PRO )?(\d)\d{3}([A-Z0-9]*)", RegexOptions.IgnoreCase)).Success)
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

        string family = most.Type.Contains('5') ? "DDR5" : "DDR4", use = "desktop";
        string number = Safe(Regex.Replace(most.Number, @"\..*$", "")); // Crucial's go on after a dot
        string name = Safe($"{most.Brand} {number}");
        string key = "ram " + (name.Length > 0 ? name : family);
        // Laptops have shorter modules, or it's soldered in: such chips nobody sells, and a short module is what comes closest.
        bool isSoldered = most.Type.StartsWith("LP", StringComparison.Ordinal);
        if (raw.Laptop || isSoldered)
            (family, use) = (HardwarePart.Short, "laptop");
        if (isSoldered || most.Brand.Length == 0)
            return new(PicturePart.Ram, PictureKind.Memory, key, name.Length > 0 ? name : most.Type.Length > 0 ? $"{most.Type} memory" : "Memory", [], family, count);

        var (line, sure) = raw.Laptop ? ("", 0) : LineOf(most); // the letters in the part number are for desktops' modules
        var words = new List<string>();
        // Corsair's and Crucial's modules mostly carry the number they're sold under. The others' have one of their own.
        if (Regex.IsMatch(number, @"^(CM[A-Z]\d+GX\dM\d|CT\d+G|BL\d+G|CP\d+G)"))
            words.Add($"{most.Brand} {number}");
        if (line.Length > 0)
            words.Add($"{line} {most.Type} {use} memory");
        bool isExact = words.Count > 0 && (sure == 2 || words[0].EndsWith(number, StringComparison.Ordinal));
        words.Add($"{most.Brand} {most.Type} {use} memory"); // of the same brand: that's alike at least
        // Not every PC says which kind it has, a virtual one for example: Safe closes the gap that leaves.
        return new(PicturePart.Ram, PictureKind.Memory, key, line.Length > 0 ? Safe($"{line} {most.Type}") : name, [.. words.Select(Safe).Distinct()], family, count, IsExact: isExact);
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
            "Kingston" => n.StartsWith("KF") ? "Kingston FURY Beast" : n.StartsWith("KHX") || n.StartsWith("HX") ? "Kingston HyperX FURY" : n.StartsWith("KVR") ? "Kingston ValueRAM" : "",
            "Crucial" => n.StartsWith("BL") ? "Crucial Ballistix" : n.StartsWith("CP") ? "Crucial Pro" : "",
            "Team Group" => "TEAMGROUP T-Force",
            "Patriot" => five ? "Patriot Viper Venom" : "Patriot Viper Steel",
            "ADATA" => "ADATA XPG",
            _ => "", // plain modules without a heat spreader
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

    // ---- Drives ------------------------------------------------------------------------------

    private static HardwarePart DriveOf(Drive drive, int place)
    {
        var its = DriveModels.Of(drive);
        string name = Safe(its.Name), brand = Safe(its.Brand), what = its.IsHardDisk ? "hard drive" : "SSD";
        var words = new List<string>();
        // Shops write "WD_BLACK", "WD Black" and "Western Digital": the model alone finds all of them.
        string known = brand == "WD" && Regex.Match(name, @"\bSN\d.*").Value is { Length: > 0 } model ? model : name;
        if (its.Number.Length > 0)
            words.Add(brand == "WD" ? $"{its.Number} {what}" : $"{brand} {its.Number}");
        if (its.Model.Length > 0)
            words.Add(!its.IsKnown || known.Contains(what, StringComparison.OrdinalIgnoreCase) ? known : $"{known} {what}");
        // Of the same brand and the same kind: that's alike at least.
        if (brand.Length > 0)
            words.Add($"{brand} {its.Family switch { DriveModels.Stick => "M.2 NVMe SSD", DriveModels.Box => "2.5 inch SATA SSD", DriveModels.SmallDisk => "2.5 inch hard drive", _ => "3.5 inch hard drive" }}");
        // The key is the product's in every size, so two of a kind have one picture.
        return new(PicturePart.Drive1 + place, PictureKind.Drive, "drive " + (its.Number.Length > 0 ? $"{brand} {its.Number}" : name), Safe(its.Full), [.. words.Distinct()], its.Family, IsExact: its.Model.Length > 0);
    }

    // ---- The motherboard ---------------------------------------------------------------------

    /// <summary>How large it is, which is what it looks like: there are three sizes that nearly all have.</summary>
    internal const string Atx = "ATX", MicroAtx = "Micro-ATX", MiniItx = "Mini-ITX";

    /// <summary>For a PC that doesn't say which one it has.</summary>
    internal static readonly HardwarePart AnyBoard = new(PicturePart.Board, PictureKind.Motherboard, "board", "Motherboard", [], Atx, IsExact: false);

    /// <summary>A graphics chip that's soldered to the board: a laptop's, which has no photo of its own.</summary>
    internal static readonly HardwarePart AnyChip = new(PicturePart.Gpu, PictureKind.Processor, "chip", "Graphics chip", [], "chip", IsExact: false);

    private static HardwarePart BoardOf(string board)
    {
        string name = Safe(board), chipset = HardwareNames.ChipsetOf(name), maker = name.Split(' ')[0];
        string family = Regex.IsMatch(name, @"\bITX\b|-I\b" + (chipset.Length > 0 ? $@"|{chipset}I\b" : ""), RegexOptions.IgnoreCase) ? MiniItx
            : Regex.IsMatch(name, @"\bM-?ATX\b|-M\b" + (chipset.Length > 0 ? $"|{chipset}M" : ""), RegexOptions.IgnoreCase) ? MicroAtx : Atx;
        return new(PicturePart.Board, PictureKind.Motherboard, "board " + name, name.Length > 0 ? name : "Motherboard",
            name.Length == 0 ? [] : chipset.Length == 0 ? [$"{name} motherboard"] : [.. new[] { $"{name} motherboard", $"{maker} {chipset} motherboard" }.Distinct()], family, IsExact: name.Length > 0);
    }

    // ---- What Windows says -------------------------------------------------------------------

    /// <summary>Only letters, digits and what product names have: these texts go into a search and into the arguments of a program.</summary>
    internal static string Safe(string text)
    {
        text = HardwareNames.Tidy(Regex.Replace(text, @"[^A-Za-z0-9 .+\-/()&,_]", " "));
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
        return new RawHardware(name, vendor, device, board, builtIn, HardwareNames.Cpu, modules, IsLaptop(firmware), system?.Text(4) ?? "", system?.Text(5) ?? "", system?.Text(6) ?? "")
        {
            Drives = Drives.All,
            MainBoard = HardwareNames.Board,
            Slots = string.Concat(firmware.Where(f => f.Kind == 17 && f.Data.Length >= 0x1B).Select(f => f.Word(0x0C) == 0 ? '0' : '1')),
        };
    }

    /// <summary>In MB. What's 32 GB or larger stands in a field of its own.</summary>
    private static int SizeOf(Firmware.Entry module)
    {
        int size = module.Word(0x0C);
        return size == 0x7FFF && module.Data.Length >= 0x20 ? BitConverter.ToInt32(module.Data, 0x1C) & 0x7FFFFFFF : size == 0xFFFF ? 0 : size & 0x7FFF;
    }

    internal static bool IsLaptop(List<Firmware.Entry> firmware)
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
