using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiniMon;

/// <summary>
/// Asks UPCitemdb, a database of what shops sell, for a product, and picks from the answer what can be the one in the PC.
/// It needs no key, and allows two searches in 30 seconds and about 20 a day from one internet address.
/// </summary>
internal static class PictureSearch
{
    /// <summary>A product from the answer, with the addresses of its pictures, the most promising first.</summary>
    internal sealed record Hit(string Title, string[] Pictures, int Score);

    internal const string Service = "https://api.upcitemdb.com/prod/trial/search";

    public static string Address(string words, int offset) =>
        $"{Service}?s={Uri.EscapeDataString(words)}&match_mode=1&type=product{(offset > 0 ? $"&offset={offset}" : "")}";

    /// <summary>The products that fit, best first, and where the next page of the answer begins (0: that was all).</summary>
    public static (List<Hit> Hits, int Next) Read(byte[] answer, PictureKind kind, string name, string words)
    {
        var hits = new List<Hit>();
        using var json = JsonDocument.Parse(answer);
        var root = json.RootElement;
        int offset = Number(root, "offset"), total = Number(root, "total");
        if (root.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array)
            foreach (var item in items.EnumerateArray())
            {
                string title = PictureStore.Plain(Text(item, "title")), more = $"{Text(item, "brand")} {Text(item, "model")} {Text(item, "color")}";
                if (Score(title, more, kind, name, words) is not int score)
                    continue;
                var pictures = item.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.Array
                    ? images.EnumerateArray().Select(i => i.ValueKind == JsonValueKind.String ? Better(i.GetString()!) : null).OfType<string>().Distinct().OrderBy(Shop).Take(4).ToArray() : [];
                if (pictures.Length > 0)
                    hits.Add(new Hit(title, pictures, score));
            }
        // The answer's own order decides between equals.
        return (hits.Select((hit, i) => (hit, i)).OrderByDescending(h => h.hit.Score).ThenBy(h => h.i).Select(h => h.hit).ToList(), offset > 0 && offset < total ? offset : 0);
    }

    private static string Text(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
    private static int Number(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) ? n : 0;

    // ---- Is it the right product? --------------------------------------------------------------

    private const RegexOptions Any = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>Things that are sold for the product, or have it inside.</summary>
    private static readonly string Around = @"water\s?block|back\s?plate|bracket|holder|sag\b|riser|adapter|\bcables?\b|replacement|\bfans? for\b|sticker|\bskins?\b|\bmount|enclosure|\bdock|\bbattery|charger|sleeve|\bcase\b|protector|keyboard cover|empty box|box only|for parts|t-shirt|\bmanual\b";
    private static readonly string Computers = @"\b(gaming|desktop|mini|tower)\s(pc|desktop|computer)|desktop computer|computer desktop|prebuilt|all-in-one|windows 1\d|win 1\d|\bw11|workstation|\blaptop|notebook";

    /// <summary>How well it fits, or null if it's something else.</summary>
    internal static int? Score(string title, string more, PictureKind kind, string name, string words)
    {
        string all = $"{title} {more}";
        if (Regex.IsMatch(title, Around, Any))
            return null;
        int score = 0;
        switch (kind)
        {
            case PictureKind.GraphicsCard:
                // A whole PC has the card's name in it as well, but also a processor's and a drive's.
                if (Regex.IsMatch(title, Computers + @"|\bryzen\b|\bcore (i\d|ultra)|\bi[3579]-\d|\bssd\b|motherboard|\blaptop gpu", Any))
                    return null;
                var wanted = Chips(words);
                var here = Chips(title);
                if (wanted.Count > 0 ? here.Count == 0 || here.Any(c => !wanted.Contains(c)) : !HasNumbers(words, all))
                    return null;
                break;
            case PictureKind.Memory:
                // Laptops' modules are shorter. Each kind has the other's name in it at times ("desktop & laptop"), and then nobody knows.
                const string shorter = @"so[- ]?dimm|\blaptops?\b|\bnotebooks?\b|\b26[02][ -]?pin", others = @"\bdesktops?\b|(?<!so[- ]?)\bu?dimm\b|\bcore (i\d|ultra)|\bi[3579]-\d|\bryzen \d|windows 1\d";
                bool isShort = Regex.IsMatch(words, @"\blaptop\b", Any);
                if (Regex.IsMatch(title, shorter, Any) != isShort || Regex.IsMatch(title, isShort ? others : Computers, Any)
                    || Regex.IsMatch(title, @"\bserver\b|rdimm|registered|motherboard|\bssd\b|cooler", Any))
                    return null;
                string type = Regex.Match(words, @"\bDDR\d", Any).Value, there = Regex.Match(title, @"\bDDR\d", Any).Value;
                if (type.Length > 0 && there.Length > 0 && !type.Equals(there, StringComparison.OrdinalIgnoreCase))
                    return null;
                if (!Regex.IsMatch(words, @"\bmemory\b", Any) && !HasNumbers(words, all)) // it was the part number that was searched for
                    return null;
                break;
            case PictureKind.Processor:
                if (Regex.IsMatch(title, Computers + "|motherboard|cooler|graphics card|\\bssd\\b", Any) || !HasNumbers(words, all))
                    return null;
                break;
            case PictureKind.Laptop:
                if (!Tokens(words).Where(t => t is not ("laptop" or "gaming" or "notebook")).All(t => Has(all, t)))
                    return null;
                score -= Regex.Matches(title, @"bundle|\bhub\b|\bmouse\b|backpack|office|365", Any).Count * 2; // such pictures show the extras as well
                break;
        }

        // Another maker's isn't it.
        string maker = Tokens(words).FirstOrDefault(t => Regex.IsMatch(t, @"^[a-z][a-z.]+$") && t is not ("geforce" or "radeon" or "arc" or "graphics" or "rtx" or "gtx" or "rx" or "gt" or "amd" or "intel" or "nvidia")) ?? "";
        if (kind == PictureKind.GraphicsCard && maker.Length > 0 && !Has(all, maker) || kind == PictureKind.Memory && maker.Length > 0 && !Regex.IsMatch(all, Loose(maker), Any))
            return null;

        // What the name says beyond that ("TUF", "OG", "OC"): the more of it, the better.
        foreach (string t in Tokens(name).Distinct())
            if (Has(all, t))
                score += 2;
        if (IsOtherColor(all, name))
            score -= 3;
        if (Regex.IsMatch(all, @"refurbish|renewed|\bused\b|open.?box|pre-?owned|\bbundle\b", Any))
            score -= 3;
        return score;
    }

    private static bool IsOtherColor(string text, string name) =>
        Regex.IsMatch(text, @"\b(white|snow|pink|blue|red edition|silver|gold)\b", Any) && !Regex.IsMatch(name, @"\b(white|snow|pink|blue|red|silver|gold)\b", Any);

    /// <summary>Whether something that was found is the product itself, and not just one that fits as well: another line of the same maker has another cooler.</summary>
    /// <param name="isFirst">Whether the first of the part's words found it.</param>
    internal static bool IsSame(string title, HardwarePart part, bool isFirst)
    {
        string words = part.Words.FirstOrDefault("");
        // A part number or a laptop's name isn't found unless all of it is there, though not always in the title.
        if (part.Kind is PictureKind.Laptop or PictureKind.Processor || part.Kind == PictureKind.Memory && !Regex.IsMatch(words, @"\bmemory\b", Any))
            return isFirst;
        words = Regex.Replace(Chip.Replace(words, " "), @"\b(geforce|radeon|graphics card|(desktop|laptop) memory)\b", " ", Any);
        title = Regex.Replace(title, @"\bgaming (?=graphics|video|gpu|card)", " ", Any); // that's what it's for, and not Gigabyte's "Gaming"
        return !IsOtherColor(title, part.Name) && Tokens(words).All(t => t is "g.skill" or "corsair" or "teamgroup" ? Regex.IsMatch(title, Loose(t), Any) : Has(title, t));
    }

    /// <summary>A graphics chip, by the name it's sold under.</summary>
    internal static readonly Regex Chip = new(@"(?<![A-Z])(RTX|GTX|GT|RX|ARC|A(?=\d{3}\b)|B(?=\d{3}\b))[\s-]*([AB]?\d{3,4})(?!\d)[\s-]*(TI[\s-]*SUPER|TI(?![A-Z])|SUPER|XTX|XT(?![A-Z])|GRE|XL(?![A-Z]))?", Any);

    /// <summary>"RTX4070TI" from "GeForce RTX™ 4070 Ti" and from "ROG-STRIX-RTX4070TI-O12G": a 4070 is another card.</summary>
    internal static HashSet<string> Chips(string text) =>
        Chip.Matches(Regex.Replace(text, "[™®]", ""))
            .Select(m => (m.Groups[1].Value.Length == 1 ? "ARC" + m.Groups[1].Value + m.Groups[2].Value : m.Groups[1].Value + m.Groups[2].Value) + Regex.Replace(m.Groups[3].Value, @"[\s-]", ""))
            .Select(c => c.ToUpperInvariant()).ToHashSet();

    private static IEnumerable<string> Tokens(string text) => Regex.Split(text.ToLowerInvariant(), @"[\s,/()&]+").Where(t => t.Length > 1 || t.Length == 1 && char.IsDigit(t[0]));

    /// <summary>Whether every word with a digit in it is there, whatever stands between its parts.</summary>
    private static bool HasNumbers(string words, string text)
    {
        string flat = Regex.Replace(text, "[^A-Za-z0-9]", "");
        return Tokens(words).Where(t => t.Any(char.IsDigit) && t.Length > 1).All(t => flat.Contains(Regex.Replace(t, "[^a-z0-9]", ""), StringComparison.OrdinalIgnoreCase));
    }

    private static bool Has(string text, string word) => word switch
    {
        "oc" => Regex.IsMatch(text, @"\boc\b|overclock|-O\d+G", Any),
        _ => Regex.IsMatch(text, $@"(?<![A-Za-z0-9]){Regex.Escape(word)}(?![A-Za-z0-9])", Any),
    };

    /// <summary>"G.Skill" is "GSKILL" in some shops, and "Corsair" is "CRSR".</summary>
    private static string Loose(string maker) => maker switch { "g.skill" => @"g\.?\s?skill", "corsair" => "corsair|crsr", "teamgroup" => @"team\s?group|t-?force", _ => Regex.Escape(maker) };

    // ---- Which of its pictures? ----------------------------------------------------------------

    /// <summary>The picture itself where the shop's address asks for a small one, and always by https. Null: not an address MiniMon fetches from.</summary>
    internal static string? Better(string address)
    {
        if (address.Length > 600 || !Uri.TryCreate(address, UriKind.Absolute, out var u) || u.Scheme is not ("https" or "http") || u.HostNameType != UriHostNameType.Dns || !u.Host.Contains('.') || !u.IsDefaultPort || u.UserInfo.Length > 0)
            return null;
        var better = new UriBuilder(u) { Scheme = "https", Port = -1, Fragment = "" };
        if (Regex.IsMatch(u.Host, @"(^|\.)walmartimages\.(com|ca)$"))
            better.Query = "";
        return better.Uri.AbsoluteUri;
    }

    /// <summary>Which shop's pictures mostly show the product alone, from the front, on white.</summary>
    private static int Shop(string address)
    {
        string host = new Uri(address).Host;
        return host.EndsWith("neweggimages.com") ? 0 : host.EndsWith("walmartimages.com") ? 1 : host.EndsWith("bbystatic.com") ? 2 : host.EndsWith("r10s.com") || host.EndsWith("jet.com") ? 9 : 5;
    }

    /// <summary>How well a cut-out's shape is that of the product seen from the front, 0 to 3. A card beside its box is about as high as wide.</summary>
    internal static int Shape(PictureKind kind, int width, int height)
    {
        double wide = (double)width / height;
        (double least, double best, double most) = kind switch
        {
            PictureKind.GraphicsCard => (1.35, 1.75, 3.4), PictureKind.Memory => (1.1, 1.5, 6.0), PictureKind.Processor => (0.65, 0.78, 1.2), _ => (1.0, 1.2, 2.2),
        };
        return wide < least || wide > most * 1.3 ? 0 : wide < best || wide > most ? 1 : 3;
    }
}
