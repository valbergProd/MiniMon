using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace MiniMon;

/// <summary>A free photo that MiniMon knows the address of, with who made it and what they ask for in return.</summary>
/// <param name="Title">What it shows, down to the model.</param>
/// <param name="File">Its name on Wikimedia Commons.</param>
/// <param name="Area">Where in it the part is, if that's a rectangle on something that can't be cut away: its left, top, right and bottom, in thousandths of the photo.</param>
/// <param name="Turns">Quarter turns to the right that bring it upright.</param>
internal sealed record KnownPhoto(string Title, string File, string Author, string License, (int Left, int Top, int Right, int Bottom)? Area = null, int Turns = 0)
{
    public string Credit => $"{Author}, {License}, Wikimedia Commons";

    /// <summary>In one of the sizes Wikimedia keeps ready, 960 pixels wide: others it refuses. The folders are the beginning of the name's MD5.</summary>
    public string Address
    {
        get
        {
            string name = File.Replace(' ', '_'), hash = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(name))).ToLowerInvariant();
            name = Uri.EscapeDataString(name).Replace("%40", "@");
            return $"https://thumb.wikimedia.org/wikipedia/commons/thumb/{hash[0]}/{hash[..2]}/{name}/960px-{name}";
        }
    }

    /// <summary>The part, from the whole photo.</summary>
    public Pixels Within(Pixels photo) => Area is var (left, top, right, bottom)
        ? photo.Part(Rectangle.FromLTRB((photo.Width * left + 999) / 1000, (photo.Height * top + 999) / 1000, photo.Width * right / 1000, photo.Height * bottom / 1000)).Turned(Turns)
        : photo.Turned(Turns);
}

/// <summary>
/// Free photos from Wikimedia Commons. Of processors, because shops show the box they come in; and one for each other kind of part, for when no shop
/// has anything like it. They aren't part of MiniMon: a PC gets the few it needs, straight from Wikimedia.
/// </summary>
internal static class KnownPhotos
{
    private const string By4 = "CC BY 4.0", BySa4 = "CC BY-SA 4.0", BySa3 = "CC BY-SA 3.0", Fal = "Free Art License", Cc0 = "CC0";
    private const string Fritz = "Fritzchens Fritz", Halicki = "Jacek Halicki", Leo = "PantheraLeo1359531", Smial = "Smial", Spekking = "Raimond Spekking", Sting = "Eric Gaba (Sting)", Streetcar = "4300streetcar";

    /// <summary>Memory for desktops: with a heat spreader, and without.</summary>
    private static readonly KnownPhoto[] Modules =
    [
        new("Corsair Vengeance RGB DDR5", "2023 Pamięci Corsair Vengeance RGB.jpg", Halicki, BySa4),
        new("Micron DDR5 module", "Micron MTC40F204681RC48BA1R HOF1690 RAW-Export 000110cens.png", Leo, By4),
        new("Samsung DDR4 module", "Samsung DDR4-RAM 20210612 001.png", Leo, By4),
    ];

    private static readonly KnownPhoto[] Boards = [new("ASUS ROG STRIX Z690-A GAMING WIFI", "2023 Płyta główna Asus ROG STRIX Z690-A GAMING WIFI.jpg", Halicki, BySa4)];

    /// <summary>By what they look like (<see cref="HardwarePart.Family"/>), the most typical first.</summary>
    private static readonly Dictionary<string, KnownPhoto[]> All = new()
    {
        ["LGA1700"] =
        [
            new("Intel Core i7-12700K", "Intel CPU Core i7 12700K Alder Lake top.jpg", Sting, BySa4),
            new("Intel Core i7-12700KF", "2023 Intel Core i7 12700KF (3).jpg", Halicki, BySa4),
            new("Intel Core i5-12400F", "Intel@intel7(10nmESF)@AlderLake@ADL-S(6P+0E)@i5-12400F@SRL5Z DSCx01@VIS (52402436460).jpg", Fritz, Cc0, (50, 60, 948, 938), 3),
            new("Intel Core i5-13600K", "Intel Core i5 13600K.jpg", Streetcar, By4, (124, 61, 888, 935)),
            new("Intel Core i7-13700K", "Intel Core i7 13700K.jpg", Streetcar, By4, (93, 36, 926, 941)),
            new("Intel Core i9-14900KF", "Intel i9-14900KF CPU.jpg", "Pstrahl", BySa4),
        ],
        ["LGA1200"] = [new("Intel Core i5-11400", "Intel Core i5 11400.jpg", Streetcar, By4)],
        ["LGA1151"] =
        [
            new("Intel Core i7-6700K", "Intel CPU Core i7 6700K Skylake top.jpg", Sting, BySa4),
            new("Intel Core i7-8700", "2023 Intel Core i7 8700 (2).jpg", Halicki, BySa4),
            new("Intel Core i5-8400", "Intel core i5-8400 top IMGP6108 smial wp.jpg", Smial, Fal, (26, 27, 970, 972)),
            new("Intel Core i5-6500", "IntelCorei5-6500-Skylake.jpg", "TheStriker", BySa4, (160, 252, 880, 798)),
        ],
        ["LGA1155"] =
        [
            new("Intel Core i7-2600K", "Intel CPU Core i7 2600K Sandy Bridge top.jpg", Sting, BySa3),
            new("Intel Core i5-2500", "Intel core i5-2500 top IMGP9336 wp.jpg", Smial, Fal, (48, 52, 950, 956)),
            new("Intel Core i7-3770", "Intel Core i7-3770.jpg", "Jud McCranie", BySa4, (223, 48, 836, 960)),
            new("Intel Core i5-4570", "Intel core i5-4570 obverse.jpg", "Rjluna2", BySa4, (99, 103, 877, 862)),
        ],
        ["LGA2011"] = [new("Intel Core i7-5820K", "Core i7-5820K IMGP5817 smial wp.jpg", Smial, Fal, (52, 29, 951, 799))],
        ["AM5"] =
        [
            new("AMD Ryzen 9 9950X", "AMD Ryzen 9 9950X.jpg", Streetcar, By4, (112, 100, 892, 878)),
            new("AMD Ryzen 5 9600X", "AMD@4nmCCD(6nmIOD)@Zen5@Granite Ridge@Ryzen 5 9600X@100-000001405 BY 2429SUY 9AEQ579S40073 DSCx01.jpg", Fritz, Cc0, (52, 51, 948, 947)),
            new("AMD Ryzen 5 7600", "AMD Ryzen 5 7600 top IMGP6773 smial wp.jpg", Smial, Fal, (15, 17, 977, 978)),
            new("AMD Ryzen 7 7800X3D", "AMD@5nmCCD(6nmIOD)@Zen4@Raphael@Ryzen 7 7800X3D@100-000000910 BS 2312PGY 9LW3390030138 DSCx01.jpg", Fritz, Cc0, (52, 49, 945, 949)),
            new("AMD Ryzen 9 7900X", "AMD Ryzen 9 7900X.jpg", "CristoCalis", BySa4),
        ],
        ["AM4"] =
        [
            new("AMD Ryzen 5 5600X", "AMD Ryzen 5 5600X.jpg", "Phiarc", BySa4, (5, 5, 995, 995)),
            new("AMD Ryzen 7 5700X", "AMD Ryzen 7 5700X 1.jpg", "Qurren", BySa4),
            new("AMD Ryzen 7 5800X3D", "AMD Ryzen 7 5800X3D.jpg", "Phiarc", BySa4, (5, 7, 995, 993)),
            new("AMD Ryzen 7 3700X", "AMD Ryzen 7 3700X top IMGP3165 smial wp.jpg", Smial, Fal, (17, 19, 979, 980)),
            new("AMD Ryzen 5 3400G", "AMD Ryzen 5 3400G.jpg", "Phiarc", BySa4, (5, 6, 995, 994)),
            new("AMD Ryzen 5 2600", "AMD Ryzen 5 2600 (39851733273) remix transparent.png", Fritz, Cc0),
        ],
        ["AM3"] = [new("AMD Phenom II X6 1090T", "AMD Phenom II X6 1090T (HDT90ZFBK6DGR) CPU-top PNr°0293.jpg", "D-Kuru", BySa3 + " AT", (63, 64, 936, 934))],
        ["Threadripper"] = [new("AMD Ryzen Threadripper 7970X", "AMD Ryzen Threadripper 7970X 20240406 HOF1786-HDR RAW-Export 000180.png", Leo, By4)],
        ["chip"] =
        [
            new("Intel Core i3-8121U", "Intel@10nm@CannonLake@PalmCoveCores - GT2-Gen10 IGP RadeonRX540@Core i3-8121U@NUC8I3CYSM DSCx01@VIS.jpg", Fritz, Cc0, (193, 384, 572, 573)),
            new("AMD A10-4600M", "AMD A10-4600M (AM4600DEC44HJ) APU-top PNr°0811.jpg", "D-Kuru", BySa4),
        ],
        ["DDR5"] = Modules, ["DDR4"] = Modules,
        [HardwarePart.Short] = [new("Micron module for laptops", "Micron MTA4ATF51264HZ-2G3E2-9993.jpg", Spekking, BySa4)],
        ["3 fans"] = [new("Gigabyte GeForce RTX 4070 Aero OC", "2023 Gigabyte GeForce RTX 4070 Aero OC 12GB (6).jpg", Halicki, BySa4)],
        ["2 fans"] = [new("ASUS Cerberus GeForce GTX 1070 Ti", "ASUS GTX 1070 Ti.jpg", "Tiia Monto", BySa4)],
        ["1 fan"] = [new("GeForce GTX 1080 Ti Founders Edition", "GeForce GTX 1080ti Front.jpg", "Kaptainvet", BySa4)],
        ["laptop"] = [new("Lenovo G500s", "Lenovo G500s laptop-2903.jpg", Spekking, BySa4)],
        [DriveModels.Stick] = [new("Samsung 990 PRO", "Samsung MZ-V9P4T0 (Samsung 990 PRO 4TB) 20250226 002.png", Leo, By4)],
        [HardwareParts.Atx] = Boards, [HardwareParts.MicroAtx] = Boards, [HardwareParts.MiniItx] = Boards,
    };

    public static IEnumerable<KnownPhoto> Everything => All.Values.SelectMany(p => p).Distinct();

    /// <summary>
    /// Those of the part itself, or else up to three of what looks most like it, the closest first. Processors for the same socket differ in what's
    /// printed on them: the nearer the numbers, the less. With memory, it's the heat spreader that makes the difference.
    /// </summary>
    public static IReadOnlyList<KnownPhoto> Of(HardwarePart part)
    {
        // Nobody has given away a photo of one for LGA1851 yet. They look like the last ones before.
        var (family, number) = part.Family == "LGA1851" ? ("LGA1700", int.MaxValue) : (part.Family, NumberOf(part.Name));
        if (!All.TryGetValue(family, out var photos))
            return [];
        if (photos.Where(p => p.Title == part.Model).ToList() is { Count: > 0 } exact)
            return exact;
        string maker = part.Name.Split(' ')[0] + " ";
        var same = photos.Where(p => p.Title.StartsWith(maker, StringComparison.OrdinalIgnoreCase)).ToList();
        return (same.Count > 0 ? same : photos.ToList())
            .OrderBy(p => number == 0 ? 0 : Math.Abs(NumberOf(p.Title) - number))
            .ThenBy(p => part.Kind == PictureKind.Memory && IsPlain(p.Title) != IsPlain(part.Name))
            .ThenBy(p => part.Kind == PictureKind.Memory && !p.Title.Contains(part.Family))
            .Take(3).ToList();
    }

    /// <summary>12700 for an i7-12700K, 5800 for a Ryzen 7 5800X3D; 0 for names without a number that says how new it is.</summary>
    private static int NumberOf(string name) =>
        Regex.Match(name, @"\b(?:i\d-|Ryzen (?:\w+ )?\d (?:PRO )?)(\d{4,5})", RegexOptions.IgnoreCase) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

    /// <summary>Memory without a heat spreader: a green board with chips on it.</summary>
    private static bool IsPlain(string name) => Regex.IsMatch(name, @"^(Samsung|SK hynix|Micron|Kingston(?! (FURY|HyperX))|Crucial(?! (Ballistix|Pro))|Memory|(LP)?DDR\d)", RegexOptions.IgnoreCase);
}
