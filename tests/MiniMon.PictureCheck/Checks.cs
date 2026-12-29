using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Net.Sockets;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using MiniMon;

namespace PictureCheck;

/// <summary>Exit code 0 = all is well. See the project file for what it's about. With a folder as its argument, it leaves the cut-outs there to look at.</summary>
internal static partial class Checks
{
    private static bool _ok = true, _helperStarts;
    private static int _count;

    private static void Check(string what, bool pass, object? found = null)
    {
        _count++;
        _ok &= pass;
        if (!pass)
            Console.WriteLine($"  WRONG: {what}{(found is null ? "" : $" (it's {found})")}");
    }

    [STAThread]
    private static int Main(string[] args)
    {
        // Started by the checks themselves, as MiniMon starts itself.
        if (args is [PictureHelper.Argument])
            return PictureHelper.Serve((what, file) => what == GetOut ? new(null, TryToGetOut(Encoding.UTF8.GetString(file).Split('|'))) : PictureWork.Do(what, file));
        PictureHelper.Name = "MiniMon.PictureCheck"; // not the one that MiniMon has on this PC
        bool administrator = OrdinaryRights.IsElevated;
        OrdinaryRights.IsElevated = false;
        if (args is [PictureFinder.Argument, ..])
        {
            Server.Use(int.Parse(Environment.GetEnvironmentVariable("PICTURECHECK_PORT")!));
            return PictureFinder.Run(args[1..]);
        }

        Console.WriteLine($"On .NET {Environment.Version}");
        string work = Path.Combine(Path.GetTempPath(), $"minimon-pictures-{Environment.ProcessId}");
        Directory.CreateDirectory(work);
        string? look = args.Length > 0 ? Directory.CreateDirectory(args[0]).FullName : null;
        LetReadThis();
        try
        {
            using (var helper = PictureHelper.Start())
                _helperStarts = helper is not null;
            using var server = new Server();
            foreach (var (name, check) in new (string, Action)[]
            {
                ("what's in a PC", Parts), ("this PC", ThisPc), ("a card's model", Models), ("free photos", FreePhotos), ("an answer", Answers), ("addresses", Addresses), ("colors", Colors), ("drawings", DrawAll), ("models", ModelsTurn), ("spinning", Spins), ("around a picture", Surrounds), ("the live board's places", Places), ("what's kept of it", Kept), ("what moves on it", Moving), ("the live board", LiveBoard), ("cutting out", () => CutOuts(look)),
                ("ordinary rights", Rights), ("the folder", () => Folder(work)), ("a search", () => Search(work, server)), ("in MiniMon", () => InMiniMon(work, server)), ("letting go", () => LettingGo(work)), ("closed off", () => ClosedOff(work, server, administrator)),
                ("a reading that's lost", LostReading), ("sessions of games", Sessions), ("what's saved", () => Saving(work)), ("the administrator task", () => TheAdminTask(work)),
            })
            {
                var clock = Stopwatch.StartNew();
                int before = _count;
                try { check(); }
                catch (Exception e) { Check($"{name}: {e}", false); }
                Console.WriteLine($"{name}: {_count - before} checks in {clock.Elapsed.TotalSeconds:0.0} s");
            }
        }
        finally
        {
            PictureHelper.Forget();
            try { Directory.Delete(work, true); }
            catch (IOException) { }
        }
        Console.WriteLine(_ok ? $"All {_count} checks passed." : "Something is wrong.");
        return _ok ? 0 : 1;
    }

    /// <summary>MiniMon is one file, and lets the closed-off program read just that. The checks are a folder full of them.</summary>
    private static void LetReadThis()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        var rights = folder.GetAccessControl(AccessControlSections.Access);
        rights.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier("S-1-15-2-1"), FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(rights);
    }

    // ---- What's in a PC ----------------------------------------------------------------------

    private static RawHardware Pc(string gpu, uint vendor, uint board, string cpu, MemoryModule[] memory, bool laptop = false, string maker = "", string product = "", string version = "", bool? builtIn = null) =>
        new(gpu, vendor, 0x1234, board, builtIn, cpu, memory, laptop, maker, product, version);

    private static void Parts()
    {
        void Is(string what, HardwarePart part, PictureKind kind, string name, string family, params string[] words)
        {
            Check($"{what}: {name}", part.Name == name, part.Name);
            Check($"{what}: {name} is a {kind} like {family}", part.Kind == kind && part.Family == family, $"{part.Kind}, {part.Family}");
            Check($"{what}: {name} is searched for by its words", part.Words.SequenceEqual(words), string.Join(" | ", part.Words));
            Check($"{what}: {name} has nothing odd in its words", part.Words.All(w => w == HardwareParts.Safe(w)), string.Join(" | ", part.Words));
        }

        // A card that's known by its number down to the model, and another of the same maker.
        var exact = HardwareParts.Of(new("NVIDIA GeForce RTX 4090", 0x10DE, 0x2684, 0x88E61043, false, "12th Gen Intel(R) Core(TM) i7-12700", [new("Patriot", "3200 C16 Series", "DDR4", 2, 32768), new("Corsair", "CMHX8GD3200Z16H4", "DDR4", 2, 8192)], false));
        Is("desktop", exact[0], PictureKind.GraphicsCard, "ASUS TUF Gaming GeForce RTX 4090 OG OC", "3 fans", "ASUS TUF Gaming GeForce RTX 4090 OG", "ASUS GeForce RTX 4090 graphics card", "ASUS GeForce RTX 4090", "GeForce RTX 4090 graphics card");
        Is("desktop", exact[1], PictureKind.Memory, "Corsair Vengeance RGB Pro SL DDR4", "DDR4", "Corsair Vengeance RGB Pro SL DDR4 desktop memory", "Corsair DDR4 desktop memory");
        Is("desktop", exact[2], PictureKind.Processor, "Intel Core i7-12700", "LGA1700");
        Check("desktop: four modules", exact[1].Count == 4, exact[1].Count);
        Check("desktop: the parts are in their order", exact.Select(p => p.Part).SequenceEqual([PicturePart.Gpu, PicturePart.Ram, PicturePart.Cpu]));

        var other = HardwareParts.Of(Pc("AMD Radeon RX 7800 XT", 0x1002, 0x475D1DA2, "AMD Ryzen 7 7800X3D 8-Core Processor", [new("G.Skill", "F5-6000J3038F16G", "DDR5", 2, 16384)]));
        Is("desktop with AMD", other[0], PictureKind.GraphicsCard, "Sapphire Radeon RX 7800 XT", "3 fans", "Sapphire Radeon RX 7800 XT graphics card", "Sapphire Radeon RX 7800 XT", "Radeon RX 7800 XT graphics card");
        Is("desktop with AMD", other[1], PictureKind.Memory, "G.Skill Trident Z5 DDR5", "DDR5", "G.Skill Trident Z5 DDR5 desktop memory", "G.Skill DDR5 desktop memory");
        Is("desktop with AMD", other[2], PictureKind.Processor, "AMD Ryzen 7 7800X3D", "AM5");

        // Its chip maker's own number says nothing about who made the card.
        var unknown = HardwareParts.Of(Pc("NVIDIA GeForce GTX 1660", 0x10DE, 0x000010DE, "Intel(R) Core(TM) i5-9600K CPU @ 3.70GHz", []));
        Is("card of no known maker", unknown[0], PictureKind.GraphicsCard, "GeForce GTX 1660", "2 fans", "GeForce GTX 1660 graphics card", "GeForce GTX 1660");
        Is("memory that isn't known", unknown[1], PictureKind.Memory, "Memory", "DDR4");
        Is("card of no known maker", unknown[2], PictureKind.Processor, "Intel Core i5-9600K", "LGA1151");

        // Graphics in the processor: it's one picture.
        var built = HardwareParts.Of(Pc("Intel(R) UHD Graphics 770", 0x8086, 0x86941043, "13th Gen Intel(R) Core(TM) i5-13500", [new("Kingston", "KF552C40-16", "DDR5", 2, 16384)]));
        Check("graphics in the processor: both are the processor's", built[0].Key == built[2].Key && built[0].Part == PicturePart.Gpu && built[0].Kind == PictureKind.Processor, built[0]);
        Is("graphics in the processor", built[1], PictureKind.Memory, "Kingston FURY Beast DDR5", "DDR5", "Kingston FURY Beast DDR5 desktop memory", "Kingston DDR5 desktop memory");

        // In a laptop everything's soldered in: there, the picture is the laptop.
        var laptop = HardwareParts.Of(Pc("NVIDIA GeForce RTX 4070 Laptop GPU", 0x10DE, 0x10431043, "AMD Ryzen 9 8945HS w/ Radeon 780M Graphics", [new("Micron", "MT62F2G32D4DS", "LPDDR5", 4)], true, "ASUSTeK COMPUTER INC.", "ROG Zephyrus G14 GA403UI_GA403UI"));
        Is("laptop", laptop[0], PictureKind.Laptop, "ASUS ROG Zephyrus G14 GA403UI", "laptop", "ASUS ROG Zephyrus G14 GA403UI laptop", "ASUS ROG Zephyrus G14 laptop", "ASUS ROG Zephyrus laptop");
        Is("laptop", laptop[1], PictureKind.Memory, "Micron MT62F2G32D4DS", HardwarePart.Short);
        Is("laptop", laptop[2], PictureKind.Processor, "AMD Ryzen 9 8945HS", "chip");
        var nameless = HardwareParts.Of(Pc("NVIDIA GeForce RTX 3060 Laptop GPU", 0x10DE, 0x10251025, "11th Gen Intel(R) Core(TM) i7-11800H @ 2.30GHz", [new("Samsung", "M471A1K43DB1-CWE", "DDR4", 2, 8192)], true, "To Be Filled By O.E.M.", "System Product Name", "Default string"));
        Is("laptop without a name", nameless[0], PictureKind.Laptop, "GeForce RTX 3060 Laptop", "laptop", "RTX 3060 laptop");
        Is("laptop without a name", nameless[1], PictureKind.Memory, "Samsung M471A1K43DB1-CWE", HardwarePart.Short, "Samsung DDR4 laptop memory");
        Is("a module of no brand", HardwareParts.Of(Pc("", 0, 0, "", [new("", "", "DDR4", 2, 8192)]))[1], PictureKind.Memory, "DDR4 memory", "DDR4");
        // A virtual machine's memory doesn't say which kind it is, and that leaves no gap in its words.
        Is("memory of no kind", HardwareParts.Of(Pc("", 0, 0, "", [new("Microsoft", "None", "", 2, 8192)]))[1], PictureKind.Memory, "Microsoft None", "DDR4", "Microsoft desktop memory");
        Is("memory of no kind, in a known line", HardwareParts.Of(Pc("", 0, 0, "", [new("Corsair", "CMK32GX4M2B3200C16", "", 2, 16384)]))[1], PictureKind.Memory, "Corsair Vengeance LPX", "DDR4",
            "Corsair CMK32GX4M2B3200C16", "Corsair Vengeance LPX desktop memory", "Corsair desktop memory");
        Is("a module of no brand and no kind", HardwareParts.Of(Pc("", 0, 0, "", [new("", "", "", 2, 8192)]))[1], PictureKind.Memory, "Memory", "DDR4");
        foreach (var (part, isExact) in new[] { (exact[0], true), (exact[1], true), (other[0], false), (other[1], false), (unknown[0], false), (built[1], true), (laptop[0], true), (nameless[0], false), (nameless[1], false) })
            Check($"{part.Name}: {(isExact ? "that's what is searched for" : "it's only something like it that can be searched for")}", part.IsExact == isExact);
        // Below its picture in the ready-made design: what's on its box, or what the driver says if nobody knows whose it is, or it isn't a card.
        foreach (var (card, driver, called) in new[]
        {
            (exact[0], "NVIDIA GeForce RTX 4090", "ASUS TUF Gaming GeForce RTX 4090 OG OC"), (other[0], "AMD Radeon RX 7800 XT", "Sapphire Radeon RX 7800 XT"),
            (unknown[0], "NVIDIA GeForce GTX 1660", "NVIDIA GeForce GTX 1660"), (built[0], "Intel UHD Graphics 770", "Intel UHD Graphics 770"),
            (laptop[0], "NVIDIA GeForce RTX 4070 Laptop GPU", "NVIDIA GeForce RTX 4070 Laptop GPU"),
        })
            Check($"{driver} is called {called}", HardwareParts.CardName(card, driver) == called, HardwareParts.CardName(card, driver));

        Check("Lenovo has the name in another place", HardwareParts.LaptopName("LENOVO", "21HD0051MX", "ThinkPad T14s Gen 4") == "Lenovo ThinkPad T14s Gen 4", HardwareParts.LaptopName("LENOVO", "21HD0051MX", "ThinkPad T14s Gen 4"));
        Check("a name nobody filled in is none", HardwareParts.LaptopName("To Be Filled By O.E.M.", "System Product Name", "Default string") == "");

        foreach (var (name, socket) in new[]
        {
            ("Intel Core Ultra 7 265K", "LGA1851"), ("Intel Core Ultra 7 155H", "chip"), ("Intel Core i9-14900KS", "LGA1700"), ("Intel Core i5-11400F", "LGA1200"), ("Intel Core i9-10900K", "LGA1200"), ("Intel Core i7-8700", "LGA1151"), ("Intel Core i9-9900K", "LGA1151"),
            ("Intel Core i7-4790K", "LGA1155"), ("Intel Core i5 750", "LGA1155"), ("Intel Core 2 Quad Q6600", "LGA1155"), ("Intel Pentium G4560", "LGA1151"), ("Intel Pentium Gold G7400", "LGA1700"), ("Intel Xeon E3-1230 v3", "LGA1155"),
            ("Intel Xeon E5-2680 v4", "LGA2011"), ("Intel Core i7-3820", "LGA2011"), ("Intel Core i7-5820K", "LGA2011"), ("Intel Core i7-7800X", "LGA2011"), ("Intel Core i9-10980XE", "LGA2011"),
            ("Intel Core i7-4800MQ", "chip"), ("Intel Core i7-1260P", "chip"), ("Intel Core i7-13700H", "chip"), ("AMD Ryzen 5 5600X", "AM4"), ("AMD Ryzen 9 9950X", "AM5"), ("AMD Ryzen 7 7840U", "chip"),
            ("AMD Ryzen Threadripper 3970X", "Threadripper"), ("AMD FX-8350", "AM3"), ("AMD Phenom II X4 965", "AM3"), ("AMD Athlon 3000G", "AM3"), ("AMD A10-7850K", "AM3"), ("Snapdragon X Elite", "chip"), ("", "chip"),
        })
            Check($"{name} is for {socket}", HardwareParts.SocketOf(name, laptop: false) == socket, HardwareParts.SocketOf(name, laptop: false));
        foreach (var (raw, name) in new[]
        {
            ("12th Gen Intel(R) Core(TM) i7-12700", "Intel Core i7-12700"), ("Intel(R) Core(TM) i9-9900K CPU @ 3.60GHz", "Intel Core i9-9900K"), ("Intel(R) Core(TM)2 Quad CPU    Q6600  @ 2.40GHz", "Intel Core 2 Quad Q6600"),
            ("AMD Ryzen 5 2600 Six-Core Processor", "AMD Ryzen 5 2600"), ("AMD Ryzen 7 8700G w/ Radeon 780M Graphics", "AMD Ryzen 7 8700G"), ("AMD Ryzen Threadripper PRO 5975WX 32-Cores", "AMD Ryzen Threadripper PRO 5975WX"),
            ("AMD FX(tm)-8350 Eight-Core Processor", "AMD FX-8350"), ("AMD A10-7850K Radeon R7, 12 Compute Cores 4C+8G", "AMD A10-7850K"), ("AMD Athlon(tm) X4 860K Quad Core Processor", "AMD Athlon X4 860K"), ("AMD Radeon RX 7800 XT", "AMD Radeon RX 7800 XT"),
        })
            Check($"“{raw}” is called {name}", HardwareNames.Clean(raw) == name, HardwareNames.Clean(raw));
        foreach (var (maker, number, brand) in new[] { ("9E02", "", "Corsair"), ("0x04CD000000000000", "", "G.Skill"), ("Unknown", "KF560C36-16", "Kingston"), ("Crucial Technology", "CT16G48C40U5", "Crucial"), ("Samsung", "M471A1K43", "Samsung") })
            Check($"'{maker}' '{number}' is {brand}", HardwareParts.BrandOf(maker, number) == brand, HardwareParts.BrandOf(maker, number));
        Check("what goes into a search has no quotation marks or the like in it", HardwareParts.Safe("Ab\"c' <d>\\ | é ™ 1/2-3 (x)") == "Ab c d 1/2-3 (x)", HardwareParts.Safe("Ab\"c' <d>\\ | é ™ 1/2-3 (x)"));
    }

    private static void ThisPc()
    {
        var parts = HardwareParts.Read(null);
        foreach (var p in parts)
            Console.WriteLine($"  {p.Part}: {p.Name} ({p.Kind}, {p.Family}, {p.Count})");
        Check("the three, then the drives and the motherboard", parts.Select(p => p.Part).SequenceEqual(Enum.GetValues<PicturePart>().Where(p => p <= PicturePart.Cpu || (p == PicturePart.Board ? HardwareNames.Board is not null : p - PicturePart.Drive1 < Drives.All.Count))));
        Check("each drive has a name, and not a long one", Drives.All.All(d => d.Product.Length is > 0 and <= 40), string.Join(" | ", Drives.All.Select(d => d.Product)));
        Check("they're all called something", parts.All(p => p.Name.Length > 0 && p.Key.Length > 0 && p.Family.Length > 0));
        Check("nothing odd in the words", parts.SelectMany(p => p.Words).All(w => w == HardwareParts.Safe(w)));
    }

    // ---- Which model a card is ---------------------------------------------------------------

    private static void Models()
    {
        foreach (var (key, chip, model) in new[]
        {
            ("10DE-A001-B0011043", "GeForce RTX 4070", "ASUS TUF Gaming GeForce RTX 4070 OC"), // the number is another card's as well, with another chip
            ("10DE-A001-B0021462", "GeForce RTX 4070", "MSI GeForce RTX 4070 Gaming X Trio"), ("10DE-A001-B0041462", "GeForce RTX 4070", "MSI GeForce RTX 4070 Gaming X Slim"),
            ("10DE-A003-B0041462", "GeForce RTX 4080", "MSI GeForce RTX 4080 Suprim X"), ("10DE-A001-B00519DA", "GeForce RTX 4070", "Zotac Gaming GeForce RTX 4070 Twin Edge OC"),
            ("1002-A002-B006148C", "Radeon RX 6900 XT", "PowerColor Red Devil Radeon RX 6900 XT Ultimate"), ("1002-A002-B0081DA2", "Radeon RX 6900 XT", "Sapphire Nitro+ Radeon RX 6900 XT"),
            ("1002-A002-B0071DA2", "Radeon RX 6800", ""), // one of two, and it doesn't say which
            ("10DE-A001-B0031458", "GeForce RTX 4070", ""), // no more than what's known already
            ("10DE-A001-B0021043", "GeForce RTX 4070", ""), // that number is MSI's
            ("10DE-A001-FFFF1043", "GeForce RTX 4070", ""), ("10DE-A001-B0021234", "GeForce RTX 4070", ""), ("card", "GeForce RTX 4070", ""),
        })
        {
            string? found = CardLists.Find(key, chip, address => Encoding.UTF8.GetBytes(address == CardLists.OpenRgb ? Server.OpenRgb : Server.PciIds));
            Check($"{key} is {(model.Length > 0 ? model : "not in the lists")}", found == model, found);
        }

        int asked = 0;
        byte[] Not(string address) { asked++; throw new PictureFetch.Failed("no connection"); }
        Check("without the lists, it stays open", CardLists.Find("10DE-A001-B0021462", "GeForce RTX 4070", Not) is null && asked == 2, asked);
        Check("of a maker MiniMon doesn't know, nothing is asked", CardLists.Find("10DE-A001-B0021234", "GeForce RTX 4070", Not) == "" && asked == 2, asked);
        Check("one of them is enough", CardLists.Find("10DE-A001-B0041462", "GeForce RTX 4070", a => a == CardLists.OpenRgb ? Not(a) : Encoding.UTF8.GetBytes(Server.PciIds)) == "MSI GeForce RTX 4070 Gaming X Slim");
        Check("one of them isn't enough to say that it's in neither", CardLists.Find("10DE-A001-FFFF1462", "GeForce RTX 4070", a => a == CardLists.OpenRgb ? Not(a) : Encoding.UTF8.GetBytes(Server.PciIds)) is null);
        foreach (var (what, odd) in new[] { ("nothing", []), ("a web page", "<html>Not here</html>"u8.ToArray()), ("something else", Enumerable.Range(0, 5000).Select(i => (byte)(i * 7)).ToArray()) })
            Check($"{what} instead of a list", CardLists.Find("10DE-A001-B0021462", "GeForce RTX 4070", _ => odd) == "");
    }

    // ---- Free photos: of the part itself, or of what looks most like it ------------------------

    private static void FreePhotos()
    {
        foreach (var (cpu, laptop, nearest) in new[]
        {
            ("12th Gen Intel(R) Core(TM) i7-12700", false, "Intel Core i7-12700K"), ("13th Gen Intel(R) Core(TM) i5-13400F", false, "Intel Core i5-13600K"), ("Intel(R) Core(TM) i7-14700K", false, "Intel Core i9-14900KF"),
            ("Intel(R) Core(TM) Ultra 7 265K", false, "Intel Core i9-14900KF"), ("Intel(R) Core(TM) i5-10400F CPU @ 2.90GHz", false, "Intel Core i5-11400"), ("Intel(R) Core(TM) i9-9900K CPU @ 3.60GHz", false, "Intel Core i7-8700"),
            ("Intel(R) Core(TM) i7-4790K CPU @ 4.00GHz", false, "Intel Core i5-4570"), ("Intel(R) Core(TM) i9-10900X CPU @ 3.70GHz", false, "Intel Core i7-5820K"), ("11th Gen Intel(R) Core(TM) i7-1185G7 @ 3.00GHz", true, "Intel Core i3-8121U"),
            ("AMD Ryzen 7 9800X3D 8-Core Processor", false, "AMD Ryzen 9 9950X"), ("AMD Ryzen 7 8700G w/ Radeon 780M Graphics", false, "AMD Ryzen 9 7900X"), ("AMD Ryzen 5 5600 6-Core Processor", false, "AMD Ryzen 5 5600X"),
            ("AMD Ryzen 7 7840U w/ Radeon 780M Graphics", true, "AMD A10-4600M"), ("AMD Ryzen Threadripper 3970X 32-Core Processor", false, "AMD Ryzen Threadripper 7970X"), ("AMD FX(tm)-8350 Eight-Core Processor", false, "AMD Phenom II X6 1090T"),
        })
        {
            var photos = KnownPhotos.Of(HardwareParts.Of(Pc("", 0, 0, cpu, [], laptop))[2]);
            Check($"{cpu}: the {nearest} looks most like it", photos.Count is > 0 and <= 3 && photos[0].Title == nearest, string.Join(", ", photos.Select(p => p.Title)));
        }
        foreach (string cpu in new[] { "12th Gen Intel(R) Core(TM) i7-12700K", "Intel(R) Core(TM) i7-8700 CPU @ 3.20GHz", "Intel(R) Core(TM) i7-5820K CPU @ 3.30GHz", "AMD Ryzen 7 5800X3D 8-Core Processor", "AMD Ryzen 9 9950X 16-Core Processor" })
        {
            var part = HardwareParts.Of(Pc("", 0, 0, cpu, []))[2];
            Check($"{cpu}: there's one of itself, so no other", KnownPhotos.Of(part) is [var one] && one.Title == part.Name, string.Join(", ", KnownPhotos.Of(part).Select(p => p.Title)));
        }
        foreach (var (brand, number, type, laptop, nearest) in new[]
        {
            ("G.Skill", "F5-6000J3038F16G", "DDR5", false, "Corsair Vengeance RGB DDR5"), ("G.Skill", "F4-3200C16-8GVKB", "DDR4", false, "Corsair Vengeance RGB DDR5"), ("Kingston", "KVR32N22S8/8", "DDR4", false, "Samsung DDR4 module"),
            ("SK hynix", "HMCG78AGBUA084N", "DDR5", false, "Micron DDR5 module"), ("", "", "DDR4", false, "Samsung DDR4 module"), ("Crucial", "CT16G48C40S5", "DDR5", true, "Micron module for laptops"),
        })
        {
            var photos = KnownPhotos.Of(HardwareParts.Of(Pc("", 0, 0, "", [new(brand, number, type, 2, 8192)], laptop))[1]);
            Check($"{brand} {number} {type}: the {nearest} looks most like it", photos[0].Title == nearest, string.Join(", ", photos.Select(p => p.Title)));
        }
        foreach (var part in Drawable)
            Check($"{part.Kind} {part.Family}: there's a photo of its kind", KnownPhotos.Of(part).Count is > 0 and <= 3);

        foreach (var photo in KnownPhotos.Everything)
        {
            Check($"{photo.Title}: it's fetched from its address", PictureSearch.Better(photo.Address) == photo.Address && photo.Address.StartsWith("https://thumb.wikimedia.org/wikipedia/commons/thumb/"), photo.Address);
            Check($"{photo.Title}: where the part is", photo.Area is null || photo.Area is var (left, top, right, bottom) && left >= 0 && top >= 0 && right <= 1000 && bottom <= 1000 && right - left > 300 && bottom - top > 180, photo.Area);
            Check($"{photo.Title}: whose it is", photo.Author.Length > 2 && photo.License is "CC0" or "Free Art License" || photo.License.StartsWith("CC BY"), photo.Credit);
        }
        Check("an address", KnownPhotos.Everything.First(p => p.Title == "AMD Ryzen 5 5600X").Address == "https://thumb.wikimedia.org/wikipedia/commons/thumb/a/a2/AMD_Ryzen_5_5600X.jpg/960px-AMD_Ryzen_5_5600X.jpg");
        Check("one with other characters in it", KnownPhotos.Everything.First(p => p.File.Contains("1090T")).Address.EndsWith("/d/d9/AMD_Phenom_II_X6_1090T_%28HDT90ZFBK6DGR%29_CPU-top_PNr%C2%B00293.jpg/960px-AMD_Phenom_II_X6_1090T_%28HDT90ZFBK6DGR%29_CPU-top_PNr%C2%B00293.jpg"));

        // Every pixel has its own number, so it can be said where each has gone.
        var numbered = new Pixels(40, 20, Enumerable.Range(0, 800).ToArray());
        var turned = new KnownPhoto("", "", "", "", (250, 500, 750, 1000), 1).Within(numbered);
        Check("the part of a photo, turned to the right", turned is { Width: 10, Height: 20 } && turned.Data[0] == 19 * 40 + 10 && turned.Data[9] == 10 * 40 + 10 && turned.Data[^1] == 10 * 40 + 29, $"{turned.Width} x {turned.Height}, {turned.Data[0]}, {turned.Data[9]}, {turned.Data[^1]}");
        Check("all the way round", numbered.Turned(4).Data.SequenceEqual(numbered.Data) && numbered.Turned(1).Turned(3).Data.SequenceEqual(numbered.Data));
    }

    // ---- What the database answers -----------------------------------------------------------

    private static void Answers()
    {
        List<string> Taken(PictureKind kind, string name, string words, params string[] titles)
        {
            var (hits, _) = PictureSearch.Read(Server.Answer(titles.Select(t => (t, new[] { "https://example.com/a.jpg" })), 0, 0), kind, name, words);
            return hits.Select(h => h.Title).ToList();
        }
        void Are(string what, List<string> taken, params string[] wanted) => Check(what, taken.SequenceEqual(wanted), string.Join(" | ", taken));

        const string tuf = "ASUS TUF Gaming NVIDIA GeForce RTX 4090 OG OC 24GB", strix = "ASUS ROG Strix GeForce RTX\u2122 4090 24GB Graphics Card", white = "ASUS ROG Strix GeForce RTX 4090 White";
        Are("cards: the right one first, and only cards", Taken(PictureKind.GraphicsCard, "ASUS TUF Gaming GeForce RTX 4090 OG OC", "ASUS GeForce RTX 4090 graphics card",
            white, "EKWB water block for ASUS RTX 4090", "CyberPower Gaming PC Intel Core i9-13900K GeForce RTX 4090", strix, "MSI GeForce RTX 4090 Suprim", "ASUS GeForce RTX 4080 TUF", tuf, "ASUS TUF RTX 4090 for parts", "ASUS RTX 4090 backplate"), tuf, strix, white);
        Are("cards: a 4070 is no 4070 Ti and no 4070 Super", Taken(PictureKind.GraphicsCard, "MSI GeForce RTX 4070", "MSI GeForce RTX 4070 graphics card",
            "MSI GeForce RTX 4070 Ti Gaming X", "MSI RTX4070SUPER Ventus", "MSI GeForce RTX 4070 Ventus 2X"), "MSI GeForce RTX 4070 Ventus 2X");
        Are("cards: AMD's and Intel's", [.. Taken(PictureKind.GraphicsCard, "Sapphire Radeon RX 7800 XT", "Sapphire Radeon RX 7800 XT", "SAPPHIRE Pulse AMD Radeon RX 7800 XT", "SAPPHIRE Radeon RX 7700 XT"),
            .. Taken(PictureKind.GraphicsCard, "Sparkle Arc B580", "Sparkle Arc B580", "SPARKLE Intel Arc B580 Titan", "SPARKLE Intel Arc A750")], "SAPPHIRE Pulse AMD Radeon RX 7800 XT", "SPARKLE Intel Arc B580 Titan");
        Are("memory: for a desktop, and the same generation", Taken(PictureKind.Memory, "Corsair Vengeance LPX DDR4", "Corsair Vengeance LPX DDR4 desktop memory",
            "Corsair Vengeance LPX DDR5 32GB", "CORSAIR Vengeance SO-DIMM DDR4 16GB", "CORSAIR Vengeance LPX DDR4 16GB (2x8GB)", "Kingston FURY DDR4 16GB"), "CORSAIR Vengeance LPX DDR4 16GB (2x8GB)");
        Are("memory: for a laptop", Taken(PictureKind.Memory, "Crucial CT16G48C40S5", "Crucial DDR5 laptop memory",
            "Crucial 16GB DDR5 Desktop Memory", "Crucial DDR5 16GB UDIMM", "Crucial RAM 16GB DDR5 4800MHz SODIMM", "Crucial 32GB DDR5 Laptop Memory", "HP Laptop 15 with Intel Core i5-1335U, Crucial 16GB DDR5"), "Crucial RAM 16GB DDR5 4800MHz SODIMM", "Crucial 32GB DDR5 Laptop Memory");
        Are("laptops: with every word", Taken(PictureKind.Laptop, "ASUS ROG Zephyrus G14", "ASUS ROG Zephyrus G14 laptop",
            "ASUS ROG Strix G16 Gaming Laptop", "ASUS ROG Zephyrus G14 bundle with mouse and backpack", "ASUS ROG Zephyrus G14 14\" OLED"), "ASUS ROG Zephyrus G14 14\" OLED", "ASUS ROG Zephyrus G14 bundle with mouse and backpack");

        // What's found is the product itself, or only one that fits as well.
        HardwarePart Card(string model) => HardwareParts.Known(new(default, PictureKind.GraphicsCard, "", "", ["its chip"], "3 fans", IsExact: false), model);
        HardwarePart Module(string words) => new(default, PictureKind.Memory, "", "", [words], "DDR4");
        foreach (var (part, isSame, title) in new[]
        {
            (Card("ASUS TUF Gaming GeForce RTX 4090 OG OC"), true, "ASUS - TUF Gaming NVIDIA GeForce RTX 4090 Overclock OG Edition 24GB Graphics Card - Black"), (Card("ASUS TUF Gaming GeForce RTX 4090 OG OC"), true, tuf),
            (Card("ASUS TUF Gaming GeForce RTX 4090 OG OC"), false, "ASUS - TUF Gaming NVIDIA GeForce RTX 4090 Overclock 24GB Graphics Card - Black"), (Card("ASUS TUF Gaming GeForce RTX 4090 OG OC"), false, strix),
            (Card("Gigabyte GeForce RTX 3070 Gaming OC"), true, "GIGABYTE RTX3070 GAMING OC 8G"), (Card("Gigabyte GeForce RTX 3070 Gaming OC"), false, "GIGABYTE GeForce RTX 3070 EAGLE OC 8GB Gaming Graphics Card"),
            (Card("ASUS ROG Strix GeForce RTX 4090 OC"), false, white), (Card("Sapphire Nitro+ Radeon RX 6900 XT"), true, "SAPPHIRE NITRO+ AMD RX 6900XT 16GB"), (Card("Sapphire Nitro+ Radeon RX 6900 XT"), false, "SAPPHIRE Pulse Radeon RX 6900 XT"),
            (Module("Corsair Vengeance RGB Pro SL DDR4 desktop memory"), true, "CRSR VENGEANCE RGB PRO SL 32GB (2x16GB) DDR4-3200"), (Module("Corsair Vengeance RGB Pro SL DDR4 desktop memory"), false, "CORSAIR Vengeance LPX 16GB DDR4"),
            (Module("G.Skill Trident Z RGB DDR4 desktop memory"), true, "GSKILL Trident Z RGB Series 16GB DDR4 3600"),
        })
            Check($"{part.Words[0]}: \"{title}\" is {(isSame ? "that" : "only like it")}", PictureSearch.IsSame(title, part, isFirst: false) == isSame);
        DriveNames();
        DrivesAndBoards();
        Check("a part number is found whole or not at all", PictureSearch.IsSame("Corsair memory", Module("Corsair CMK32GX4M2B3200C16"), isFirst: true) && !PictureSearch.IsSame("Corsair memory", Module("Corsair CMK32GX4M2B3200C16"), isFirst: false));

        var read = PictureSearch.Read(Server.Answer([(tuf, ["http://c1.neweggimages.com/1.jpg", "https://i5.walmartimages.com/2.jpg?odnHeight=180", "ftp://a.com/3.jpg", "https://a.com/4.jpg"])], 5, 12), PictureKind.GraphicsCard, "ASUS RTX 4090", "ASUS RTX 4090");
        Check("the next page", read.Next == 5, read.Next);
        Check("its pictures by https, the best shops' first and in full size", read.Hits.Single().Pictures.SequenceEqual(["https://c1.neweggimages.com/1.jpg", "https://i5.walmartimages.com/2.jpg", "https://a.com/4.jpg"]), string.Join(" ", read.Hits[0].Pictures));
        Check("the last page", PictureSearch.Read(Server.Answer([], 12, 12), PictureKind.GraphicsCard, "a", "a").Next == 0);
        foreach (string odd in new[] { "{}", """{"items": 5}""", """{"items": [5, "a", {"title": 7, "images": {}}]}""" })
        {
            bool same = false;
            try { same = PictureSearch.Read(Encoding.UTF8.GetBytes(odd), PictureKind.Memory, "a", "a").Hits.Count == 0; }
            catch (Exception e) when (e is JsonException or InvalidOperationException) { same = true; } // the search says that it made no sense
            Check($"an odd answer: {odd}", same);
        }
    }

    private static HardwarePart DrivePart(string product, bool spins = false, int bus = Drives.Nvme, long gigabytes = 1000) =>
        HardwareParts.Of(new RawHardware("", 0, 0, 0, false, "", [], false) { Drives = [new Drive(0, "", product, bus, spins, gigabytes * 1_000_000_000, "C")] })[3];

    private static HardwarePart BoardPart(string maker, string product) =>
        HardwareParts.Of(new RawHardware("", 0, 0, 0, false, "", [], false) { MainBoard = HardwareNames.BoardOf(maker, product) })[3];

    /// <summary>What drives and motherboards call themselves, and what MiniMon makes of it. The sizes are what's printed on them, in GB.</summary>
    private static void DriveNames()
    {
        foreach (var (product, how, gigabytes, name, brief, family, words) in new[]
        {
            ("WD_BLACK SN750 SE 1TB", 'n', 1000, "WD_BLACK SN750 SE 1TB", "SN750 SE 1TB", DriveModels.Stick, "SN750 SE SSD"),
            ("KINGSTON SKC3000D2048G", 'n', 2048, "Kingston KC3000 2TB", "KC3000 2TB", DriveModels.Stick, "Kingston KC3000 SSD"),
            ("Samsung SSD 990 PRO with Heatsink 2TB", 'n', 2000, "Samsung 990 PRO 2TB", "990 PRO 2TB", DriveModels.Stick, "Samsung 990 PRO SSD"),
            ("Samsung SSD 970 EVO Plus 500GB", 'n', 500, "Samsung 970 EVO Plus 500GB", "970 EVO Plus 500GB", DriveModels.Stick, "Samsung 970 EVO Plus SSD"),
            ("SAMSUNG MZVL21T0HCLR-00BL7", 'n', 1024, "Samsung PM9A1 1TB", "PM9A1 1TB", DriveModels.Stick, "Samsung PM9A1 SSD"),
            ("SAMSUNG MZVL4512HBLU-00BTW", 'n', 512, "Samsung MZVL4512HBLU 512GB", "MZVL4512HBLU 512GB", DriveModels.Stick, "Samsung MZVL4512HBLU"),
            ("Samsung SSD 850 EVO M.2 500GB", 's', 500, "Samsung 850 EVO 500GB", "850 EVO 500GB", DriveModels.Stick, "Samsung 850 EVO SSD"),
            ("SAMSUNG SSD 830 Series", 's', 256, "Samsung 830 256GB", "830 256GB", DriveModels.Box, "Samsung 830 SSD"),
            ("SAMSUNG HD103SJ", 'h', 1000, "Samsung Spinpoint 1TB", "Spinpoint 1TB", DriveModels.HardDisk, "Samsung HD103SJ"),
            ("WDS100T1X0E-00AFY0", 'n', 1000, "WD_BLACK SN850 1TB", "SN850 1TB", DriveModels.Stick, "SN850 SSD"),
            ("WD_BLACK SN850X 2000GB", 'n', 2000, "WD_BLACK SN850X 2TB", "SN850X 2TB", DriveModels.Stick, "SN850X SSD"),
            ("WD Red SN700 1000GB", 'n', 1000, "WD Red SN700 1TB", "SN700 1TB", DriveModels.Stick, "SN700 SSD"),
            ("WDC  WDS240G2G0A-00JH30", 's', 240, "WD Green 240GB", "WD Green 240GB", DriveModels.Box, "WDS240G2G0A SSD"),
            ("WDC PC SN530 SDBPNPZ-512G-1002", 'n', 512, "WD SN530 512GB", "SN530 512GB", DriveModels.Stick, "SN530 SSD"),
            ("WDC WD10EZEX-08WN4A0", 'h', 1000, "WD Blue 1TB", "WD Blue 1TB", DriveModels.HardDisk, "WD10EZEX hard drive"),
            ("WDC WD10SPZX-21Z10T0", 'h', 1000, "WD Blue 1TB", "WD Blue 1TB", DriveModels.SmallDisk, "WD10SPZX hard drive"),
            ("WDC WD20EZRX-00D8PB0", 'h', 2000, "WD Green 2TB", "WD Green 2TB", DriveModels.HardDisk, "WD20EZRX hard drive"),
            ("KINGSTON SNV2S1000G", 'n', 1000, "Kingston NV2 1TB", "NV2 1TB", DriveModels.Stick, "Kingston NV2 SSD"),
            ("KINGSTON SFYRD2000G", 'n', 2000, "Kingston FURY Renegade 2TB", "FURY Renegade 2TB", DriveModels.Stick, "Kingston FURY Renegade SSD"),
            ("KINGSTON SA400S37240G", 's', 240, "Kingston A400 240GB", "A400 240GB", DriveModels.Box, "Kingston A400 SSD"),
            ("KINGSTON SV300S37A120G", 's', 120, "Kingston SSDNow V300 120GB", "SSDNow V300 120GB", DriveModels.Box, "Kingston SSDNow V300"),
            ("CT1000P3PSSD8", 'n', 1000, "Crucial P3 Plus 1TB", "P3 Plus 1TB", DriveModels.Stick, "Crucial P3 Plus SSD"),
            ("CT500P2SSD8", 'n', 500, "Crucial P2 500GB", "P2 500GB", DriveModels.Stick, "Crucial P2 SSD"),
            ("CT1000MX500SSD1", 's', 1000, "Crucial MX500 1TB", "MX500 1TB", DriveModels.Box, "Crucial MX500 SSD"),
            ("CT500MX500SSD4", 's', 500, "Crucial MX500 500GB", "MX500 500GB", DriveModels.Stick, "Crucial MX500 SSD"),
            ("Crucial_CT525MX300SSD1", 's', 525, "Crucial MX300 525GB", "MX300 525GB", DriveModels.Box, "Crucial MX300 SSD"),
            ("ST2000DM008-2FR102", 'h', 2000, "Seagate BarraCuda 2TB", "BarraCuda 2TB", DriveModels.HardDisk, "Seagate ST2000DM008"),
            ("ST1000LM035-1RK172", 'h', 1000, "Seagate BarraCuda 1TB", "BarraCuda 1TB", DriveModels.SmallDisk, "Seagate ST1000LM035"),
            ("ST8000VN004-2M2101", 'h', 8000, "Seagate IronWolf 8TB", "IronWolf 8TB", DriveModels.HardDisk, "Seagate ST8000VN004"),
            ("ST31000524AS", 'h', 1000, "Seagate Barracuda 1TB", "Barracuda 1TB", DriveModels.HardDisk, "Seagate ST31000524AS"),
            ("Seagate FireCuda 520 SSD ZP1000GM30002", 'n', 1000, "Seagate FireCuda 520 1TB", "FireCuda 520 1TB", DriveModels.Stick, "Seagate FireCuda 520 SSD"),
            ("ZP1000GM30013", 'n', 1000, "Seagate ZP1000GM30013 1TB", "ZP1000GM30013 1TB", DriveModels.Stick, "Seagate ZP1000GM30013"),
            ("TOSHIBA HDWD110", 'h', 1000, "Toshiba P300 1TB", "P300 1TB", DriveModels.HardDisk, "Toshiba HDWD110"),
            ("TOSHIBA MQ04ABF100", 'h', 1000, "Toshiba MQ04ABF100 1TB", "MQ04ABF100 1TB", DriveModels.SmallDisk, "Toshiba MQ04ABF100"),
            ("KXG60ZNV512G KIOXIA", 'n', 512, "KIOXIA KXG60ZNV512G 512GB", "KXG60ZNV512G 512GB", DriveModels.Stick, "KIOXIA KXG60ZNV512G"),
            ("KIOXIA-EXCERIA PLUS G3 SSD", 'n', 1000, "KIOXIA EXCERIA PLUS G3 1TB", "EXCERIA PLUS G3 1TB", DriveModels.Stick, "KIOXIA EXCERIA PLUS G3 SSD"),
            ("Hitachi HDS721010CLA332", 'h', 1000, "Hitachi Deskstar 1TB", "Deskstar 1TB", DriveModels.HardDisk, "Hitachi HDS721010CLA332"),
            ("INTEL SSDPEKNW010T8", 'n', 1024, "Intel 660p 1TB", "660p 1TB", DriveModels.Stick, "Intel 660p SSD"),
            ("SHPP41-2000GM", 'n', 2000, "SK hynix Platinum P41 2TB", "Platinum P41 2TB", DriveModels.Stick, "SK hynix Platinum P41 SSD"),
            ("PC711 NVMe SK hynix 512GB", 'n', 512, "SK hynix PC711 512GB", "PC711 512GB", DriveModels.Stick, "SK hynix PC711 SSD"),
            ("Micron_2300_NVMe_512GB", 'n', 512, "Micron 2300 512GB", "2300 512GB", DriveModels.Stick, "Micron 2300 SSD"),
            ("ADATA SX8200PNP", 'n', 1024, "ADATA XPG SX8200 Pro 1TB", "XPG SX8200 Pro 1TB", DriveModels.Stick, "ADATA XPG SX8200 Pro SSD"),
            ("XPG GAMMIX S70 BLADE", 'n', 1024, "ADATA XPG GAMMIX S70 BLADE 1TB", "XPG GAMMIX S70 BLADE 1TB", DriveModels.Stick, "ADATA XPG GAMMIX S70 BLADE SSD"),
            ("TEAM TM8FP6001T", 'n', 1000, "TEAMGROUP MP33 1TB", "MP33 1TB", DriveModels.Stick, "TEAMGROUP MP33 SSD"),
            ("Sabrent SB-RKT4P-1TB", 'n', 1000, "Sabrent Rocket 4 Plus 1TB", "Rocket 4 Plus 1TB", DriveModels.Stick, "Sabrent Rocket 4 Plus SSD"),
            ("Sabrent", 'n', 1000, "Sabrent SSD 1TB", "Sabrent SSD 1TB", DriveModels.Stick, "Sabrent M.2 NVMe SSD"),
            ("Lexar 512GB SSD", 'n', 512, "Lexar SSD 512GB", "Lexar SSD 512GB", DriveModels.Stick, "Lexar M.2 NVMe SSD"),
            ("SanDisk SDSSDA240G", 's', 240, "SanDisk SSD PLUS 240GB", "SSD PLUS 240GB", DriveModels.Box, "SanDisk SSD PLUS"),
            ("SPCC Solid State Disk", 's', 256, "Silicon Power SSD 256GB", "Silicon Power SSD 256GB", DriveModels.Box, "Silicon Power 2.5 inch SATA SSD"),
            ("Viper VP4300", 'n', 1000, "Patriot Viper VP4300 1TB", "Viper VP4300 1TB", DriveModels.Stick, "Patriot Viper VP4300 SSD"),
            ("Fanxiang S500Pro 1TB", 'n', 1000, "Fanxiang S500Pro 1TB", "S500Pro 1TB", DriveModels.Stick, "Fanxiang S500Pro SSD"),
            ("Predator SSD GM7000 2TB", 'n', 2000, "Acer Predator GM7000 2TB", "Predator GM7000 2TB", DriveModels.Stick, "Acer Predator GM7000 SSD"),
            ("SSD 128GB", 's', 128, "SSD 128GB", "SSD 128GB", DriveModels.Box, ""),
            ("NVMe SSD 512GB", 'n', 512, "SSD 512GB", "SSD 512GB", DriveModels.Stick, ""),
            ("NVMe CT1000P1SSD8", 'n', 1000, "Crucial P1 1TB", "P1 1TB", DriveModels.Stick, "Crucial P1 SSD"),
        })
        {
            var drive = new Drive(0, "", product, how == 'n' ? Drives.Nvme : Drives.Sata, how == 'h', gigabytes * 1_000_000_000L, "C");
            var model = DriveModels.Of(drive);
            Check($"“{product}” is a {name}", (model.Full, model.Short, model.Family) == (name, brief, family), (model.Full, model.Short, model.Family));
            var part = DrivePart(product, how == 'h', how == 'n' ? Drives.Nvme : Drives.Sata, gigabytes);
            Check($"{name}: what's searched for first", part.Words.FirstOrDefault("") == words && part.Words.Count() <= 3 && part.Words.All(w => w == HardwareParts.Safe(w)), string.Join(" | ", part.Words));
            Check($"{name}: its picture doesn't depend on its size", !part.Key.EndsWith(model.Size) || part.Model.EndsWith(model.Size), part.Key);
        }
        foreach (var (maker, product, name, family) in new[]
        {
            ("Micro-Star International Co., Ltd.", "MAG B660 TOMAHAWK WIFI DDR4 (MS-7D41)", "MSI MAG B660 TOMAHAWK WIFI DDR4", HardwareParts.Atx), ("ASUSTeK COMPUTER INC.", "PRIME Z690M-PLUS D4", "ASUS PRIME Z690M-PLUS D4", HardwareParts.MicroAtx),
            ("ASUSTeK COMPUTER INC.", "ROG STRIX B650E-I GAMING WIFI", "ASUS ROG STRIX B650E-I GAMING WIFI", HardwareParts.MiniItx), ("ASUSTeK COMPUTER INC.", "P8Z77-V LX", "ASUS P8Z77-V LX", HardwareParts.Atx),
            ("ASUSTeK COMPUTER INC.", "M5A78L-M/USB3", "ASUS M5A78L-M/USB3", HardwareParts.MicroAtx), ("Gigabyte Technology Co., Ltd.", "B550M DS3H", "Gigabyte B550M DS3H", HardwareParts.MicroAtx), ("Gigabyte Technology Co., Ltd.", "B550I AORUS PRO AX", "Gigabyte B550I AORUS PRO AX", HardwareParts.MiniItx),
            ("ASRock", "X670E Taichi", "ASRock X670E Taichi", HardwareParts.Atx), ("ASRock", "B450M Pro4", "ASRock B450M Pro4", HardwareParts.MicroAtx), ("NZXT", "N7 B550", "NZXT N7 B550", HardwareParts.Atx), ("INTEL", "X99", "Intel X99", HardwareParts.Atx),
            // those in finished PCs only have a number, or nothing
            ("Dell Inc.", "0K240Y", "", ""), ("HP", "8767", "", ""), ("LENOVO", "3717", "", ""), ("Acer", "Predator PO3-620", "", ""), ("Intel Corporation", "NUC11PABi5", "", ""), ("To Be Filled By O.E.M.", "To Be Filled By O.E.M.", "", ""), ("", "", "", ""),
        })
        {
            var (board, part) = (HardwareNames.BoardOf(maker, product), BoardPart(maker, product));
            Check($"“{product}” is {(name == "" ? "no motherboard anybody could look up" : $"a {name}")}", board == name && part.Name == (name == "" ? "Motherboard" : name) && (name == "" ? !part.Words.Any() : part.Family == family), (board, part));
        }

        // Which drives are shown, and in which order: the one with Windows, then the fast ones, the others and hard disks; no sticks, and nothing that's no real drive.
        Drive Of(int number, string product, int bus, string letters, long gigabytes = 1000, bool spins = false) => new(number, "", product, bus, spins, gigabytes * 1_000_000_000, letters);
        var all = new[] { Of(0, "ST4000DM004-2CV104", Drives.Sata, "E", 4000, true), Of(1, "SanDisk Ultra", 7 /* USB */, "F"), Of(2, "CT1000MX500SSD1", Drives.Sata, "C"), Of(3, "Samsung SSD 990 PRO 2TB", Drives.Nvme, "D", 2000), Of(4, "Msft Virtual Disk", 15, "G"),
            Of(5, "VMware Virtual NVMe Disk", Drives.Nvme, "H"), Of(6, "KINGSTON SKC3000D2048G", Drives.Nvme, "", 2048), Of(7, "WDC WD10EZEX-08WN4A0", Drives.Sata, "I", 1000, true), Of(8, "Card reader", Drives.Sata, "", 0) };
        Check("the drives that are shown", Drives.Choose(all, "C").Select(d => d.Number).SequenceEqual([2, 6, 3, 0]), string.Join(", ", Drives.Choose(all, "C").Select(d => d.Number)));
        Check("none at all", Drives.Choose([], "C").Count == 0);
        Drives.Instead = [Of(0, "a", Drives.Nvme, "C"), Of(1, "b", Drives.Nvme, "DE"), Of(2, "ST4000DM004-2CV104", Drives.Sata, "", 4000, true), Of(3, "ST4000DM004-2CV104", Drives.Sata, "", 4000, true)];
        Check("what they're called by what's on them", Enumerable.Range(0, 4).Select(Drives.TitleOf).SequenceEqual(["SSD C:", "SSD D: E:", "HDD 1", "HDD 2"]), string.Join(", ", Enumerable.Range(0, 4).Select(Drives.TitleOf)));
        Drives.Instead = null;

        // Two that are the same have one picture between them.
        var twins = HardwareParts.Of(new RawHardware("", 0, 0, 0, false, "", [], false) { Drives = [Of(0, "Samsung SSD 990 PRO 2TB", Drives.Nvme, "C", 2000), Of(1, "Samsung SSD 990 PRO 4TB", Drives.Nvme, "D", 4000)] });
        Check("the same model in two sizes is searched for once", twins.Count == 5 && twins[3].Key == twins[4].Key && twins[3].Name != twins[4].Name, string.Join(" | ", twins.Select(t => t.Key)));
    }

    private static void DrivesAndBoards()
    {
        // The titles are as shops write them. With each part's first words, unless others are said; what's taken, best first, and which of them is the product itself (*).
        void Are(HardwarePart part, int words, string[] titles, params string[] wanted)
        {
            var (hits, _) = PictureSearch.Read(Server.Answer(titles.Select(t => (t, new[] { "https://example.com/a.jpg" })), 0, 0), part.Kind, part.Name, part.Words[words], part.Family);
            var taken = hits.Select(h => (PictureSearch.IsSame(h.Title, part, isFirst: words == 0) ? "*" : "") + h.Title).ToList();
            Check($"{part.Words[words]}: {wanted.Length} of {titles.Length}", taken.SequenceEqual(wanted), string.Join(" | ", taken));
        }
        var wd = DrivePart("WD_BLACK SN750 SE 1TB");
        Are(wd, 0, ["WD_BLACK SN750 NVMe M.2 2280 1TB PCI-Express 3.0 x4 Internal Solid State Drive (SSD)", "HP Pavilion Gaming Desktop Intel Core i5-12400F 16GB RAM 1TB SN750 SE SSD Windows 11", "Western Digital 500GB WD_BLACK SN750 SE NVMe Internal Gaming SSD Solid State Drive - Gen4 PCIe, M.2 2280",
            "WD - BLACK SN750 SE 1TB Internal SSD PCIe Gen 4 x4 NVMe - Black", "M.2 NVMe SSD Enclosure for SN750 SE", "SSD Heatsink for WD SN750 SE M.2 2280", "Samsung 980 PRO SSD, like SN750 SE", "WD_BLACK SN750 SE 1TB with Heatsink, M.2 NVMe SSD"],
            "*WD - BLACK SN750 SE 1TB Internal SSD PCIe Gen 4 x4 NVMe - Black", "*Western Digital 500GB WD_BLACK SN750 SE NVMe Internal Gaming SSD Solid State Drive - Gen4 PCIe, M.2 2280", "WD_BLACK SN750 NVMe M.2 2280 1TB PCI-Express 3.0 x4 Internal Solid State Drive (SSD)", "WD_BLACK SN750 SE 1TB with Heatsink, M.2 NVMe SSD");
        Are(wd, 1, ["WD Blue SN570 1TB M.2 NVMe SSD", "WD Blue 1TB 2.5\" SATA SSD (not M.2)", "WD My Passport 1TB portable M.2 SSD", "Kingston NV2 1TB M.2 SSD"], "WD Blue SN570 1TB M.2 NVMe SSD");
        Are(DrivePart("KINGSTON SKC3000D2048G", gigabytes: 2048), 0, ["Kingston KC3000 PCIe 4.0 NVMe M.2 SSD 512GB", "Kingston KC3000 2048GB M.2 2280 NVMe Internal SSD SKC3000D/2048G", "Kingston 2TB FURY Renegade M.2 SSD"],
            "*Kingston KC3000 2048GB M.2 2280 NVMe Internal SSD SKC3000D/2048G", "*Kingston KC3000 PCIe 4.0 NVMe M.2 SSD 512GB");
        Are(DrivePart("Samsung SSD 980 1TB"), 0, ["Samsung 980 PRO 1TB PCIe 4.0 NVMe SSD", "SAMSUNG 980 SSD 1TB PCIe 3.0x4, NVMe M.2 2280"], "*SAMSUNG 980 SSD 1TB PCIe 3.0x4, NVMe M.2 2280", "Samsung 980 PRO 1TB PCIe 4.0 NVMe SSD");
        Are(DrivePart("Samsung SSD 970 EVO Plus 500GB", gigabytes: 500), 0, ["Samsung 970 EVO 500GB - NVMe PCIe M.2 2280 SSD", "Samsung 970 EVO Plus 500 GB M.2 NVMe SSD"], "*Samsung 970 EVO Plus 500 GB M.2 NVMe SSD", "Samsung 970 EVO 500GB - NVMe PCIe M.2 2280 SSD");
        Are(DrivePart("CT1000MX500SSD1", bus: Drives.Sata), 0, ["Crucial MX500 1TB M.2 Type 2280 SATA III SSD", "Crucial MX500 1TB 3D NAND SATA 2.5-inch 7mm (with 9.5mm adapter) Internal SSD", "Micron Crucial MX500 250GB 2.5\" Internal Solid State Drive"],
            "*Crucial MX500 1TB 3D NAND SATA 2.5-inch 7mm (with 9.5mm adapter) Internal SSD", "*Micron Crucial MX500 250GB 2.5\" Internal Solid State Drive");
        Are(DrivePart("WDC WD10EZEX-08WN4A0", true, Drives.Sata), 0, ["WD Blue 1TB Desktop Hard Disk Drive - 7200 RPM SATA 6Gb/s 64MB Cache 3.5 Inch - WD10EZEX", "WD Elements 1TB External USB Hard Drive WD10EZEX inside", "Dell OptiPlex, 8GB RAM, 1TB hard drive WD10EZEX"],
            "*WD Blue 1TB Desktop Hard Disk Drive - 7200 RPM SATA 6Gb/s 64MB Cache 3.5 Inch - WD10EZEX");
        Are(DrivePart("ST1000LM035-1RK172", true, Drives.Sata), 1, ["Seagate BarraCuda 2TB 3.5-Inch Internal Hard Drive", "Seagate BarraCuda 1TB Internal Hard Drive 2.5 Inch Mobile", "Seagate BarraCuda 120 SSD 1TB hard drive"], "Seagate BarraCuda 1TB Internal Hard Drive 2.5 Inch Mobile");

        var board = BoardPart("Micro-Star International Co., Ltd.", "MAG B660 TOMAHAWK WIFI DDR4 (MS-7D41)");
        Are(board, 0, ["MSI MAG B660 TOMAHAWK WIFI DDR5 Motherboard", "Intel Core i7-12700K + MSI MAG B660 Tomahawk WiFi DDR4 motherboard", "MSI MAG B660 Tomahawk WiFi DDR4 Motherboard combo with CPU", "MSI PRO B660-A DDR4 Motherboard ATX LGA 1700",
            "MSI MAG B660 TOMAHAWK WIFI DDR4 Gaming Motherboard (ATX, 12th Gen Intel Core, LGA 1700 Socket, DDR4, PCIe 4, M.2, Wi-Fi 6)"],
            "*MSI MAG B660 TOMAHAWK WIFI DDR4 Gaming Motherboard (ATX, 12th Gen Intel Core, LGA 1700 Socket, DDR4, PCIe 4, M.2, Wi-Fi 6)", "MSI PRO B660-A DDR4 Motherboard ATX LGA 1700");
        Are(board, 1, ["MSI MAG B660M MORTAR WIFI DDR4 Micro-ATX Motherboard", "ASUS TUF GAMING B660-PLUS WIFI D4 motherboard", "MSI PRO B660-A DDR4 Motherboard ATX LGA 1700", "MSI MAG B650 TOMAHAWK WIFI Motherboard"],
            "MSI PRO B660-A DDR4 Motherboard ATX LGA 1700", "MSI MAG B660M MORTAR WIFI DDR4 Micro-ATX Motherboard");
        Are(BoardPart("ASUSTeK COMPUTER INC.", "ROG STRIX B550-F GAMING (WI-FI)"), 0, ["ASUS ROG Strix B550-F Gaming WiFi II AMD AM4 ATX Motherboard", "ASUS ROG Strix B550-F Gaming (WiFi 6) AMD AM4 Zen 3 Ryzen 5000 ATX Gaming Motherboard"],
            "*ASUS ROG Strix B550-F Gaming (WiFi 6) AMD AM4 Zen 3 Ryzen 5000 ATX Gaming Motherboard", "ASUS ROG Strix B550-F Gaming WiFi II AMD AM4 ATX Motherboard");

        // Their shapes: a stick is long, and laid down if it stands; a board alone is better than one beside its box.
        Check("a stick's shape", PictureSearch.Shape(PictureKind.Drive, 1000, 279, DriveModels.Stick) == 3 && PictureSearch.Shape(PictureKind.Drive, 500, 500, DriveModels.Stick) == 0);
        Check("a flat drive's", PictureSearch.Shape(PictureKind.Drive, 700, 1000, DriveModels.Box) == 3 && PictureSearch.Shape(PictureKind.Drive, 1000, 690, DriveModels.HardDisk) == 3 && PictureSearch.Shape(PictureKind.Drive, 1000, 279, DriveModels.Box) == 0);
        Check("a board's", PictureSearch.Shape(PictureKind.Motherboard, 814, 1000, HardwareParts.Atx) == 3 && PictureSearch.Shape(PictureKind.Motherboard, 1000, 675, HardwareParts.Atx) == 0);
        const int black = unchecked((int)0xFF202020), gold = unchecked((int)0xFFD2A84C);
        foreach (bool above in new[] { false, true })
        {
            var stick = new Pixels(20, 80, Enumerable.Range(0, 1600).Select(i => above ? i < 60 ? gold : black : i >= 1540 ? gold : black).ToArray());
            var lying = PictureFinder.Lying(stick);
            Check($"a stick with its contacts {(above ? "above" : "below")} is laid with them on the right", lying is { Width: 80, Height: 20 } && lying.Data[79] == gold && lying.Data[0] == black, $"{lying.Width} x {lying.Height}");
        }
        var flat = new Pixels(80, 20, new int[1600]);
        Check("one that lies stays as it is", ReferenceEquals(PictureFinder.Lying(flat), flat));
    }

    private static void Addresses()
    {
        foreach (string no in new[] { "http://localhost/a.jpg", "https://127.0.0.1/a.jpg", "https://[::1]/a.jpg", "https://router/a.jpg", "file:///c:/a.jpg", "https://a.com:8443/a.jpg", "https://me:secret@a.com/a.jpg", "a.jpg", "" })
            Check($"it isn't fetched from {no}", PictureSearch.Better(no) is null, PictureSearch.Better(no));
        foreach (var (address, isPublic) in new[]
        {
            ("8.8.8.8", true), ("172.15.0.1", true), ("2606:4700::1111", true), ("127.0.0.1", false), ("10.1.2.3", false), ("172.16.0.1", false), ("192.168.1.1", false), ("169.254.169.254", false), ("100.64.0.1", false),
            ("0.0.0.0", false), ("224.0.0.1", false), ("::1", false), ("::", false), ("fe80::1", false), ("fd00::1", false), ("::ffff:192.168.1.1", false),
        })
            Check($"{address} is {(isPublic ? "on the internet" : "at home")}", PictureFetch.IsPublic(System.Net.IPAddress.Parse(address)) == isPublic);
    }

    // ---- Colors ------------------------------------------------------------------------------

    private static void Colors()
    {
        var palette = Palette.Dark;
        Color At(int value) => Tint.ColorOf(value, 50, 80, palette);
        Check("cool, medium and hot have the automatic colors", At(20).ToArgb() == palette.Cool.ToArgb() && At(50).ToArgb() == palette.Warm.ToArgb() && At(80).ToArgb() == palette.Hot.ToArgb() && At(110).ToArgb() == palette.Hot.ToArgb());
        for (int value = 0; value < 110; value++)
        {
            var (a, b) = (At(value), At(value + 1));
            Check($"from {value} to {value + 1} the color changes little by little", Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 60, $"{a} to {b}");
        }
        _ = Tint.ColorOf(50, 80, 80, palette);
        _ = Tint.ColorOf(50, 50, 50, palette); // no medium at all

        var card = Drawings.Draw(new HardwarePart(PicturePart.Gpu, PictureKind.GraphicsCard, "", "", [], "2 fans"));
        var tones = Tint.Tones.Of(card);
        var red = Tint.Of(card, tones, Color.Red, 1, 0.5);
        Check("the shape stays", red.Width == card.Width && red.Data.Zip(card.Data).All(p => p.First >>> 24 == p.Second >>> 24));
        double Redness(int from, int to) => Enumerable.Range(from * red.Width, (to - from) * red.Width).Select(i => red.Data[i]).Where(v => v >>> 24 > 200).Average(v => (v >> 16 & 255) - (v >> 8 & 255));
        double above = Redness(0, red.Height / 2 - 2), below = Redness(red.Height / 2 + 2, red.Height);
        Check("it's red up to the load and gray above", below > 80 && above < below / 2, $"{above:0} above, {below:0} below");
        Check("in its own colors, and all of it, it's as it was", Tint.Of(card, tones, null, 0.7).Data.Zip(card.Data).All(p => p.First == p.Second || p.Second >>> 24 == 0));
        using (var bitmap = new Bitmap(card.Width, card.Height, PixelFormat.Format32bppArgb))
            foreach (var (color, share, level) in new (Color?, double, double)[] { (Color.Red, 1, 0.5), (Color.Lime, 0.7, 0.123), (Color.Orange, 0.7, 1), (null, 0.7, 0.6), (Color.Blue, 0.2, 0), (null, 0.7, 1) })
            {
                Tint.Into(bitmap, card, tones, color, share, level); // over the one before
                Check($"{color}, {share}, {level}: it's the same straight into a picture", Pixels.From(bitmap).Data.SequenceEqual(Tint.Of(card, tones, color, share, level).Data));
            }
        Check("an empty picture has no color either", Tint.Of(new Pixels(2, 2, new int[4]), Tint.Tones.Of(new Pixels(2, 2, new int[4])), Color.Red, 1, 0.3).Data.All(v => v == 0));
    }

    private static readonly HardwarePart[] Drawable =
    [
        .. new[] { "1 fan", "2 fans", "3 fans" }.Select(f => new HardwarePart(PicturePart.Gpu, PictureKind.GraphicsCard, "", "Card", [], f)), new(PicturePart.Gpu, PictureKind.Laptop, "", "Laptop", [], "laptop"),
        .. from type in new[] { "DDR4", "DDR5" } from count in new[] { 1, 2, 4, 8 } select new HardwarePart(PicturePart.Ram, PictureKind.Memory, "", "Memory", [], type, count),
        .. new[] { "LGA1700", "LGA1200", "LGA1151", "LGA1155", "LGA2011", "LGA1851", "AM3", "AM4", "AM5", "Threadripper", "chip" }.Select(f => new HardwarePart(PicturePart.Cpu, PictureKind.Processor, "", "Intel Core i7-12700", [], f)),
        .. new[] { 1, 2 }.Select(count => new HardwarePart(PicturePart.Ram, PictureKind.Memory, "", "Memory", [], HardwarePart.Short, count)),
    ];

    private static void DrawAll()
    {
        foreach (var part in Drawable)
        {
            var (drawn, size) = (Drawings.Draw(part), Drawings.SizeOf(part));
            int solid = drawn.Data.Count(v => v >>> 24 > 200);
            Check($"{part.Kind} {part.Family} {part.Count}: as large as it says", drawn.Width == size.Width && drawn.Height == size.Height, $"{drawn.Width} x {drawn.Height}, not {size}");
            Check($"{part.Kind} {part.Family} {part.Count}: there's something, and the background isn't", solid > drawn.Data.Length * 0.3 && drawn.Data[0] >>> 24 < 30, $"{solid * 100 / drawn.Data.Length}% solid");
        }
        Check("each has a name of its own", Drawable.Select(Drawings.IdOf).Distinct().Count() == Drawable.Length);
    }

    // ---- Cutting out -------------------------------------------------------------------------

    private enum On { White, Gray, Shadow, Black, Nothing, Room }

    private static readonly HardwarePart Card = Drawable[2];

    /// <summary>A drawing as a shop would show it.</summary>
    private static Bitmap Photo(HardwarePart part, On on, int width = 640)
    {
        var drawn = Drawings.Draw(part);
        double zoom = Math.Min(width * 0.84 / drawn.Width, width * 0.62 / drawn.Height);
        var thing = drawn.Sized((int)(drawn.Width * zoom), (int)(drawn.Height * zoom));
        var photo = new Bitmap(width, width * 3 / 4, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(photo);
        var all = new Rectangle(Point.Empty, photo.Size);
        g.Clear(on switch { On.White or On.Shadow => Color.White, On.Black => Color.Black, _ => Color.Transparent });
        if (on == On.Gray)
            using (var gray = new LinearGradientBrush(all, Color.FromArgb(236, 236, 238), Color.FromArgb(206, 207, 210), 90f))
                g.FillRectangle(gray, all);
        var chance = new Random(5);
        if (on == On.Room)
            for (int i = 0; i < 900; i++)
                using (var some = new SolidBrush(Color.FromArgb(chance.Next(256), chance.Next(256), chance.Next(256))))
                    g.FillEllipse(some, chance.Next(-40, all.Width), chance.Next(-40, all.Height), chance.Next(20, 110), chance.Next(20, 110));
        var at = new Point((all.Width - thing.Width) / 2, (all.Height - thing.Height) / 2);
        if (on == On.Shadow)
        {
            using var under = new GraphicsPath();
            under.AddEllipse(at.X + thing.Width / 20, at.Y + thing.Height - 12, thing.Width * 9 / 10, 34);
            using var soft = new PathGradientBrush(under) { CenterColor = Color.FromArgb(120, 0, 0, 0), SurroundColors = [Color.Transparent] };
            soft.SetSigmaBellShape(1); // real ones fade out softly
            g.FillPath(soft, under);
        }
        using var picture = thing.ToBitmap();
        g.DrawImageUnscaled(picture, at);
        return photo;
    }

    internal static byte[] File(Bitmap photo, bool png = false)
    {
        using var to = new MemoryStream();
        if (png)
        {
            photo.Save(to, ImageFormat.Png);
            return to.ToArray();
        }
        using var how = new EncoderParameters(1) { Param = [new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L)] };
        photo.Save(to, ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg"), how);
        return to.ToArray();
    }

    internal static byte[] Shop(string what) => what switch
    {
        "room" => File(Photo(Card, On.Room)),
        "other" => File(Photo(Drawable[1], On.White)),
        "dual" => File(Photo(Drawable[0], On.White)),
        "small" => File(Photo(Card, On.White, 420)),
        "memory" => File(Photo(Drawable[5], On.White)),
        "clear" => File(Photo(Card, On.Nothing), png: true),
        _ => File(Photo(Card, On.White)),
    };

    private static void CutOuts(string? look)
    {
        foreach (var part in new[] { Card, Drawable[0], Drawable[5], Drawable[12] })
        {
            using var alone = Photo(part, On.Nothing);
            var truth = Pixels.From(alone);
            foreach (var on in new[] { On.White, On.Gray, On.Shadow, On.Black, On.Nothing })
            {
                using var photo = Photo(part, on);
                var source = PictureFile.Read(File(photo, png: on == On.Nothing));
                var kind = new CutOut(source);
                Check($"{part.Kind} {part.Family} on {on}: the background is seen", kind.Kind is CutOut.Backdrop.Plain or CutOut.Backdrop.Clear, $"{kind.Kind}, {kind.FrameShare:P0} of the frame, {kind.Sigma:0.0}");
                if (kind.Kind is not (CutOut.Backdrop.Plain or CutOut.Backdrop.Clear))
                    continue;
                var cut = kind.Cut().Picture;
                int both = 0, either = 0;
                for (int i = 0; i < truth.Data.Length; i++)
                {
                    bool a = truth.Data[i] >>> 24 > 128, b = cut.Data[i] >>> 24 > 128;
                    both += a && b ? 1 : 0;
                    either += a || b ? 1 : 0;
                }
                double same = both / (double)either;
                if (look is not null)
                {
                    using var pair = new Bitmap(source.Width * 2, source.Height);
                    using (var g = Graphics.FromImage(pair))
                    using (var before = source.ToBitmap())
                    using (var after = cut.ToBitmap())
                    {
                        g.Clear(Color.FromArgb(200, 60, 160));
                        g.DrawImageUnscaled(before, 0, 0);
                        g.DrawImageUnscaled(after, source.Width, 0);
                    }
                    pair.Save(Path.Combine(look, $"{part.Kind} {part.Family} on {on}.png"));
                }
                Check($"{part.Kind} {part.Family} on {on}: it's cut out along its edge", same > 0.97, $"{same:P1} the same");
            }
        }

        var white = PictureWork.Do(Shop("white"), keep: false);
        Check("the same photo in another size, and on nothing, looks the same", white.Picture!.LooksLike(PictureWork.Do(Shop("small"), keep: false).Picture!) && PictureWork.Do(Shop("clear"), keep: false).Picture!.LooksLike(white.Picture!));
        Check("other products don't", new[] { "other", "dual", "memory" }.All(o => !white.Picture!.LooksLike(PictureWork.Do(Shop(o), keep: false).Picture!)));
        Check("nor does the same in another color", !white.Picture!.LooksLike(white.Picture with { Data = white.Picture.Data.Select(v => v & unchecked((int)0xFF000000) | (v & 0xFFFFFF) / 2 & 0x7F7F7F).ToArray() }));
        Check("what's empty around it is cut off", white.Picture is { } p && p.Width > p.Height * 1.5 && Math.Abs(p.Width - 640 * 0.84) < 12, $"{white.Picture?.Width} x {white.Picture?.Height}");
        Check("it was easy", white.What == "cut" && white.Sure, white);
        Check("a room isn't a background that can be taken away", PictureWork.Do(Shop("room"), keep: false).Picture is null);
        Check("but the user's own picture is kept with it", PictureWork.Do(Shop("room"), keep: true) is { Picture: not null, What: "kept" });
        Check("a photo of which MiniMon knows what's where is only opened", PictureWork.Read(PictureWork.Do(PictureWork.Whole, Shop("white"))) is { What: "kept", Picture: { Width: 640, Height: 480 } });
        foreach (var (what, file) in new[] { ("text", Encoding.ASCII.GetBytes("This is no picture, whatever its name says.")), ("half a picture", Shop("white")[..200]), ("nothing", []), ("a WebP", Encoding.ASCII.GetBytes("RIFF....WEBPVP8 ")) })
        {
            bool refused = false;
            try { PictureWork.Do(file, keep: true); }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException) { refused = true; }
            Check($"{what} is refused", refused);
        }
    }

    // ---- The folder --------------------------------------------------------------------------

    private static void Folder(string work)
    {
        string folder = Path.Combine(work, "folder");
        var store = new PictureStore(folder);
        Check("nothing there yet", store.Read().Count == 0 && store.Status() == ("", "") && store.WrittenAt < DateTime.UtcNow.AddYears(-10));
        var picture = Drawings.Draw(Card).Within(200);
        string id = PictureStore.IdOf("https://a.com/1.jpg"), unused = PictureStore.IdOf("https://a.com/2.jpg");
        store.Save(id, picture);
        store.Save(unused, picture);
        var list = new Dictionary<string, FoundPart> { ["10DE-1"] = new("some words", 5, "", [new FoundPicture(id, "A “card”\n\u202Eodd", "a.com", "", picture.Width, picture.Height, true)], "MSI GeForce RTX 4070 Gaming X") };
        store.Write(list);
        var read = store.Read()["10DE-1"];
        Check("it's read as it was written, without odd characters", read is { Words: "some words", Next: 5 } && read.Pictures.Single() is { Title: "A “card” odd", Sure: true } one && one.Id == id, read.Pictures[0]);
        Check("and what the card is called", read.Model == "MSI GeForce RTX 4070 Gaming X", read.Model);
        Check("the picture, too", store.Load(id) is { } same && same.Width == picture.Width && same.Data.SequenceEqual(picture.Data));
        Check("one that belongs to nothing is deleted", store.Load(unused) is null);
        string foreign = PictureStore.IdOf("https://a.com/3.jpg");
        new PictureStore(folder).Save(foreign, picture); // not by this one, and in no list it has read
        store.Write(list);
        Check("one it knows nothing of stays: it may be the user's own, from a list that was lost", store.Load(foreign) is not null && store.Load(id) is not null);
        store.Say("10DE-1", "Searching");
        Check("what it's doing", store.Status() == ("10DE-1", "Searching"), store.Status());

        string file = Path.Combine(folder, id + ".pixels");
        var bytes = System.IO.File.ReadAllBytes(file);
        foreach (var (what, damaged) in new[] { ("cut off", bytes[..^4]), ("with more", [.. bytes, 0]), ("empty", []), ("of a size that can't be", [.. bytes[..4], 255, 255, 255, 127, .. bytes[8..]]), ("of another kind", [0, .. bytes[1..]]) })
        {
            System.IO.File.WriteAllBytes(file, damaged);
            Check($"a file that's {what} isn't shown", store.Load(id) is null);
        }
        foreach (string name in new[] { "..\\..\\settings", "0123456789abcde", "0123456789ABCDEF", "" })
            Check($"'{name}' is no picture's name", !PictureStore.IsId(name) && store.Load(name) is null);
        string found = Path.Combine(folder, "found.json");
        System.IO.File.WriteAllText(found, "{");
        Check("a damaged list: the one that was written with it counts", new PictureStore(folder).Read() is { Count: 1 } kept && kept["10DE-1"].Pictures.Single().Id == id);
        System.IO.File.Delete(found);
        Check("a list that's gone: the same", new PictureStore(folder).Read().ContainsKey("10DE-1"));
        System.IO.File.Delete(found + ".bak"); // from here on, there's only the damaged one
        foreach (string damaged in new[] { "", "{", "[]", """{"parts": 1}""", """{"parts": {"a": {"words": 5}}}""", """{"parts": {"a": {"words": "", "next": 0, "problem": "", "pictures": [{"id": "../x", "title": "", "from": "", "credit": "", "width": 1, "height": 1, "sure": true}]}}}""" })
        {
            System.IO.File.WriteAllText(Path.Combine(folder, "found.json"), damaged);
            Check($"a damaged list: {damaged}", store.Read().Values.All(p => p.Pictures.Count == 0));
        }
    }

    // ---- Starting with ordinary rights -------------------------------------------------------

    private static void Rights()
    {
        Check("something that works", OrdinaryRights.InTime(() => { }));
        Check("something that goes wrong", !OrdinaryRights.InTime(() => throw new InvalidOperationException()));
        var clock = Stopwatch.StartNew();
        Check("something that hangs isn't waited for", OrdinaryRights.InTime(() => Thread.Sleep(3000), 100) && clock.ElapsedMilliseconds < 2000, clock.ElapsedMilliseconds);
        Check("a program that isn't always run as an administrator", !OrdinaryRights.AlwaysRises(@"C:\no such folder\MiniMon.exe"));
    }

    // ---- A search, from start to end ---------------------------------------------------------

    private static void Search(string work, Server server)
    {
        var store = new PictureStore(Path.Combine(work, "search"));
        FoundPart Find(string words, string what = "find", string name = "ASUS TUF GeForce RTX 4090", string key = "card", PictureKind kind = PictureKind.GraphicsCard, string family = "3 fans", string chip = "")
        {
            int code = PictureFinder.Run([store.Folder, "", what, key, kind.ToString(), name, family, chip, words]);
            Check($"“{words}”: it ends well", code == (_helperStarts || name.Length == 0 ? 0 : 4), code);
            Check($"“{words}”: it says that it's done", store.Status().Key == "");
            return store.Read()[key];
        }

        var found = Find("ASUS GeForce RTX 4090 graphics card|ASUS GeForce RTX 4090");
        Check("two that fit, the right one first", found.Pictures.Select(p => p.Title).SequenceEqual(["ASUS TUF Gaming GeForce RTX 4090", "ASUS ROG Strix GeForce RTX 4090"]), string.Join(" | ", found.Pictures.Select(p => p.Title)));
        Check("where it's from", found.Pictures[0].From == "newegg.com", found.Pictures[0].From);
        Check("cut out", store.Load(found.Pictures[0].Id) is { } p && p.Data.Count(v => v >>> 24 == 0) > p.Data.Length / 50 && p.Width == found.Pictures[0].Width);
        Check("no problem, and there's more", found is { Problem: "", Next: 5, Words: "ASUS GeForce RTX 4090 graphics card" }, found);
        Check("it asked once", server.Asked.Count(a => a.StartsWith("search")) == 1, string.Join("; ", server.Asked));

        var more = Find("", "more");
        Check("more of them, behind the first, and none that's there already", more.Pictures.Count == 3 && more.Pictures[0].Id == found.Pictures[0].Id && more.Pictures[2].Title.Contains("Dual") && more.Next == 0, string.Join(" | ", more.Pictures.Select(p => p.Title)));

        // The user's own picture comes first, and stays.
        string own = Path.Combine(work, "my card.png"), no = Path.Combine(work, "no picture.png");
        System.IO.File.WriteAllBytes(own, Shop("room"));
        System.IO.File.WriteAllText(no, "This is no picture.");
        FoundPart Open(string file) { PictureFinder.Run([store.Folder, "", "open", "card", file]); return store.Read()["card"]; }
        var with = Open(own);
        Check("the user's own", with.Pictures.Count == 4 && with.Pictures[0] is { Title: "my card", From: PictureFinder.Own }, with.Pictures[0]);
        Check("one that isn't a picture", Open(no) is { Pictures.Count: 4, Problem.Length: > 0 });
        Check("one that isn't there", Open(own + "x") is { Pictures.Count: 4, Problem.Length: > 0 });

        Check("another search: the best, and the user's own", Find("ASUS GeForce RTX 4090").Pictures.Select(p => p.From).SequenceEqual(["newegg.com", "newegg.com", PictureFinder.Own]));
        Check("words that find nothing: a free photo of what comes closest, and the user's own", Find("nothing of the kind") is
            { Problem: "", Pictures: [{ From: "wikimedia.org", Title: "Gigabyte GeForce RTX 4070 Aero OC", Credit: "Jacek Halicki, CC BY-SA 4.0, Wikimedia Commons" }, { From: PictureFinder.Own }], Words: "nothing of the kind" }, store.Read()["card"]);
        Check("nothing at all", Find("nothing of the kind", family: "1 fan") is { Problem.Length: > 0, Pictures: [{ From: PictureFinder.Own }], Words: "nothing of the kind" }, store.Read()["card"]);
        Check("the wider words, when the first find nothing", Find("nothing of the kind|ASUS GeForce RTX 4090") is { Problem: "", Pictures.Count: 3, Words: "ASUS GeForce RTX 4090" });
        foreach (string trouble in new[] { "used up", "out of order", "badly packed", "nonsense" })
            Check($"“{trouble}”: what was there before stays", Find(trouble) is { Problem.Length: > 0, Pictures.Count: 3 }, store.Read()["card"]);
        foreach (string trouble in new[] { "used up", "out of order", "badly packed", "nonsense" })
            Check($"“{trouble}”: there's a problem, a free photo meanwhile, and the next start tries it again", Find(trouble, key: trouble) is { Problem.Length: > 0, Pictures: [{ From: "wikimedia.org" }] } f && f.Words == (trouble == "nonsense" ? trouble : ""), store.Read()[trouble]);
        Check("when it works again, what it finds takes the free photo's place", Find("ASUS GeForce RTX 4090", key: "used up") is { Problem: "", Pictures: [{ From: "newegg.com" }, { From: "newegg.com" }] }, store.Read()["used up"]);
        Check("the same photo twice: only if the second is much larger, and then that's the first", Find("ASUS GeForce RTX 4090 small and large", key: "sizes") is { Pictures: [{ Width: var first }, { Width: var second }] } && first > second * 1.3, string.Join(" | ", store.Read()["sizes"].Pictures));
        Check("no pictures that can be used", Find("ASUS GeForce RTX 4090 in a room", key: "room", family: "1 fan") is { Problem.Length: > 0, Pictures.Count: 0 });

        // A card whose model isn't known: that's looked up first, and then it's what is searched for.
        const string card = "10DE-A000-B0001043", chip = "GeForce RTX 4090", asus = "ASUS GeForce RTX 4090", model = "ASUS TUF Gaming GeForce RTX 4090 OC";
        server.HasLists = false;
        Check("without the lists it's searched for by its chip", Find($"{asus} graphics card", name: asus, key: card, chip: chip) is { Model: null, Pictures.Count: 2 } f1 && f1.Words == $"{asus} graphics card", store.Read()[card]);
        server.HasLists = true;
        Check("the next time it's looked up, and searched for by its name", Find($"{asus} graphics card", name: asus, key: card, chip: chip) is { Pictures.Count: 2 } f2 && f2.Model == model && f2.Words == model[..^3], store.Read()[card]);
        int lists = server.Lists;
        Check("it isn't looked up again", Find($"{asus} graphics card", name: asus, key: card, chip: chip).Model == model && server.Lists == lists, server.Lists - lists);
        Check("the user's own words are what's searched for", Find("my ASUS GeForce RTX 4090", name: "my ASUS GeForce RTX 4090", key: card, chip: chip) is { Words: "my ASUS GeForce RTX 4090" } f3 && f3.Model == model, store.Read()[card]);
        Check("one that no list knows", Find($"{asus} graphics card", name: asus, key: "10DE-A000-FFFF1043", chip: chip) is { Model: "", Pictures.Count: 2 } && server.Lists == lists + 2, server.Lists - lists);
        Check("a photo that MiniMon knows", Find("", name: "AMD Ryzen 5 5600X", key: "cpu", kind: PictureKind.Processor, family: "AM4") is { Problem: "", Pictures: [{ From: "wikimedia.org", Credit: "Phiarc, CC BY-SA 4.0, Wikimedia Commons" }] });
        Check("and those that look most like it", Find("", name: "AMD Ryzen 5 5500", key: "cpu", kind: PictureKind.Processor, family: "AM4").Pictures.Select(p => p.Title).SequenceEqual(["AMD Ryzen 5 5600X", "AMD Ryzen 7 5700X", "AMD Ryzen 7 5800X3D"]), string.Join(", ", store.Read()["cpu"].Pictures.Select(p => p.Title)));
        server.IsBusy = true;
        int before = server.Asked.Count;
        Check("Wikimedia has been asked too often: what was there before stays, and it isn't asked for the next one", Find("", name: "AMD Ryzen 5 5500", key: "cpu", kind: PictureKind.Processor, family: "AM4") is { Problem.Length: > 0, Pictures.Count: 3 }
            && server.Asked.Count == before + 1, $"{server.Asked.Count - before} asked, {store.Read()["cpu"]}");
        server.IsBusy = false;
        Check("only ever by https, and where it may", server.Asked.All(a => !a.Contains("http://") && !a.Contains("evil")), string.Join("; ", server.Asked));

        PictureFinder.Run([store.Folder, "", "delete"]);
        var left = store.Read();
        Check("all are deleted but the user's own", left.Count == 1 && left["card"].Pictures is [{ From: PictureFinder.Own }] && Directory.GetFiles(store.Folder, "*.pixels").Length == 1, string.Join(", ", left.Keys));

        // The list is damaged, too long, gone or in use: the user's own picture stays, in the list and in the folder. What was found can still be deleted.
        string index = Path.Combine(store.Folder, "found.json"), mine = left["card"].Pictures[0].Id;
        int Files() => Directory.GetFiles(store.Folder, "*.pixels").Length;
        bool Mine() => store.Load(mine) is not null && new PictureStore(store.Folder).Read().GetValueOrDefault("card") is { } card && card.Pictures.Any(p => p.Id == mine && p.From == PictureFinder.Own);
        void Lose(string how)
        {
            var whole = System.IO.File.ReadAllBytes(index);
            if (how == "gone")
                System.IO.File.Delete(index);
            else
                System.IO.File.WriteAllBytes(index, how switch { "cut off" => whole[..(whole.Length / 2)], "empty" => [], _ => [.. whole, .. Enumerable.Repeat((byte)' ', 600 * 1024)] });
        }
        foreach (string how in new[] { "cut off", "empty", "too long", "gone" })
        {
            Check($"a list that's {how}: found again first", Find("ASUS GeForce RTX 4090").Pictures.Count == 3 && Files() == 3, Files());
            Lose(how);
            Check($"a list that's {how}: the user's own is still shown", Mine());
            Check($"a list that's {how}: a search keeps it", Find("ASUS GeForce RTX 4090").Pictures.Select(p => p.From).SequenceEqual(["newegg.com", "newegg.com", PictureFinder.Own]) && Mine() && Files() == 3, Files());
            Lose(how);
            PictureFinder.Run([store.Folder, "", "delete"]);
            Check($"a list that's {how}: what was found is deleted, the user's own isn't", Mine() && Files() == 1 && store.Read().Count == 1, Files());
        }
        Find("ASUS GeForce RTX 4090");
        using (new FileStream(index, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Check("a list that's in use: the user's own is still shown", Mine());
            int code = PictureFinder.Run([store.Folder, "", "delete"]);
            Check("a list that's in use: nothing is deleted, as nothing can be written", code == 2 && Files() == 3, $"{code}, {Files()}");
        }
        Check("a list that was in use: all is as it was", Mine() && store.Read()["card"].Pictures.Count == 3);
        Lose("cut off");
        System.IO.File.Delete(index + ".bak");
        PictureFinder.Run([store.Folder, "", "delete"]);
        Check("with no list at all to go by, nothing in the folder is deleted", store.Load(mine) is not null && Files() == 3, Files());
    }

    // ---- What MiniMon's window has of it -----------------------------------------------------

    private static void InMiniMon(string work, Server server)
    {
        if (Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft")))
        {
            Console.WriteLine("  Skipped: it would change your settings. tools\\run-tests.ps1 gives it some of its own.");
            return;
        }
        HardwarePart card = new(PicturePart.Gpu, PictureKind.GraphicsCard, "10DE-1", "ASUS TUF GeForce RTX 4090", ["ASUS GeForce RTX 4090 graphics card"], "3 fans"),
            memory = new(PicturePart.Ram, PictureKind.Memory, "ram", "Memory", [], "DDR5", 2), processor = new(PicturePart.Cpu, PictureKind.Processor, "cpu 5600X", "AMD Ryzen 5 5600X", [], "AM4");
        var settings = new AppSettings();
        using var pictures = new HardwarePictures(settings, [card, memory, processor]);
        string Of(PicturePart part) => pictures.ShownOf(part).Id;
        bool Drawn(params HardwarePart[] parts) => parts.All(p => Of(p.Part) == Drawings.IdOf(p));
        void Done(string what) => Check($"{what}: it ends", Within(30, () => !pictures.IsSearching) && pictures.Problem == "", pictures.Problem);
        void Forget() { lock (server.Asked) server.Asked.Clear(); }

        Forget();
        Check("on from the start, but nothing is asked while no pictures are shown", pictures.On && Drawn(card, memory, processor) && !Within(1, () => pictures.IsSearching || server.Asked.Count > 0) && !pictures.HasFound);
        pictures.Needed = true;
        Check("as soon as they are, it searches, and says for what", pictures.IsSearching && Within(20, () => server.Asked.Contains($"search {card.Words[0]}")) && pictures.Doing.Key == card.Key, $"{pictures.Doing}, {server.Asked.FirstOrDefault()}");
        Done("by itself");
        Check("all have a photo by itself", new[] { PicturePart.Gpu, PicturePart.Ram, PicturePart.Cpu }.All(p => PictureStore.IsId(Of(p))) && pictures.TriesAgainIn is null, pictures.TriesAgainIn);
        (pictures.Needed, pictures.Needed) = (false, true);
        Check("shown again another time: that's not another search", !pictures.IsSearching);
        pictures.Delete();
        Done("deleted for the next");
        Forget();
        pictures.Needed = false;
        pictures.Needed = true;
        Check("off is off", !pictures.On && !pictures.IsSearching && !Within(1, () => server.Asked.Count > 0) && !AppSettings.Load().PicturesOn);
        foreach (float scale in new[] { 1, 1.25f, 1.5f, 1.75f, 2, 2.25f, 2.5f, 3 })
        {
            using var window = new PicturesForm(pictures, (_, _, _) => { }, () => false, () => { }, scale);
            var cut = AllOf<Label>(window).Where(l => l.Text.Length > 0 &&
                TextRenderer.MeasureText(l.Text, l.Font, new Size(l.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix).Height > l.Height).Select(l => l.Text);
            Check($"at {scale * 100} %, there's room for the window's text", !cut.Any(), string.Join(" | ", cut));
            if (scale == 1.5f) // many laptops: less the taskbar and the window's title
                Check("it fits a screen with 1080 lines", window.ClientSize.Height <= 1080 - 72 - 47, window.ClientSize.Height);
        }
        // With as many parts as there can be, its rows are scrolled where the screen isn't high enough for them.
        HardwarePart[] others = [.. Enumerable.Range(0, Drives.Most).Select(i => new HardwarePart(PicturePart.Drive1 + i, PictureKind.Drive, "drive " + i, "WD_BLACK SN750 SE 1TB", ["SN750 SE SSD"], DriveModels.Stick)),
            new HardwarePart(PicturePart.Board, PictureKind.Motherboard, "board", "MSI MAG B660 TOMAHAWK WIFI DDR4", ["MSI MAG B660 TOMAHAWK WIFI DDR4 motherboard"], HardwareParts.Atx)];
        using (var many = new HardwarePictures(new AppSettings(), [card, memory, processor, .. others]))
        {
            foreach (float scale in new[] { 1, 1.5f, 2, 3 })
            {
                using var window = new PicturesForm(many, (_, _, _) => { }, () => false, () => { }, scale) { StartPosition = FormStartPosition.Manual, Location = new(-20000, -20000) };
                ShowWindow(window.Handle, 8 /* SW_SHOWNA */);
                var list = AllOf<Panel>(window).Single();
                var boxes = AllOf<TextBox>(window).ToList();
                Check($"eight parts at {scale * 100} %: the window fits the screen", window.Height <= Math.Max(Screen.PrimaryScreen!.WorkingArea.Height, 336 * scale + 45), $"{window.Height} of {Screen.PrimaryScreen.WorkingArea.Height}");
                Check($"eight parts at {scale * 100} %: each has its row", boxes.Count == 8 && boxes.Count(b => b.Text == "SN750 SE SSD") == 4);
                Check($"eight parts at {scale * 100} %: all can be scrolled to, none is cut off beside the scroll bar", list.DisplayRectangle.Height >= boxes.Max(b => b.Bottom) - boxes.Min(b => b.Top) && !list.HorizontalScroll.Visible
                    && list.Controls.Cast<Control>().All(c => c.Right <= list.ClientSize.Width), $"{list.ClientSize}, {list.DisplayRectangle}, {list.Controls.Cast<Control>().Max(c => c.Right)}");
                // A screen too low for one row and what's below it, as the server's at 300 %: Windows makes no window higher than the screen, and the buttons are cut off.
                bool hasRoom = 336 * scale + 45 <= Screen.PrimaryScreen.WorkingArea.Height;
                Check($"eight parts at {scale * 100} %: what's below the rows is below them", !hasRoom || AllOf<Button>(window).Where(b => b.Text is "Close" or "Delete found pictures").All(b => b.Top >= list.Bottom && b.Bottom <= window.ClientSize.Height));
            }
        }
        Forget();
        // Shown where there's no screen, and without getting the keyboard: this may run while somebody works.
        using (var window = new PicturesForm(pictures, (_, _, _) => { }, () => false, () => { }, 1) { StartPosition = FormStartPosition.Manual, Location = new(-20000, -20000) })
        {
            ShowWindow(window.Handle, 8 /* SW_SHOWNA */);
            var (get, box) = (AllOf<Button>(window).First(b => b.Text == "Get real photos"), AllOf<CheckBox>(window).First());
            Check("while it's off, the window has a button for it, and no box", get.Visible && !box.Visible, $"{get.Visible}, {box.Visible}");
            get.PerformClick();
            Check("the button turns it on, and then there's a box to turn it off", pictures.On && !get.Visible && box is { Visible: true, Checked: true }, $"{pictures.On}, {get.Visible}, {box.Visible}");
            box.Checked = false;
            Check("the box turns it off, and there's the button again", !pictures.On && !pictures.IsSearching && get.Visible && !box.Visible, $"{pictures.On}, {get.Visible}, {box.Visible}");
            Forget();
            get.PerformClick();
        }
        Done("turned on");
        Check("all have a photo", PictureStore.IsId(Of(PicturePart.Gpu)) && PictureStore.IsId(Of(PicturePart.Cpu)) && PictureStore.IsId(Of(PicturePart.Ram)), $"{Of(PicturePart.Gpu)}, {Of(PicturePart.Ram)}, {Of(PicturePart.Cpu)}");
        string best = Of(PicturePart.Gpu);
        var choices = pictures.ChoicesOf(card);
        Check("it's the best one", choices.Count == 2 && choices[0].Id == best, choices.Count);
        Check("only the memory's is of something that looks like it", !pictures.IsAlike(card, choices[0]) && !pictures.IsAlike(processor, pictures.ChoicesOf(processor)[0]) && pictures.IsAlike(memory, pictures.ChoicesOf(memory)[0]));
        Check("of a card that isn't known down to the model, too", pictures.IsAlike(card with { IsExact = false }, choices[0]) && pictures.IsAlike(card with { Words = ["ASUS ROG Strix GeForce RTX 4090", .. card.Words] }, choices[0]));

        pictures.Choose(card, choices[1].Id);
        Check("the user's choice", Of(PicturePart.Gpu) == choices[1].Id && AppSettings.Load().PictureChoices[card.Key].Id == choices[1].Id);
        pictures.Choose(card, HardwarePictures.Drawing);
        Check("a drawing after all", Drawn(card));
        pictures.Choose(card, "");
        Check("no choice: the best again", Of(PicturePart.Gpu) == best && !AppSettings.Load().PictureChoices.ContainsKey(card.Key));

        // Painted: green and 30 % full, and gray above.
        var shown = pictures.ShownOf(PicturePart.Gpu);
        var at = new Rectangle(5, 5, 150, 150 * shown.Height / shown.Width);
        using (var bitmap = new Bitmap(at.Width + 10, at.Height + 10))
        {
            using (var g = Graphics.FromImage(bitmap))
                pictures.Paint(g, at, shown, PictureLook.Default with { Strength = 100 }, new Level(30, 30), 60, 80, Palette.Dark with { Cool = Color.Lime });
            var painted = Pixels.From(bitmap);
            double Green(int from, int to) => Enumerable.Range(from, to - from).SelectMany(y => Enumerable.Range(0, painted.Width).Select(x => painted.Data[y * painted.Width + x])).Where(v => v >>> 24 > 200).Average(v => (v >> 8 & 255) - (v >> 16 & 255));
            int edge = at.Bottom - at.Height * 30 / 100;
            var (below, above) = (Green(edge + 2, at.Bottom), Green(at.Top, edge - 2));
            Check("it's in its color up to the load", below > 100 && above < below * 0.4, $"{below:0} below, {above:0} above");
            Check("nothing is painted beside it", Enumerable.Range(0, painted.Data.Length).All(i => at.Contains(i % painted.Width, i / painted.Width) || painted.Data[i] == 0));
        }

        string own = Path.Combine(work, "own.png");
        System.IO.File.WriteAllBytes(own, Shop("clear"));
        pictures.Open(card, own);
        Done("the user's own picture");
        string mine = Of(PicturePart.Gpu);
        Check("it's chosen at once", mine != best && pictures.ChoiceOf(card).Id == mine && pictures.ChoicesOf(card).First(c => c.Id == mine).From == PictureFinder.Own);

        pictures.On = false;
        Check("off: the user's own stays, the others are drawn", Of(PicturePart.Gpu) == mine && Drawn(memory, processor) && pictures.ChoicesOf(card).Count == 1);
        int asked = server.Asked.Count;
        pictures.On = true;
        Check("on again: what was found is there, and isn't searched for again", !pictures.IsSearching && PictureStore.IsId(Of(PicturePart.Cpu)) && server.Asked.Count == asked);

        pictures.Search(card, "nothing \"of\" the kind");
        Done("other words");
        Check("the user's words, without what doesn't belong in a search", pictures.WordsOf(card) == "nothing of the kind" && server.Asked[0] == "search nothing of the kind", server.Asked[0]);
        Check("there's a free photo and the user's own to choose from", pictures.ChoicesOf(card) is [{ From: "wikimedia.org" } free, { From: PictureFinder.Own }] && pictures.IsAlike(card, free) && !pictures.IsAlike(card, pictures.ChoicesOf(card)[1]));

        pictures.Delete();
        Done("deleted");
        Check("it's off, and all from the internet is gone", !pictures.On && !pictures.HasFound && !AppSettings.Load().PicturesOn && Directory.GetFiles(HardwarePictures.Folder, "*.pixels").Length == 1);

        // Turned off while it searches, and before it has really begun.
        pictures.On = true;
        pictures.Search(card, "a slow answer");
        Check("it searches", Within(20, () => server.Asked.Last() == "search a slow answer"));
        pictures.On = false;
        Check("off: that search is over at once", !PictureFinder.IsRunning && !pictures.IsSearching && pictures.Problem == "", pictures.Problem);
        Forget();
        for (int i = 0; i < 3; i++)
        {
            pictures.On = true;
            pictures.Search(card, "a slow answer");
            pictures.On = false;
            Check("on and off again: it isn't searching", !pictures.IsSearching && pictures.Doing == ("", ""), pictures.Doing);
        }
        Check("and nothing was asked", !Within(2, () => server.Asked.Count > 0 || pictures.IsSearching) && !PictureFinder.IsRunning, server.Asked.FirstOrDefault());

        // Interrupted when there was one picture already: that's shown, and the rest is searched for the next time.
        pictures.On = true;
        pictures.Search(card, "ASUS GeForce RTX 4090 with a slow one");
        Check("its first picture is there", Within(20, () => server.Asked.Any(a => a.EndsWith("slow.jpg"))) && Within(5, () => pictures.ChoicesOf(card).Any(c => c.Title == "ASUS GeForce RTX 4090")));
        pictures.On = false;
        Forget();
        pictures.On = true;
        Check("it's shown, and the search begins again", PictureStore.IsId(Of(PicturePart.Gpu)) && Within(20, () => server.Asked.Contains("search ASUS GeForce RTX 4090 with a slow one")), server.Asked.FirstOrDefault());
        Done("this time to the end");
        Forget();
        pictures.On = false;
        pictures.On = true;
        Check("then it's done", !pictures.IsSearching && !Within(1, () => server.Asked.Count > 0), server.Asked.FirstOrDefault());

        // The user's own picture doesn't wait for a search: that begins again after it.
        pictures.Search(card, "ASUS GeForce RTX 4090 with a slow one");
        Check("it searches once more", Within(20, () => server.Asked.Any(a => a.EndsWith("slow.jpg"))));
        Forget();
        string another = Path.Combine(work, "another.png");
        System.IO.File.WriteAllBytes(another, Shop("white"));
        pictures.Open(card, another);
        Check("the user's own picture is there although it was searching", Within(20, () => pictures.ChoicesOf(card).FirstOrDefault(c => c.Id == pictures.ChoiceOf(card).Id) is { Title: "another", From: PictureFinder.Own }), pictures.ChoiceOf(card));
        Check("and the search goes on after that", Within(20, () => server.Asked.Contains("search ASUS GeForce RTX 4090 with a slow one")), server.Asked.FirstOrDefault());
        Done("the search that was interrupted");
        Check("the user's own is still the one that's shown", Of(PicturePart.Gpu) == pictures.ChoiceOf(card).Id && pictures.ChoicesOf(card).Any(c => c.Title == "ASUS GeForce RTX 4090"), string.Join(" | ", pictures.ChoicesOf(card).Select(c => c.Title)));

        pictures.Search(card, "");
        Check("without words, it's what MiniMon makes of the hardware", pictures.WordsOf(card) == card.Words[0] && !AppSettings.Load().PictureChoices.ContainsKey(card.Key));
        Done("searched for that");
        Check("that was asked", server.Asked[0] == $"search {card.Words[0]}" && PictureStore.IsId(Of(PicturePart.Gpu)), server.Asked[0]);
        Forget();
        using (var next = new HardwarePictures(AppSettings.Load(), [card with { Words = ["ASUS GeForce RTX 4090 OC graphics card"] }, memory, processor]))
        {
            next.Needed = true;
            Check("another start, and another name for the same card: it isn't searched for again", next.On && !next.IsSearching && next.ShownOf(PicturePart.Gpu) == pictures.ShownOf(PicturePart.Gpu));
        }

        // The database has had enough for today: MiniMon tries again by itself, after a longer wait each time, and not once it's off.
        for (int i = 0; i < 2; i++)
        {
            pictures.Search(card, "used up");
            Done("a search that can't be done");
            Check("it says so, and tries again", pictures.FoundOf(card)!.Problem.EndsWith("MiniMon tries again later.") && pictures.TriesAgainIn == TimeSpan.FromMinutes(i == 0 ? 1 : 5), $"{pictures.FoundOf(card)!.Problem} {pictures.TriesAgainIn}");
        }
        pictures.On = false;
        Check("off: it doesn't", pictures.TriesAgainIn is null, pictures.TriesAgainIn);
        pictures.On = true;
        Done("on again, which tries at once");
        Check("and then waits as at first", pictures.TriesAgainIn == TimeSpan.FromMinutes(1), pictures.TriesAgainIn);
        pictures.Search(card, "");
        Done("one that can be done");
        Check("then there's nothing to try again", pictures.TriesAgainIn is null, pictures.TriesAgainIn);

        // Ended by force.
        pictures.Search(card, "a slow answer");
        Check("it searches once more", Within(20, () => server.Asked.Contains("search a slow answer")));
        foreach (var finder in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName).Where(p => p.Id != Environment.ProcessId))
            finder.Kill();
        Check("its end is noticed, and said", Within(5, () => !pictures.IsSearching) && pictures.Problem.Contains("before it was done"), pictures.Problem);
        Check("what was there before is still there", PictureStore.IsId(Of(PicturePart.Gpu)));
        pictures.On = false;
        Check("off: that's no problem any more", pictures.Problem == "", pictures.Problem);
    }

    /// <summary>Waits until it's so. MiniMon follows its search with a timer, so messages go on meanwhile.</summary>
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int how);

    private static IEnumerable<T> AllOf<T>(Control of) where T : Control => of.Controls.Cast<Control>().SelectMany(c => AllOf<T>(c).Prepend((c as T)!)).Where(c => c is not null);

    private static bool Within(double seconds, Func<bool> isSo)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds; Thread.Sleep(20))
        {
            Application.DoEvents();
            if (isSo())
                return true;
        }
        return false;
    }

    // ---- When MiniMon closes -----------------------------------------------------------------

    private static void LettingGo(string work)
    {
        var store = new PictureStore(Path.Combine(work, "leash"));
        var leash = new Leash();
        Check("it starts", PictureFinder.Find(store, leash, [new HardwarePart(default, PictureKind.GraphicsCard, "card", "ASUS", ["a slow answer"], "3 fans")]));
        Check("it searches", Within(20, () => store.Status().Doing.StartsWith("Searching")), store.Status());
        Thread.Sleep(700);
        Check("it goes on for as long as it's wanted", PictureFinder.IsRunning);
        leash.Dispose();
        Check("and then it ends", Within(3, () => !PictureFinder.IsRunning));
    }

    // ---- The program that opens foreign pictures ---------------------------------------------

    private const byte GetOut = 99;

    /// <summary>In the closed-off program: what a harmful picture could try there.</summary>
    private static string TryToGetOut(string[] about)
    {
        string Can(Action what)
        {
            try { what(); return "yes"; }
            catch (Exception) { return "no"; }
        }
        return string.Join(' ',
            "read:" + Can(() => System.IO.File.ReadAllText(about[0])), "write:" + Can(() => System.IO.File.WriteAllText(about[0] + ".out", "out")),
            "connect:" + Can(() => { using var c = new TcpClient(); if (!c.ConnectAsync("127.0.0.1", int.Parse(about[1])).Wait(1500)) throw new TimeoutException(); }),
            "start:" + Can(() => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/c exit") { UseShellExecute = false })!.Dispose()));
    }

    private static void ClosedOff(string work, Server server, bool administrator)
    {
        using var helper = PictureHelper.Start();
        if (helper is null && administrator)
        {
            Console.WriteLine($"  Skipped: as an administrator here, it doesn't start ({PictureHelper.WhyNot}).");
            return;
        }
        Check("it starts", helper is not null, PictureHelper.WhyNot);
        if (helper is null)
            return;
        string secret = Path.Combine(work, "secret.txt");
        System.IO.File.WriteAllText(secret, "secret");
        string said = helper.Ask(GetOut, Encoding.UTF8.GetBytes($"{secret}|{server.Port}"), TimeSpan.FromSeconds(20)).Text;
        Check("it can't read or write files, connect to anything, or start a program", said == "read:no write:no connect:no start:no", said);
        Check("those checks can fail: here, all of it works", TryToGetOut([secret, server.Port.ToString()]) == "read:yes write:yes connect:yes start:yes", TryToGetOut([secret, server.Port.ToString()]));
        var there = PictureWork.Read(helper.Ask(PictureWork.CutOrRefuse, Shop("white"), TimeSpan.FromSeconds(20)));
        var here = PictureWork.Do(Shop("white"), keep: false);
        Check("it cuts out as well as here", there is { What: "cut", Sure: true, Picture: { } p } && p.Data.SequenceEqual(here.Picture!.Data), there);
        Check("and opens a photo as it is", PictureWork.Read(helper.Ask(PictureWork.Whole, Shop("white"), TimeSpan.FromSeconds(20))) is { What: "kept", Picture: { Width: 640, Height: 480 } });
        Check("a file that's no picture doesn't end it", helper.Ask(PictureWork.CutOrKeep, "no picture"u8.ToArray(), TimeSpan.FromSeconds(20)) is { Picture: null } && helper.Ask(PictureWork.Ready, default, TimeSpan.FromSeconds(20)).Text == "ready");
    }
}
