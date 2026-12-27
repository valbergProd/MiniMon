using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MiniMon;

/// <summary>
/// Which model a graphics card is. The card itself only has a number for that, so it's looked up in two lists that others keep: OpenRGB's, and the
/// PCI ID Project's. They're got whole and looked through on this PC, so nobody learns which card it is. Together they know about four in ten of the cards made since 2018.
/// </summary>
internal static class CardLists
{
    // GitHub has both, and it's where MiniMon looks for its own updates: so that's nobody new.
    internal const string OpenRgb = "https://raw.githubusercontent.com/CalcProgrammer1/OpenRGB/master/pci_ids/pci_ids.h";
    internal const string PciIds = "https://raw.githubusercontent.com/pciutils/pciids/master/pci.ids";

    /// <summary>The largest they may be. The second has 1.7 MB.</summary>
    internal const int Most = 8_000_000;

    private const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>What the card is called; "" if neither list has it, and null if they couldn't be had.</summary>
    /// <param name="key">The chip's maker, the chip, and the board, as in <see cref="HardwarePart.Key"/>.</param>
    /// <param name="chip">"GeForce RTX 4070", from the driver.</param>
    /// <param name="get">Gets a file from the internet.</param>
    public static string? Find(string key, string chip, Func<string, byte[]> get)
    {
        if (Regex.Match(key, "^([0-9A-F]{4})-([0-9A-F]{4})-([0-9A-F]{4})([0-9A-F]{4})$") is not { Success: true } id)
            return "";
        var (vendor, device, number, owner) = (id.Groups[1].Value, id.Groups[2].Value, id.Groups[3].Value, id.Groups[4].Value);
        string maker = HardwareParts.MakerOf(uint.Parse(vendor, NumberStyles.HexNumber), uint.Parse(owner, NumberStyles.HexNumber)) ?? (owner == vendor ? vendor switch { "10DE" => "NVIDIA", "8086" => "Intel", _ => "AMD" } : "");
        if (maker.Length == 0)
            return "";
        bool all = true;
        foreach (var (list, look) in new (string, Func<string, string?>)[]
        {
            (OpenRgb, text => InOpenRgb(text, device, number, maker, chip)), (PciIds, text => InPciIds(text, vendor, device, owner, number, maker, chip)),
        })
            try
            {
                if (look(Encoding.UTF8.GetString(get(list))) is string name)
                    return name;
            }
            catch (PictureFetch.Failed)
            {
                all = false;
            }
        return all ? "" : null;
    }

    // ---- The lists -----------------------------------------------------------------------------

    /// <summary>It's a piece of program text: "#define MSI_RTX4070_GAMING_X_TRIO_SUB_DEV 0x5136". Makers use a number again for another chip, but that's in the name.</summary>
    internal static string? InOpenRgb(string list, string device, string number, string maker, string chip)
    {
        var all = Regex.Matches(list, @"^#define\s+(\w+)\s+0x([0-9A-F]{4})\b", Any | RegexOptions.Multiline).Select(m => (Name: m.Groups[1].Value.ToUpperInvariant(), Number: m.Groups[2].Value.ToUpperInvariant())).ToList();
        // AMD's chips have a name of their own there, as one can be in cards that are sold as different ones.
        var codes = all.Where(d => d.Number == device).Select(d => Regex.Match(d.Name, @"^AMD_([A-Z]+\d*)\w*?_DEV\d*$")).Where(m => m.Success).Select(m => m.Groups[1].Value).ToHashSet();
        var names = new List<string>();
        foreach (string its in maker == "GALAX" ? [maker, "KFA2"] : new[] { maker }) // the second is what they're called in Europe
            foreach (string name in all.Where(d => d.Number == number && !Regex.IsMatch(d.Name, @"_VEN$|(?<!_SUB)_DEV\d*$")).Select(d => d.Name).Where(n => n.StartsWith(its.ToUpperInvariant() + "_", StringComparison.Ordinal)))
            {
                string text = Sold(Regex.Replace(name[(its.Length + 1)..], @"_SUB_DEV.*$", "").Replace('_', ' '));
                if ((PictureSearch.Chip.IsMatch(text) || codes.Any(c => Regex.IsMatch(text, $@"\b{c}\b"))) && Named(its, chip, text) is string named)
                    names.Add(named);
            }
        return names.MinBy(n => n.Length); // more than one: the plainest, which is what they have in common
    }

    /// <summary>"RTX4070TIS" is sold as "RTX 4070 Ti SUPER", and "NAVI21 6900XT" as "RX 6900 XT".</summary>
    private static string Sold(string text) => Regex.Replace(Regex.Replace(text, @"(?<=\d{4})(TI)?S\b", "$1 SUPER"), @"(?<=\bNAVI\d\d )(?=\d{4})", "RX ");

    /// <summary>
    /// Lines without a tab are chip makers, those with one are their chips, and those with two the cards they're on:
    /// "1462 3892  RTX 3080 10GB GAMING X TRIO", or "148c 2414  Navi 21 XTXH [PowerColor Red Devil RX 6900 XT Ultimate]".
    /// </summary>
    internal static string? InPciIds(string list, string vendor, string device, string owner, string number, string maker, string chip)
    {
        string its = vendor.ToLowerInvariant() + "  ", chips = $"\t{device.ToLowerInvariant()}  ", card = $"\t\t{owner} {number}  ".ToLowerInvariant();
        bool ofMaker = false, ofChip = false;
        foreach (var line in list.AsSpan().EnumerateLines())
        {
            if (line.Length == 0 || line[0] == '#')
                continue;
            if (line.StartsWith("\t\t"))
            {
                if (!ofChip || !line.StartsWith(card))
                    continue;
                string name = line[card.Length..].Trim().ToString();
                if (name.Contains(" / ")) // it's one of these
                    return null;
                var parts = Regex.Match(name, @"^(.*?)\s*\[(.+)\]$");
                return Named(maker, chip, !parts.Success ? name : PictureSearch.Chip.IsMatch(parts.Groups[2].Value) ? parts.Groups[2].Value : $"{parts.Groups[1].Value} {parts.Groups[2].Value}");
            }
            if (line[0] == '\t')
                ofChip = ofMaker && line.StartsWith(chips);
            else
                (ofMaker, ofChip) = (line.StartsWith(its), false);
        }
        return null;
    }

    // ---- What it's called ------------------------------------------------------------------------

    /// <summary>What says nothing about which card it is, or isn't on its box: its maker and chip, its memory, and what the lists tell their entries apart by.</summary>
    private static readonly Regex Noise = new("^(" +
        "ASUS|MSI|GIGABYTE|EVGA|ZOTAC|PNY|PALIT|GAINWARD|SAPPHIRE|POWERCOLOR|XFX|ASROCK|ASRK|GALAX|COLORFUL|SPARKLE|NVIDIA|AMD|INTEL|GEFORCE|RADEON|ARC|NAVI|POLARIS|VEGA|[RG]TX?|RX|TI|SUPER|XTX?H?|XL|GRE|" +
        @"[A-Z0]?\d{1,2}G[BCOD]?|\d{1,2}GD\d\w*|G?DDR\d\w*|HBM\d?|\d+SP|\d+GBPS|(NAVI|POLARIS|VEGA|AD|GA|GB|TU)\d\w*|LHR|LEGACY|ALT|REV\d*|V\d+|\d\.\d|\d{1,2}|[A-Z]0\d|\d{3}[A-Z]|[0-9A-F]{4}|" +
        @"GRAPHICS|CARD|VIDEO|GPU|MOTHERBOARD|(?=\S*\d)\w+-\S+|[^DSWXZ])$", Any);

    /// <summary>Lines that only one maker has. If the card is another's, the list is wrong.</summary>
    private static readonly Dictionary<string, string> Lines = new()
    {
        ["Strix"] = "ASUS", ["TUF"] = "ASUS", ["Ventus"] = "MSI", ["Suprim"] = "MSI", ["AORUS"] = "Gigabyte", ["Windforce"] = "Gigabyte", ["FTW3"] = "EVGA", ["Trinity"] = "Zotac",
        ["Nitro+"] = "Sapphire", ["Pulse"] = "Sapphire", ["Devil"] = "PowerColor", ["Hellhound"] = "PowerColor", ["Speedster"] = "XFX", ["Challenger"] = "ASRock",
    };

    /// <summary>"MSI GeForce RTX 4070 Gaming X Trio" from what a list says about it; null if that's no more than the maker and the chip, or about another chip.</summary>
    internal static string? Named(string maker, string chip, string text)
    {
        text = Regex.Replace(text, @"\bNITRO PLUS\b", "NITRO+", Any);
        text = Regex.Replace(text, @"\b1 CLICK\b", "1-Click", Any);
        text = Regex.Replace(text, @"(?<=\d{3})D\b", "", Any); // the 5090 D for China
        text = Regex.Replace(text, @"/(?=\d{3})", " RX "); // "RX 570/580/590"
        var chips = PictureSearch.Chips(text);
        if (chips.Count > 0 && !chips.Overlaps(PictureSearch.Chips(chip)))
            return null;
        var at = PictureSearch.Chip.Match(text);
        List<string> before = Words(at.Success ? text[..at.Index] : ""), after = Words(at.Success ? PictureSearch.Chip.Replace(text[(at.Index + at.Length)..], " ") : text);

        // Where the words go on the box is each maker's own way.
        if (maker == "ASUS")
        {
            if (Regex.IsMatch(text, @"\b[O0]\d{1,2}G\b", Any) && !after.Contains("OC")) // "O24G": the faster of two
                after.Add("OC");
            foreach (string first in new[] { "ROG", "Strix", "LC", "Dual" })
                if (after.Remove(first))
                    before.Add(first);
            if (before.IndexOf("Strix") is >= 0 and var strix && !before.Contains("ROG") && !before.Contains("AREZ"))
                before.Insert(strix, "ROG");
            after.Remove("Gaming");
            if (before.IndexOf("TUF") is >= 0 and var tuf && !before.Contains("Gaming"))
                before.Insert(tuf + 1, "Gaming");
        }
        else if (maker is "Sapphire" && before.Count == 0)
            (before, after) = (after.Where(w => w != "OC").ToList(), after.Where(w => w == "OC").ToList());
        if (before.Concat(after).All(w => w == "OC") || before.Concat(after).Any(w => Lines.GetValueOrDefault(w, maker) != maker))
            return null;
        string name = HardwareParts.Safe(string.Join(' ', [maker, .. before, chip, .. after]));
        return name.Length <= 64 ? name : null;
    }

    private static List<string> Words(string text) =>
        Regex.Split(text, @"[\s,/()\[\]]+").Select(w => w.Trim('-', '.')).Where(w => w.Length > 0 && !Noise.IsMatch(w)).Select(Cased).Distinct().ToList();

    /// <summary>"Gaming" for "GAMING", but "OC" and "FTW3" stay as they are.</summary>
    private static string Cased(string word) => word.ToUpperInvariant() switch
    {
        "FE" => "Founders Edition", "IGAME" => "iGame", "GAMEROCK" => "GameRock", "GAMINGPRO" => "GamingPro", "PROART" => "ProArt", "ULTRAW" => "Ultra W", "PH" => "Phoenix", "RED" => "Red",
        "OCV" or "OCV2" => "OC", "AORUS" or "AREZ" or "MERC" or "SWFT" or "QICK" or "ARGB" => word.ToUpperInvariant(),
        var w when w == word && w.Length > 3 && !w.Any(char.IsDigit) => string.Create(CultureInfo.InvariantCulture, $"{w[0]}{w[1..].ToLowerInvariant()}"),
        _ => word,
    };
}
