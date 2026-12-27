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
internal static class Checks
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
                ("what's in a PC", Parts), ("this PC", ThisPc), ("an answer", Answers), ("addresses", Addresses), ("colors", Colors), ("drawings", DrawAll), ("cutting out", () => CutOuts(look)),
                ("the folder", () => Folder(work)), ("a search", () => Search(work, server)), ("in MiniMon", () => InMiniMon(work, server)), ("letting go", () => LettingGo(work)), ("closed off", () => ClosedOff(work, server, administrator)),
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
        }

        // A card that's known by its number down to the model, and another of the same maker.
        var exact = HardwareParts.Of(new("NVIDIA GeForce RTX 4090", 0x10DE, 0x2684, 0x88E61043, false, "12th Gen Intel(R) Core(TM) i7-12700", [new("Patriot", "3200 C16 Series", "DDR4", 2, 32768), new("Corsair", "CMHX8GD3200Z16H4", "DDR4", 2, 8192)], false));
        Is("desktop", exact[0], PictureKind.GraphicsCard, "ASUS TUF Gaming GeForce RTX 4090 OG OC", "3 fans", "ASUS GeForce RTX 4090 graphics card", "ASUS GeForce RTX 4090", "GeForce RTX 4090 graphics card");
        Is("desktop", exact[1], PictureKind.Memory, "Corsair Vengeance RGB Pro SL DDR4", "DDR4", "Corsair Vengeance RGB Pro SL DDR4 desktop memory");
        Is("desktop", exact[2], PictureKind.Processor, "Intel Core i7-12700", "LGA1700");
        Check("desktop: four modules", exact[1].Count == 4, exact[1].Count);
        Check("desktop: the parts are in their order", exact.Select(p => p.Part).SequenceEqual(Enum.GetValues<PicturePart>()));

        var other = HardwareParts.Of(Pc("AMD Radeon RX 7800 XT", 0x1002, 0x475D1DA2, "AMD Ryzen 7 7800X3D 8-Core Processor", [new("G.Skill", "F5-6000J3038F16G", "DDR5", 2, 16384)]));
        Is("desktop with AMD", other[0], PictureKind.GraphicsCard, "Sapphire Radeon RX 7800 XT", "3 fans", "Sapphire Radeon RX 7800 XT graphics card", "Sapphire Radeon RX 7800 XT", "Radeon RX 7800 XT graphics card");
        Is("desktop with AMD", other[1], PictureKind.Memory, "G.Skill Trident Z5 DDR5", "DDR5", "G.Skill Trident Z5 DDR5 desktop memory");
        Is("desktop with AMD", other[2], PictureKind.Processor, "AMD Ryzen 7 7800X3D", "AM5");

        // Its chip maker's own number says nothing about who made the card.
        var unknown = HardwareParts.Of(Pc("NVIDIA GeForce GTX 1660", 0x10DE, 0x000010DE, "Intel(R) Core(TM) i5-9600K CPU @ 3.70GHz", []));
        Is("card of no known maker", unknown[0], PictureKind.GraphicsCard, "GeForce GTX 1660", "2 fans", "GeForce GTX 1660 graphics card", "GeForce GTX 1660");
        Is("memory that isn't known", unknown[1], PictureKind.Memory, "Memory", "DDR4");
        Is("card of no known maker", unknown[2], PictureKind.Processor, "Intel Core i5-9600K", "LGA1151");

        // Graphics in the processor: it's one picture.
        var built = HardwareParts.Of(Pc("Intel(R) UHD Graphics 770", 0x8086, 0x86941043, "13th Gen Intel(R) Core(TM) i5-13500", [new("Kingston", "KF552C40-16", "DDR5", 2, 16384)]));
        Check("graphics in the processor: both are the processor's", built[0].Key == built[2].Key && built[0].Part == PicturePart.Gpu && built[0].Kind == PictureKind.Processor, built[0]);
        Is("graphics in the processor", built[1], PictureKind.Memory, "Kingston FURY Beast DDR5", "DDR5", "Kingston FURY Beast DDR5 desktop memory");

        // In a laptop everything's soldered in: there, the picture is the laptop.
        var laptop = HardwareParts.Of(Pc("NVIDIA GeForce RTX 4070 Laptop GPU", 0x10DE, 0x10431043, "AMD Ryzen 9 8945HS w/ Radeon 780M Graphics", [new("Micron", "MT62F2G32D4DS", "LPDDR5", 4)], true, "ASUSTeK COMPUTER INC.", "ROG Zephyrus G14 GA403UI_GA403UI"));
        Is("laptop", laptop[0], PictureKind.Laptop, "ASUS ROG Zephyrus G14 GA403UI", "laptop", "ASUS ROG Zephyrus G14 GA403UI laptop", "ASUS ROG Zephyrus G14 laptop");
        Is("laptop", laptop[1], PictureKind.Memory, "Micron MT62F2G32D4DS", "DDR5");
        Is("laptop", laptop[2], PictureKind.Processor, "AMD Ryzen 9 8945HS", "chip");
        Check("Lenovo has the name in another place", HardwareParts.LaptopName("LENOVO", "21HD0051MX", "ThinkPad T14s Gen 4") == "Lenovo ThinkPad T14s Gen 4", HardwareParts.LaptopName("LENOVO", "21HD0051MX", "ThinkPad T14s Gen 4"));
        Check("a name nobody filled in is none", HardwareParts.LaptopName("To Be Filled By O.E.M.", "System Product Name", "Default string") == "");

        foreach (var (name, socket) in new[]
        {
            ("Intel Core Ultra 7 265K", "LGA1851"), ("Intel Core Ultra 7 155H", "chip"), ("Intel Core i9-14900KS", "LGA1700"), ("Intel Core i5-11400F", "LGA1200"), ("Intel Core i7-8700", "LGA1151"), ("Intel Core i7-1260P", "chip"),
            ("Intel Core i7-13700H", "chip"), ("AMD Ryzen 5 5600X", "AM4"), ("AMD Ryzen 9 9950X", "AM5"), ("AMD Ryzen 7 7840U", "chip"), ("AMD Ryzen Threadripper 3970X", "chip"), ("", "chip"),
        })
            Check($"{name} is for {socket}", HardwareParts.SocketOf(name, laptop: false) == socket, HardwareParts.SocketOf(name, laptop: false));
        foreach (var (maker, number, brand) in new[] { ("9E02", "", "Corsair"), ("0x04CD000000000000", "", "G.Skill"), ("Unknown", "KF560C36-16", "Kingston"), ("Crucial Technology", "CT16G48C40U5", "Crucial"), ("Samsung", "M471A1K43", "Samsung") })
            Check($"'{maker}' '{number}' is {brand}", HardwareParts.BrandOf(maker, number) == brand, HardwareParts.BrandOf(maker, number));
        Check("what goes into a search has no quotation marks or the like in it", HardwareParts.Safe("Ab\"c' <d>\\ | é ™ 1/2-3 (x)") == "Ab c d 1/2-3 (x)", HardwareParts.Safe("Ab\"c' <d>\\ | é ™ 1/2-3 (x)"));
    }

    private static void ThisPc()
    {
        var parts = HardwareParts.Read(null);
        foreach (var p in parts)
            Console.WriteLine($"  {p.Part}: {p.Name} ({p.Kind}, {p.Family}, {p.Count})");
        Check("three parts", parts.Count == 3 && parts.Select(p => p.Part).SequenceEqual(Enum.GetValues<PicturePart>()));
        Check("they're all called something", parts.All(p => p.Name.Length > 0 && p.Key.Length > 0 && p.Family.Length > 0));
        Check("nothing odd in the words", parts.SelectMany(p => p.Words).All(w => w == HardwareParts.Safe(w)));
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
        Are("laptops: with every word", Taken(PictureKind.Laptop, "ASUS ROG Zephyrus G14", "ASUS ROG Zephyrus G14 laptop",
            "ASUS ROG Strix G16 Gaming Laptop", "ASUS ROG Zephyrus G14 bundle with mouse and backpack", "ASUS ROG Zephyrus G14 14\" OLED"), "ASUS ROG Zephyrus G14 14\" OLED", "ASUS ROG Zephyrus G14 bundle with mouse and backpack");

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
        .. new[] { "LGA1700", "LGA1200", "LGA1151", "LGA1851", "AM4", "AM5", "chip" }.Select(f => new HardwarePart(PicturePart.Cpu, PictureKind.Processor, "", "Intel Core i7-12700", [], f)),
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
        Check("what's empty around it is cut off", white.Picture is { } p && p.Width > p.Height * 1.5 && Math.Abs(p.Width - 640 * 0.84) < 12, $"{white.Picture?.Width} x {white.Picture?.Height}");
        Check("it was easy", white.What == "cut" && white.Sure, white);
        Check("a room isn't a background that can be taken away", PictureWork.Do(Shop("room"), keep: false).Picture is null);
        Check("but the user's own picture is kept with it", PictureWork.Do(Shop("room"), keep: true) is { Picture: not null, What: "kept" });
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
        store.Write(new Dictionary<string, FoundPart> { ["10DE-1"] = new("some words", 5, "", [new FoundPicture(id, "A “card”\n\u202Eodd", "a.com", "", picture.Width, picture.Height, true)]) });
        var read = store.Read()["10DE-1"];
        Check("it's read as it was written, without odd characters", read is { Words: "some words", Next: 5 } && read.Pictures.Single() is { Title: "A “card” odd", Sure: true } one && one.Id == id, read.Pictures[0]);
        Check("the picture, too", store.Load(id) is { } same && same.Width == picture.Width && same.Data.SequenceEqual(picture.Data));
        Check("one that belongs to nothing is deleted", store.Load(unused) is null);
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
        foreach (string damaged in new[] { "", "{", "[]", """{"parts": 1}""", """{"parts": {"a": {"words": 5}}}""", """{"parts": {"a": {"words": "", "next": 0, "problem": "", "pictures": [{"id": "../x", "title": "", "from": "", "credit": "", "width": 1, "height": 1, "sure": true}]}}}""" })
        {
            System.IO.File.WriteAllText(Path.Combine(folder, "found.json"), damaged);
            Check($"a damaged list: {damaged}", store.Read().Values.All(p => p.Pictures.Count == 0));
        }
    }

    // ---- A search, from start to end ---------------------------------------------------------

    private static void Search(string work, Server server)
    {
        var store = new PictureStore(Path.Combine(work, "search"));
        FoundPart Find(string words, string what = "find", string name = "ASUS TUF GeForce RTX 4090", string key = "card", PictureKind kind = PictureKind.GraphicsCard, string family = "3 fans")
        {
            int code = PictureFinder.Run([store.Folder, "", what, key, kind.ToString(), name, family, words]);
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
        Check("more of them, behind the first", more.Pictures.Count == 3 && more.Pictures[0].Id == found.Pictures[0].Id && more.Next == 0, $"{more.Pictures.Count}, {more.Next}");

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
        Check("words that find nothing", Find("nothing of the kind") is { Problem.Length: > 0, Pictures: [{ From: PictureFinder.Own }], Words: "nothing of the kind" });
        Check("the wider words, when the first find nothing", Find("nothing of the kind|ASUS GeForce RTX 4090") is { Problem: "", Pictures.Count: 3, Words: "ASUS GeForce RTX 4090" });
        foreach (string trouble in new[] { "used up", "out of order", "nonsense" })
            Check($"“{trouble}”: what was there before stays", Find(trouble) is { Problem.Length: > 0, Pictures.Count: 3 }, store.Read()["card"]);
        foreach (string trouble in new[] { "used up", "out of order", "nonsense" })
            Check($"“{trouble}”: there's a problem, and the next start tries it again", Find(trouble, key: trouble) is { Problem.Length: > 0, Pictures.Count: 0 } f && f.Words == (trouble == "nonsense" ? trouble : ""), store.Read()[trouble]);
        Check("no pictures that can be used", Find("ASUS GeForce RTX 4090 in a room", key: "room") is { Problem.Length: > 0, Pictures.Count: 0 });
        Check("a photo that MiniMon knows", Find("", name: "AMD Ryzen 5 5600X", key: "cpu", kind: PictureKind.Processor, family: "AM4") is { Problem: "", Pictures: [{ From: "wikimedia.org", Credit: "Phiarc, CC BY-SA 4.0, Wikimedia Commons" }] });
        Check("only ever by https, and where it may", server.Asked.All(a => !a.Contains("http://") && !a.Contains("evil")), string.Join("; ", server.Asked));

        PictureFinder.Run([store.Folder, "", "delete"]);
        var left = store.Read();
        Check("all are deleted but the user's own", left.Count == 1 && left["card"].Pictures is [{ From: PictureFinder.Own }] && Directory.GetFiles(store.Folder, "*.pixels").Length == 1, string.Join(", ", left.Keys));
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

        Check("off from the start: all are drawn, and nothing is asked", !pictures.On && Drawn(card, memory, processor) && !pictures.IsSearching && !pictures.HasFound);
        pictures.FindNew();
        Check("off is off", !pictures.IsSearching);
        Forget();
        pictures.On = true;
        Done("turned on");
        Check("the card and the processor have a photo, the memory is drawn", PictureStore.IsId(Of(PicturePart.Gpu)) && PictureStore.IsId(Of(PicturePart.Cpu)) && Drawn(memory), $"{Of(PicturePart.Gpu)}, {Of(PicturePart.Ram)}, {Of(PicturePart.Cpu)}");
        string best = Of(PicturePart.Gpu);
        var choices = pictures.ChoicesOf(card);
        Check("it's the best one", choices.Count == 2 && choices[0].Id == best, choices.Count);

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
                pictures.Paint(g, at, shown, PictureLook.Default with { Strength = 100 }, 30, 30, 60, 80, Palette.Dark with { Cool = Color.Lime });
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
        Check("the user's words, without what doesn't belong in a search", pictures.WordsOf(card) == "nothing of the kind" && server.Asked.Last() == "search nothing of the kind", server.Asked.Last());
        Check("only the user's own is left to choose", pictures.ChoicesOf(card) is [{ From: PictureFinder.Own }] && pictures.FoundOf(card)!.Problem.Length > 0);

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

        pictures.Search(card, "");
        Check("without words, it's what MiniMon makes of the hardware", pictures.WordsOf(card) == card.Words[0] && !AppSettings.Load().PictureChoices.ContainsKey(card.Key));
        Done("searched for that");
        Check("that was asked", server.Asked[0] == $"search {card.Words[0]}" && PictureStore.IsId(Of(PicturePart.Gpu)), server.Asked[0]);
        Forget();
        using (var next = new HardwarePictures(AppSettings.Load(), [card with { Words = ["ASUS GeForce RTX 4090 OC graphics card"] }, memory, processor]))
        {
            next.FindNew();
            Check("another start, and another name for the same card: it isn't searched for again", next.On && !next.IsSearching && next.ShownOf(PicturePart.Gpu) == pictures.ShownOf(PicturePart.Gpu));
        }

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
        Check("a file that's no picture doesn't end it", helper.Ask(PictureWork.CutOrKeep, "no picture"u8.ToArray(), TimeSpan.FromSeconds(20)) is { Picture: null } && helper.Ask(PictureWork.Ready, default, TimeSpan.FromSeconds(20)).Text == "ready");
    }
}
