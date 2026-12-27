using System.Globalization;
using System.Text.RegularExpressions;

namespace MiniMon;

/// <summary>What a drive is sold as.</summary>
/// <param name="Brand">Who made it: "Samsung"; "" if that isn't known.</param>
/// <param name="Model">"990 PRO", "BarraCuda"; "" if it doesn't say.</param>
/// <param name="Number">The number it's sold under, if that says more than the model: "ST2000DM008".</param>
/// <param name="Family">What it looks like: one of those in <see cref="DriveModels"/>.</param>
/// <param name="Size">"2TB".</param>
/// <param name="IsKnown">Whether that's what shops call it, not only what the maker wrote into it.</param>
internal sealed record DriveModel(string Brand, string Model, string Number, string Family, string Size, bool IsKnown)
{
    /// <summary>"Samsung 990 PRO": whatever size it has, it looks the same.</summary>
    public string Name => Model.Length == 0 ? $"{Brand} {(IsHardDisk ? "hard disk" : "SSD")}".Trim() : Model.StartsWith(Brand, StringComparison.OrdinalIgnoreCase) ? Model : $"{Brand} {Model}".Trim();

    /// <summary>"Samsung 990 PRO 2TB".</summary>
    public string Full => $"{Name} {Size}".Trim();

    /// <summary>"990 PRO 2TB", "SN750 SE 1TB".</summary>
    public string Short => Model.Length == 0 ? Full : $"{Regex.Replace(Model, @"^WD[ _]\w+ (?=SN\d)", "", RegexOptions.IgnoreCase)} {Size}".Trim();

    public bool IsHardDisk => Family is DriveModels.HardDisk or DriveModels.SmallDisk;
}

/// <summary>
/// Makes sense of what drives call themselves. Some say it as it's on the box ("Samsung SSD 990 PRO 2TB"); others only have the number
/// they're ordered by ("KINGSTON SKC3000D2048G" is a KC3000), which begins the same for all that are the same but for their size.
/// </summary>
internal static class DriveModels
{
    // What they look like.
    public const string Stick = "M.2 SSD", Box = "2.5-inch SSD", HardDisk = "Hard disk", SmallDisk = "2.5-inch hard disk";

    /// <summary>"Samsung 990 PRO" from "Samsung 990 PRO 2TB".</summary>
    internal static string WithoutSize(string name) => Regex.Replace(name, @"\s\d+(\.\d+)?[TG]B$", "");

    /// <summary>How their makers' names begin, or their numbers where those stand alone.</summary>
    private static readonly (string Start, string Brand)[] Brands =
    [
        (@"SAMSUNG|MZ[-A-Z0-9]{5,}", "Samsung"), (@"WDC|WDS\d|WD[ _-]|WD\d|Western Digital|WD$", "WD"), (@"KINGSTON", "Kingston"), (@"Crucial|CT\d+[A-Z]", "Crucial"),
        (@"Seagate|ST\d{3}|ZP\d{3}|FireCuda|BarraCuda|IronWolf", "Seagate"), (@"TOSHIBA|HDW[A-Z]\d|DT01|MQ0\d", "Toshiba"), (@"KIOXIA|KXG|KBG", "KIOXIA"), (@"HGST|HTS\d|HDS\d", "HGST"), (@"Hitachi", "Hitachi"),
        (@"SOLIDIGM", "Solidigm"), (@"INTEL|SSDPE|SSDSC", "Intel"), (@"SK ?hynix|HFS\d|HFM\d|SHGP|SHPP|SHGS", "SK hynix"), (@"Micron|MTFD", "Micron"),
        (@"ADATA|XPG", "ADATA"), (@"T-?FORCE|TEAMGROUP|TEAM|TM8F", "TEAMGROUP"), (@"Sabrent|SB-", "Sabrent"), (@"Corsair|Force MP", "Corsair"), (@"GIGABYTE|AORUS|GP-", "Gigabyte"),
        (@"PNY", "PNY"), (@"Lexar", "Lexar"), (@"SanDisk|SDSSD", "SanDisk"), (@"HP|HPE", "HP"), (@"SPCC|Silicon Power", "Silicon Power"), (@"Patriot|Viper", "Patriot"), (@"Transcend|TS\d+G", "Transcend"),
        (@"Plextor|PX-", "Plextor"), (@"OCZ", "OCZ"), (@"MSI", "MSI"), (@"Acer|Predator", "Acer"), (@"Mushkin|MKN", "Mushkin"), (@"Netac", "Netac"), (@"fanxiang", "Fanxiang"), (@"Apacer", "Apacer"),
        (@"Verbatim", "Verbatim"), (@"KingSpec", "KingSpec"), (@"Kingchuxing", "Kingchuxing"), (@"Intenso", "Intenso"), (@"GOODRAM", "Goodram"), (@"Emtec", "Emtec"), (@"addlink", "addlink"), (@"INLAND", "Inland"),
    ];

    /// <summary>What a number begins with, and what that's sold as; "$1" is what the first bracket found. Only those that are sure: the rest go by their number.</summary>
    private static readonly (string Number, string Model, string Family)[] Numbers =
    [
        // Kingston
        (@"SKC3000", "KC3000", Stick), (@"SNV([23])S", "NV$1", Stick), (@"SNVS", "NV1", Stick), (@"SFYR", "FURY Renegade", Stick), (@"SA2000", "A2000", Stick), (@"SKC600", "KC600", Box),
        (@"SKC(1000|2000|2500)", "KC$1", Stick), (@"SA400M8", "A400", Stick), (@"SA400", "A400", Box), (@"SUV([345]00)M8", "UV$1", Stick), (@"SUV([345]00)", "UV$1", Box), (@"SV300", "SSDNow V300", Box),
        (@"SHFS37", "HyperX FURY", Box), (@"SHSS37", "HyperX Savage", Box),
        // Crucial
        (@"CT\d+(P[35])PSSD", "$1 Plus", Stick), (@"CT\d+([BM]X\d00)SSD1", "$1", Box), (@"CT\d+([BM]X\d00)SSD4", "$1", Stick), (@"CT\d+([PTE]\d{1,3})SSD", "$1", Stick),
        // WD: SSDs, then hard disks by the color they're sold in
        (@"WDS\w{4}1X0E", "WD_BLACK SN850", Stick), (@"WDS\w{4}2X0E", "WD_BLACK SN850X", Stick), (@"WDS\w{4}3X0E", "WD_BLACK SN770", Stick), (@"WDS\w{4}4X0E", "WD_BLACK SN7100", Stick), (@"WDS\w{4}3X0C", "WD_BLACK SN750", Stick),
        (@"WDS\w{4}2B0C", "WD Blue SN550", Stick), (@"WDS\w{4}3B0C", "WD Blue SN570", Stick), (@"WDS\w{4}3B0E", "WD Blue SN580", Stick), (@"WDS\w{4}2G0C", "WD Green SN350", Stick), (@"WDS\w{4}1R0C", "WD Red SN700", Stick),
        (@"WDS\w{4}\dB0A", "WD Blue", Box), (@"WDS\w{4}\dG0A", "WD Green", Box), (@"WDS\w{4}\dR0A", "WD Red", Box), (@"WDS\w{4}\dB0B", "WD Blue", Stick), (@"WDS\w{4}\dG0B", "WD Green", Stick), (@"PC (SN\d{3}) ", "$1", Stick),
        (@"WD\d+(SPZX|SPCX|JPVX|LPVX|LPCX|LPZX|LPSX)", "WD Blue", SmallDisk), (@"WD\d+(BPKX|BEKT|BEKX|LPLX|SPSX)", "WD_BLACK", SmallDisk), (@"WD\d+([A-Z]P[A-Z]{2}|BE[A-Z]{2}|[BJ]FCX)", "", SmallDisk),
        (@"WD\d+(EZRX|EA[RDC][SX])", "WD Green", HardDisk), (@"WD\d+(EZ[A-Z]{2}|EARZ|AA[KL][A-Z])", "WD Blue", HardDisk), (@"WD\d+(EF|FF|KFG)", "WD Red", HardDisk), (@"WD\d+(FZ[A-Z]{2}|FAEX|FALS)", "WD_BLACK", HardDisk),
        (@"WD\d+(PUR|PUZ|EJR)", "WD Purple", HardDisk), (@"WD\d+(KRYZ|VRYZ|FRYZ)", "WD Gold", HardDisk),
        // Seagate
        (@"ST\d+DM\d", "BarraCuda", HardDisk), (@"ST\d+LM\d", "BarraCuda", SmallDisk), (@"ST\d+LX\d", "FireCuda", SmallDisk), (@"ST\d+DX\d", "FireCuda", HardDisk), (@"ST\d+(VN|NE|NT)\d", "IronWolf", HardDisk),
        (@"ST\d+(VX|VE)\d", "SkyHawk", HardDisk), (@"ST\d+NM\d", "Exos", HardDisk), (@"ST3\d+AS", "Barracuda", HardDisk),
        // Toshiba and HGST
        (@"HDWD1", "P300", HardDisk), (@"HDW[EFR]", "X300", HardDisk), (@"HDW[GNQ]", "N300", HardDisk), (@"M[QK]\d\d", "", SmallDisk), (@"HT[SE]\d", "Travelstar", SmallDisk), (@"HD[SNT]\d", "Deskstar", HardDisk), (@"HU[SAH]\d", "Ultrastar", HardDisk),
        // The others
        (@"MZVL2", "PM9A1", Stick), (@"MZVLB", "PM981", Stick), (@"MZVLW", "PM961", Stick), (@"MZVLQ", "PM991", Stick), (@"MZ-?(V|N)", "", Stick), (@"MZ-?7", "", Box),
        (@"SSDPEKNW\w+T8", "660p", Stick), (@"SSDPEKNW\w+T9", "665p", Stick), (@"SSDPEKNU", "670p", Stick), (@"SSDPEKKW\w+7", "600p", Stick), (@"SSDPEKKW\w+8", "760p", Stick), (@"SSDPFKKW", "P44 Pro", Stick), (@"SSDPFKNU", "P41 Plus", Stick),
        (@"SHGP31", "Gold P31", Stick), (@"SHPP41", "Platinum P41", Stick), (@"SHGS31", "Gold S31", Box), (@"SX(\d{4})PNP", "XPG SX$1 Pro", Stick), (@"SX(\d{4})LNP", "XPG SX$1 Lite", Stick), (@"SX(\d{4})NP", "XPG SX$1", Stick),
        (@"TM8FP6", "MP33", Stick), (@"TM8FP4", "MP34", Stick), (@"SB-RKT4P", "Rocket 4 Plus", Stick), (@"SB-RKTQ", "Rocket Q", Stick), (@"SB-ROCKET", "Rocket", Stick), (@"SDSSDH3", "Ultra 3D", Box), (@"SDSSDA|SSD PLUS", "SSD PLUS", Box), (@"HD\d{3}[A-Z]{2}", "Spinpoint", HardDisk),
    ];

    public static DriveModel Of(Drive drive)
    {
        // "NVMe" and "ATA" say how it's connected, not who made it.
        string vendor = Regex.IsMatch(drive.Vendor, @"^(NVMe|ATA|SCSI|\(.*)?$", RegexOptions.IgnoreCase) ? "" : drive.Vendor + " ";
        string text = HardwareNames.Tidy(Regex.Replace(vendor + drive.Product, @"(?<!\bWD)_|^NVMe\s+|\b(ATA|SCSI) (Disk|Device)\b", " ", RegexOptions.IgnoreCase));
        string size = SizeOf(drive.Bytes), brand = "", rest = text;
        foreach (var (start, name) in Brands)
        {
            // Its name goes, also from behind: "KXG60ZNV512G KIOXIA". A number that says whose it is stays, and so does the name of a line of products.
            if (Regex.Match(text, $@"^({start})", RegexOptions.IgnoreCase) is { Success: true } first)
                brand = name;
            else if (Regex.IsMatch(text, $@"\s{Regex.Escape(name)}\b", RegexOptions.IgnoreCase))
                (brand, first) = (name, Match.Empty);
            else
                continue;
            bool isName = Regex.IsMatch(first.Value, @"^[A-Za-z -]+$") && Regex.IsMatch(text[first.Length..], @"^([\s_-]|$)") && !Regex.IsMatch(first.Value, "^(Force|SSD|.*Cuda|IronWolf|WD |Predator|Viper|AORUS|XPG)", RegexOptions.IgnoreCase);
            rest = Regex.Replace(isName ? text[first.Length..].Trim(' ', '-') : text, $@"\s{Regex.Escape(name)}\b", "", RegexOptions.IgnoreCase);
            break;
        }

        string family = drive.IsHardDisk ? HardDisk : drive.Bus == Drives.Nvme || Regex.IsMatch(text, @"\bM\.?2\b|2280", RegexOptions.IgnoreCase) ? Stick : drive.Bus is Drives.Sata or 3 ? Box : Stick;
        foreach (var (number, model, looks) in Numbers)
        {
            if (Regex.Match(rest, $@"(?<![A-Z0-9])({number})", RegexOptions.IgnoreCase) is not { Success: true } found)
                continue;
            // What's behind the hyphen is about its firmware: "WD10EZEX-08WN4A0".
            string all = Regex.Match(rest[found.Index..], "^[A-Z0-9]+", RegexOptions.IgnoreCase).Value.ToUpperInvariant();
            string its = model.Length == 0 ? all : model.Replace("$1", found.Groups[2].Value.ToUpperInvariant());
            // Many different ones are sold as "WD Blue" or "BarraCuda": then it's the number that says which.
            bool isLine = model.Length > 0 && (looks is HardDisk or SmallDisk || Regex.IsMatch(model, @"^WD[ _]\w+$"));
            return new DriveModel(brand, its, isLine ? all : "", looks, size, IsKnown: model.Length > 0);
        }

        // It says itself what it's called, with this and that around it.
        rest = Regex.Replace(rest, @"\b\d+(\.\d+)?\s?[GT]B?\b|\b(SSD|NVMe|PCI-?e|M\.2|SATA|Series|Solid State (Disk|Drive)|with Heatsink|Gen ?\d(x\d)?|Disk|Drive|HDD)\b", " ", RegexOptions.IgnoreCase);
        rest = HardwareNames.Tidy(rest).Trim(' ', '-');
        if (Regex.Match(rest, @"^.*?\b(FireCuda|BarraCuda|IronWolf)( \w+)?", RegexOptions.IgnoreCase) is { Success: true } seagate) // "FireCuda 530 ZP1000GM30013"
            rest = seagate.Value;
        if (brand == "WD" && Regex.IsMatch(rest, "^(Blue|Green|Red|Black)", RegexOptions.IgnoreCase))
            rest = "WD " + rest;
        rest = Regex.Replace(rest, @"^WD[ _]BLACK", "WD_BLACK", RegexOptions.IgnoreCase);
        // A long number is only for who orders it from the factory. Behind a name it says nothing more ("PC801 HFS001TEJ9X115N"); alone, it's all there is.
        const string code = @"(?=\S*\d\S*\d\S*\d)[A-Z0-9]{8,}(-\S+)?$";
        rest = Regex.Replace(rest, @"(?<=\S)\s+" + code, "", RegexOptions.IgnoreCase);
        bool isCode = Regex.IsMatch(rest, "^" + code, RegexOptions.IgnoreCase);
        if (isCode)
            rest = rest.Split('-')[0];
        return new DriveModel(brand, rest, "", family, size, IsKnown: rest.Length > 0 && !isCode && brand.Length > 0);
    }

    /// <summary>What's on the box: thousands, and "2TB" also for the 2048 GB that some have.</summary>
    internal static string SizeOf(long bytes)
    {
        double gb = Math.Round(bytes / 1e9), tb = gb / 1000;
        if (gb < 1)
            return "";
        if (gb < 995)
            return FormattableString.Invariant($"{gb:0}GB");
        double whole = Math.Round(tb);
        return (Math.Abs(tb - whole) / tb < 0.025 ? whole : tb).ToString("0.##", CultureInfo.InvariantCulture) + "TB";
    }
}
