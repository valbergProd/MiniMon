using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using MiniMon;

namespace PictureCheck;

/// <summary>The live motherboard: where everything is on it, the lines between, what moves, and what's kept of it.</summary>
internal static partial class Checks
{
    private static readonly Drive Stick = new(0, "", "Samsung SSD 990 PRO 2TB", Drives.Nvme, false, 2_000_398_934_016, "C"), Flat = new(1, "", "CT1000MX500SSD1", Drives.Sata, false, 1_000_204_886_016, "D"),
        Disk = new(2, "", "ST4000DM004-2CV104", Drives.Sata, true, 4_000_787_030_016, "E");

    private static List<HardwarePart> BoardPc(string? board, bool builtIn, params Drive[] drives) => HardwareParts.Of(new(builtIn ? "Intel(R) UHD Graphics 770" : "NVIDIA GeForce RTX 4070", builtIn ? 0x8086u : 0x10DE, 0x2786, 0, builtIn,
        "12th Gen Intel(R) Core(TM) i7-12700", [new("Corsair", "CMK32GX4M2B3200C16", "DDR4", 2, 16384)], false) { Drives = drives.Select((d, i) => d with { Number = i }).ToArray(), MainBoard = board });

    private static void Places()
    {
        // All sizes of boards, as MiniMon draws them and in a photo, with everything that can be in them.
        ShownPicture Photo(double shape) => new("0123456789abcdef", 800, (int)(800 / shape));
        var boards = new (string? Name, string Family, ShownPicture Picture)[]
        {
            ("MSI MAG B660 TOMAHAWK WIFI DDR4", HardwareParts.Atx, default), ("MSI MAG B660 TOMAHAWK WIFI DDR4", HardwareParts.Atx, Photo(0.8)), ("ASRock B550M Pro4", HardwareParts.MicroAtx, default),
            ("ASRock B550M Pro4", HardwareParts.MicroAtx, Photo(1)), ("ASUS ROG STRIX B760-I GAMING WIFI", HardwareParts.MiniItx, default), ("ASUS ROG STRIX B760-I GAMING WIFI", HardwareParts.MiniItx, Photo(1)), (null, HardwareParts.Atx, default),
        };
        Drive[][] sets = [[], [Stick], [Flat], [Disk], [Stick, Stick], [Stick, Disk], [Stick, Stick, Flat], [Stick, Stick, Stick, Stick], [Stick, Stick, Flat, Disk], [Disk, Disk, Disk, Disk]];
        int plans = 0;
        var crossed = new List<string>();
        foreach (var (name, family, photo) in boards)
            foreach (var drives in sets)
                foreach (bool builtIn in new[] { false, true })
                    foreach (var has in new BoardHas[] { new(false, false, 0), new(true, true, 3), new(true, false, BoardHas.MostFans) })
                    {
                        plans++;
                        var parts = BoardPc(name, builtIn, drives);
                        var board = parts.Find(p => p.Part == PicturePart.Board) ?? HardwareParts.AnyBoard;
                        var picture = photo.Width > 0 ? photo : new ShownPicture(Drawings.IdOf(board), Drawings.SizeOf(board).Width, Drawings.SizeOf(board).Height);
                        string what = $"{family}{(photo.Width > 0 ? " photo" : "")}, {drives.Length} drives ({string.Join(' ', drives.Select(d => d.Product[..2]))}){(builtIn ? ", graphics built in" : "")}, {has}";
                        Check($"{what}: it's a board of its size", board.Family == family, board.Family);
                        var plan = BoardPlan.Of(picture, family, parts, has, BoardLook.Default);
                        Check($"{what}: all that's there has a place", plan.Places.Count == 4 + drives.Length + (has.Chipset ? 1 : 0) + (has.Power ? 1 : 0) + (has.Fans > 0 ? 1 : 0), string.Join(' ', plan.Places.Keys));
                        var areas = plan.Places.ToDictionary(p => p.Key, p => p.Value.Area);
                        Check($"{what}: all of it can be seen", areas.Values.All(plan.Canvas.Contains), plan.Canvas);
                        var over = (from a in areas from b in areas where a.Key < b.Key && a.Value.IntersectsWith(b.Value) select $"{a.Key} and {b.Key}").ToList();
                        Check($"{what}: nothing is on top of anything else", over.Count == 0, string.Join(", ", over));

                        // The texts, about as large as they are.
                        var texts = areas.Keys.Where(s => s is not (BoardSpot.Network or BoardSpot.Fans)).Select(s => (s, new Size(s is BoardSpot.Cpu or BoardSpot.Gpu ? 190 : 250, 46), s is BoardSpot.Chipset or BoardSpot.Power || s == BoardSpot.Gpu && builtIn)).ToList();
                        var pills = BoardMap.Pills(areas, plan.Canvas, texts);
                        Check($"{what}: the texts can be seen", pills.Values.All(plan.Canvas.Contains));
                        over = (from a in pills from b in pills where a.Key < b.Key && a.Value.IntersectsWith(b.Value) select $"{a.Key} and {b.Key}").ToList();
                        Check($"{what}: no text is on another", over.Count == 0, string.Join(", ", over));

                        var wires = BoardPlan.Wires(plan.Height, areas, pills);
                        var ends = wires.Select(w => (w.From, w.To)).ToList();
                        Check($"{what}: the processor has the memory, and each drive a line", ends.Count(e => e == (BoardSpot.Cpu, BoardSpot.Ram)) == 2
                            && Enumerable.Range(0, drives.Length).All(i => ends.Count(e => e.To == BoardSpot.Drive1 + i && e.From is BoardSpot.Cpu or BoardSpot.Chipset) == 1), string.Join(", ", ends));
                        Check($"{what}: so have the card, and the chipset", ends.Contains((BoardSpot.Cpu, BoardSpot.Gpu)) && ends.Contains((BoardSpot.Cpu, BoardSpot.Chipset)) == has.Chipset && ends.Contains((BoardSpot.Power, BoardSpot.Cpu)) == has.Power, string.Join(", ", ends));
                        foreach (var wire in wires)
                        {
                            Rectangle Of(BoardSpot s) => s is BoardSpot.Chipset or BoardSpot.Power ? pills[s] : areas[s];
                            static bool IsAt(Rectangle r, Point p) => p.X >= r.Left && p.X <= r.Right && p.Y >= r.Top && p.Y <= r.Bottom && (p.X == r.Left || p.X == r.Right || p.Y == r.Top || p.Y == r.Bottom);
                            Check($"{what}: the line from {wire.From} to {wire.To} goes from one's edge to the other's, straight", IsAt(Of(wire.From), wire.Points[0]) && IsAt(Of(wire.To), wire.Points[^1])
                                && wire.Points.Zip(wire.Points.Skip(1)).All(l => (l.First.X == l.Second.X) != (l.First.Y == l.Second.Y)) && wire.Points.All(plan.Canvas.Contains), string.Join(' ', wire.Points));
                            crossed.AddRange(areas.Where(o => o.Key != wire.From && o.Key != wire.To && o.Key is not (BoardSpot.Chipset or BoardSpot.Power) && wire.Points.Zip(wire.Points.Skip(1)).Any(l =>
                                o.Value.IntersectsWith(Rectangle.FromLTRB(Math.Min(l.First.X, l.Second.X), Math.Min(l.First.Y, l.Second.Y), Math.Max(l.First.X, l.Second.X) + 1, Math.Max(l.First.Y, l.Second.Y) + 1))))
                                .Select(o => $"{family}{(photo.Width > 0 ? " photo" : "")}: {wire.From} to {wire.To} behind {o.Key}"));
                        }
                    }
        Check($"of {plans} boards, hardly any has a line behind something else", crossed.Count <= plans / 10,
            $"{crossed.Count}: {string.Join(", ", crossed.GroupBy(c => c).OrderByDescending(c => c.Count()).Take(12).Select(c => $"{c.Count()} x {c.Key}"))}");

        // What isn't shown, and what the user has put somewhere else.
        var pc = BoardPc("MSI MAG B660 TOMAHAWK WIFI DDR4", false, Stick, Stick);
        var some = BoardLook.Default.With(BoardSpot.Gpu, false).With(BoardSpot.Network, false);
        var own = BoardPlan.Of(Photo(0.8), HardwareParts.Atx, pc, new(true, true, 2), some, s => s == BoardSpot.Cpu ? new(100, 120, 90, 80) : s == BoardSpot.Ram ? new(4000, -4000, 5000, 1) : null);
        Check("what's hidden isn't there", !own.Places.ContainsKey(BoardSpot.Gpu) && !own.Places.ContainsKey(BoardSpot.Network) && own.Places.ContainsKey(BoardSpot.Drive2));
        Check("the user's own place is used", own.Places[BoardSpot.Cpu] == new BoardPlace(100, 120, 90, 80), own.Places[BoardSpot.Cpu]);
        Check("one that's far away is brought near", own.Canvas is { Width: < 2100, Height: < 1900 } && own.Canvas.Contains(own.Places[BoardSpot.Ram].Area), $"{own.Places[BoardSpot.Ram]}, {own.Canvas}");
        Check("its picture has all of that in it", own.Shown.Width == own.Canvas.Width && own.Shown.Height == own.Canvas.Height);
        Check("a look at it doesn't change with what's in it", (own with { View = new(-1, -2, 3, 4) }).Canvas == new Rectangle(-1, -2, 3, 4));
        Check("two parts on top of each other have no line", BoardPlan.Route(new(0, 0, 100, 100), new(50, 50, 100, 100), [], [], [], 1000) is null);
        // As close as can be, and in every direction.
        foreach (var to in new Rectangle[] { new(100, 0, 100, 100), new(0, 100, 100, 100), new(-100, 0, 100, 100), new(0, -100, 100, 100), new(300, 40, 60, 60), new(-300, 40, 60, 60), new(300, 300, 60, 60), new(-300, -300, 60, 60), new(20, 500, 30, 30) })
            Check($"a line to {to}, if there's room for one", BoardPlan.Route(new(0, 0, 100, 100), to, [], [], [], 1000) is { Length: 2 or 3 } way ? way[0] != way[^1] : to.X is 100 or -100 || to.Y is 100 or -100, to);
    }

    private static void Kept()
    {
        foreach (var place in new BoardPlace[] { new(0, 0, 24, 24), new(-212, 150, 200, 150), new(1034, 8, 190, 1200) })
            Check("a place is read as it was written", BoardPlace.Parse(place.Save()) == place, place.Save());
        Check("nothing odd is read as one", new[] { "", "1|2|3", "1|2|3|4", "a|b|c|d", "1|2|99999|50", "1|2|50|50|50", "1.5|2|50|50" }.All(t => BoardPlace.Parse(t) is null));
        var look = new BoardLook(true, false, 80, 0).With(BoardSpot.Fans, false).With(BoardSpot.Drive2, false);
        Check("a look, too", BoardLook.Parse(look.Save()) == look && look.Save() == "True|False|80|Drive2,Fans" && BoardLook.Parse(BoardLook.Default.Save()) == BoardLook.Default, look.Save());
        Check("shown again, it's as before", look.With(BoardSpot.Fans, true).With(BoardSpot.Drive2, true) == look with { Hidden = 0 });
        Check("odd ones are the default, as far as they are", BoardLook.Parse("") == BoardLook.Default && BoardLook.Parse("True|x|999|Nothing,3,Cpu") == new BoardLook(true, true, 100, 1), BoardLook.Parse("True|x|999|Nothing,3,Cpu"));
        var seen = new BoardSeen(true, false, ["CPU Fan", "System Fan #1"]);
        Check("what the sensors told, too", BoardSeen.Parse(seen.Save()) == seen && BoardSeen.Parse("") == BoardSeen.Nothing && BoardSeen.Parse(BoardSeen.Nothing.Save()) == BoardSeen.Nothing, seen.Save());
        Check("another fan is another", seen != seen with { Fans = ["CPU Fan"] });

        // In the settings: a name with anything in it, one that isn't shown, and places in two pictures.
        if (Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft")))
            Console.WriteLine("  Skipped: it would change your settings. tools\\run-tests.ps1 gives it some of its own.");
        else
        {
            var settings = new AppSettings { BoardSeen = seen };
            settings.Look.Board = look;
            (settings.FanNames["System Fan #1"], settings.FanNames["CPU Fan"]) = ("Front = \"left\" | #2 ø", "");
            (settings.BoardPlaces["0123456789abcdef.Cpu"], settings.BoardPlaces["Mini-ITX.Drive1"]) = (new(-20, 30, 240, 250), new(1010, 60, 150, 106));
            settings.Save();
            var read = AppSettings.Load();
            Check("the settings are read as they were saved", read.BoardSeen == seen && read.Look.Board == look && read.FanNames.OrderBy(f => f.Key).SequenceEqual(settings.FanNames.OrderBy(f => f.Key))
                && read.BoardPlaces.OrderBy(p => p.Key).SequenceEqual(settings.BoardPlaces.OrderBy(p => p.Key)), string.Join(", ", read.FanNames.Select(f => $"{f}").Concat(read.BoardPlaces.Select(p => $"{p}"))));
            new AppSettings().Save();
            Check("without any of it, nothing is written", AppSettings.Load() is { BoardPlaces.Count: 0, FanNames.Count: 0 } none && none.BoardSeen == BoardSeen.Nothing);
        }

        // What a new MiniMon shows is another thing than what settings are without a word about it: whoever had MiniMon keeps what they show.
        var fresh = new AppSettings();
        Check("settings are as they always were until that's asked for", fresh is { Hidden: Reading.None, Nerdy: Reading.None, ShowPeaks: true, ShowStatus: false, IsNew: false });
        fresh.ShowAsStandard();
        Check("a new MiniMon shows what its design was made for", fresh is { Hidden: (Reading.GpuMemory | Reading.RamTemp | Reading.RamMemory), Nerdy: (Reading.NetDown | Reading.NetUp), ShowPeaks: false, ShowStatus: true });

        // As they stand in Libre Hardware Monitor.
        foreach (string name in new[] { "PCH", "Chipset", "PCH Core", "PCH CPU", "PCH Chip", "Southbridge", "Chipset 1" })
            Check($"{name} is the chipset", BoardSensors.IsChipset(name) && !BoardSensors.IsPower(name));
        foreach (string name in new[] { "VRM MOS", "VRM", "MOS", "VRM Heatsink", "MOSFET", "VRM MOS #1" })
            Check($"{name} is the power stage", BoardSensors.IsPower(name) && !BoardSensors.IsChipset(name));
        foreach (string name in new[] { "CPU", "CPU Core", "System", "CPU Socket", "PCIe x1", "M2 #1", "Temperature #1", "PCH Chip CPU Max", "Water Out", "T Sensor" })
            Check($"{name} is neither", !BoardSensors.IsPower(name) && !BoardSensors.IsChipset(name));
        foreach (var (fan, name) in new[] { ("CPU Fan", "CPU fan"), ("System Fan #2", "Case fan 2"), ("Chassis Fan #1", "Case fan 1"), ("Pump Fan #1", "Pump 1"), ("Pump Fan", "Pump"), ("Chipset Fan", "Chipset fan"), ("Fan #3", "Fan 3"), ("EZ-Connect Fan", "EZ-Connect fan"), ("AIO Pump", "AIO Pump"), ("CPU Optional Fan", "CPU Optional fan"), ("GPU Fan", "GPU fan"), ("", "Fan") })
            Check($"\"{fan}\" is called \"{name}\"", BoardSensors.NameOf(fan) == name, BoardSensors.NameOf(fan));

        // Which photos can be one.
        static Pixels Board(int width, int height, double full) => new(width, height, Enumerable.Range(0, width * height).Select(i => i < width * height * full ? unchecked((int)0xFF405060) : 0).ToArray());
        Check("a photo from above", BoardPlan.IsFromAbove(Board(80, 100, 1)) && BoardPlan.IsFromAbove(Board(100, 100, 0.95)));
        Check("one from the side, or with its box", !BoardPlan.IsFromAbove(Board(80, 100, 0.8)) && !BoardPlan.IsFromAbove(Board(140, 100, 1)) && !BoardPlan.IsFromAbove(Board(50, 100, 1)));
        Check("MiniMon's own are from above", new[] { HardwareParts.Atx, HardwareParts.MicroAtx, HardwareParts.MiniItx }.All(f => BoardPlan.IsFromAbove(Drawings.Draw(HardwareParts.AnyBoard with { Family = f }))));
    }

    private static void Moving()
    {
        double[] busy = [0, 0.001, 0.01, 0.05, 0.2, 0.5, 0.99, 1, 7];
        Check("the busier, the faster", busy.Select(BoardMotion.SpeedOf).Zip(busy.Skip(1).Select(BoardMotion.SpeedOf)).All(s => s.First <= s.Second) && BoardMotion.SpeedOf(0) == 0 && BoardMotion.SpeedOf(1) == BoardMotion.SpeedOf(7));
        Check("a faster fan turns faster, and none so fast that it seems to go backwards", BoardMotion.TurnsOf(0) == 0 && BoardMotion.TurnsOf(800) < BoardMotion.TurnsOf(1500) && BoardMotion.TurnsOf(1500) < BoardMotion.TurnsOf(4000)
            && BoardMotion.TurnsOf(20_000) * BoardMotion.BladesOfAFan / 30 < 0.5);

        var size = new Size(200, 120);
        BoardMotion.Run Line(string key) => new(key, [new(10, 20), new(150, 20), new(150, 100)], Color.Lime, 3, 30);
        BoardMotion.Wheel Fan() => new("fan", new(50, 80), 20, Color.SkyBlue);
        const int Under = unchecked((int)0xFF101010);
        (int[] Pixels, List<Rectangle> Touched) Drawn(BoardMotion motion)
        {
            var (pixels, touched) = (Enumerable.Repeat(Under, size.Width * size.Height).ToArray(), new List<Rectangle>());
            motion.Draw(pixels, size, Point.Empty, touched);
            return (pixels, touched);
        }
        var motion = new BoardMotion();
        motion.Set([Line("a")], [Fan()], 1);
        Check("with nothing to do there are no dots, and nothing moves", !motion.IsMoving && Drawn(motion).Touched.Count == 1);
        motion.Aim("a", 100);
        motion.Aim("fan", 1);
        Check("then it begins", motion.IsMoving);
        for (int i = 0; i < 60; i++)
            motion.Step(0.05);
        var (now, areas) = Drawn(motion);
        bool Changed(int[] pixels, int x, int y) => pixels[y * size.Width + x] != Under;
        var outside = from y in Enumerable.Range(0, size.Height) from x in Enumerable.Range(0, size.Width) where Changed(now, x, y) && !areas.Any(r => r.Contains(x, y)) select new Point(x, y);
        Check("it says where it has drawn", !outside.Any() && areas.All(new Rectangle(Point.Empty, size).Contains), string.Join(' ', outside.Take(3)));
        Check("dots on the line, and only there", areas.Count is >= 6 and <= 9 && Enumerable.Range(0, size.Width).Any(x => Changed(now, x, 20)) && !Enumerable.Range(0, size.Width).Any(x => Changed(now, x, 40) && x is < 140 or > 160), areas.Count);
        motion.Step(0.1); // 10 further
        Check("they go on", !Drawn(motion).Pixels.SequenceEqual(now));
        for (int i = 0; i < 2; i++)
            motion.Step(0.1); // and to where the next one was: they're 30 apart
        motion.Set([Line("a")], [], 1);
        var again = Drawn(motion);
        motion.Set([Line("a")], [], 1);
        Check("drawn again, they go on from where they were", Drawn(motion).Pixels.SequenceEqual(again.Pixels));
        motion.Set([Line("a")], [], 1, [new RectangleF(60, 0, 200, 50)]);
        var behind = Drawn(motion).Pixels;
        Check("none where the line goes behind something", !(from y in Enumerable.Range(0, 45) from x in Enumerable.Range(66, 130) select Changed(behind, x, y)).Any(c => c) && Enumerable.Range(10, 40).Any(x => Changed(behind, x, 20)));
        motion.Aim("a", 0);
        for (int i = 0; i < 200; i++)
            motion.Step(0.05);
        Check("they stop again", !motion.IsMoving && Drawn(motion).Touched.Count == 0);

        // The window: what a step shows is what drawing all of it would.
        using var window = new Form { ClientSize = size };
        using var surface = new LayeredSurface();
        int at = 10;
        surface.Moving = (pixels, whole, touched) =>
        {
            var its = new Rectangle(at, 30, 25, 25);
            touched.Add(its);
            for (int y = its.Top; y < its.Bottom; y++)
                Array.Fill(pixels, unchecked((int)0xFFFF0000), y * whole.Width + its.Left, its.Width);
        };
        T Its<T>(string field) => (T)typeof(LayeredSurface).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(surface)!;
        int[] OnScreen()
        {
            var bits = new int[size.Width * size.Height];
            Marshal.Copy(Its<IntPtr>("_bits"), bits, 0, bits.Length);
            return bits;
        }
        void Show() => surface.Show(window.Handle, size, new Rectangle(Point.Empty, size), Color.Navy, 0.5, 0, (1, g => g.FillRectangle(Brushes.White, 100, 40, 20, 20)));
        Show();
        var first = OnScreen();
        foreach (int to in new[] { 14, 30, 90, 105, 175, 10 })
        {
            at = to;
            surface.Move(window.Handle);
            var stepped = OnScreen();
            Show();
            Check($"the same after a step to {to} as if it were all drawn again", stepped.SequenceEqual(OnScreen()) && stepped.SequenceEqual(Its<int[]>("_shown")));
        }
        Check("and back where it was, all is as at first", OnScreen().SequenceEqual(first));
        surface.Moving = null;
        Show();
        Check("without it, there's nothing of it left", !OnScreen().Contains(unchecked((int)0xFFFF0000)));
    }

    /// <summary>The whole of it, drawn.</summary>
    private static void LiveBoard()
    {
        foreach (string? name in new[] { "MSI MAG B660 TOMAHAWK WIFI DDR4", "ASRock B550M Pro4", "ASUS ROG STRIX B760-I GAMING WIFI", null })
        {
            var parts = BoardPc(name, false, Stick, Flat);
            using var pictures = new HardwarePictures(new AppSettings { PicturesOn = false }, parts);
            var (picture, family) = pictures.BoardFromAbove;
            var look = BoardLook.Default with { Live = true, Moves = false };
            var plan = BoardPlan.Of(picture, family, parts, new(true, true, 3), look);
            SpotNow Spot(BoardSpot spot, int temp, string text) => new(spot, BoardPlan.PartOf(spot) is PicturePart part and not PicturePart.Ram ? pictures.ShownOf(part) : default, new Level(temp, 50), Color.Orange, text);
            var now = new BoardNow(plan, look, PictureLook.Default, TextStyle.Default, Palette.Dark, 60, 80,
                [Spot(BoardSpot.Cpu, 60, "60°C   40%"), Spot(BoardSpot.Ram, 40, "12.3 GB free"), Spot(BoardSpot.Gpu, 70, "70°C   99%"), Spot(BoardSpot.Drive1, 50, "50°C"), Spot(BoardSpot.Drive2, 30, "30°C"), Spot(BoardSpot.Chipset, 55, "Chipset 55°C"), Spot(BoardSpot.Power, 50, "Power stage 50°C")],
                "0101", [new("CPU Fan", "CPU fan", "1,120 rpm"), new("System Fan #1", "Case fan 1", "840 rpm"), new("GPU Fan", "GPU fan", "30%")], "1.2 MB/s", "12 KB/s", Color.SkyBlue, 9);
            using var map = new BoardMap();
            var canvas = plan.Canvas;
            int[] Draw(BoardNow what, int width)
            {
                using var bitmap = new Bitmap(width, width * canvas.Height / canvas.Width, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(bitmap))
                    map.Paint(g, new Rectangle(Point.Empty, bitmap.Size), what, pictures, pictures.Source, hurried: false);
                var (pixels, bits) = (new int[bitmap.Width * bitmap.Height], bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, bitmap.PixelFormat));
                Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
                bitmap.UnlockBits(bits);
                return pixels;
            }
            var drawn = Draw(now, 700);
            Check($"{family}: there's something to see", drawn.Count(p => p >>> 24 > 128) > drawn.Length * 0.4);
            float zoom = 700f / canvas.Width;
            Point At(Point p) => new((int)((p.X - canvas.X) * zoom), (int)((p.Y - canvas.Y) * zoom));
            foreach (var (spot, place) in plan.Places)
                Check($"{family}: the mouse finds {spot}", map.SpotAt(At(place.Middle)) == spot, map.SpotAt(At(place.Middle)));
            Check($"{family}: and nothing beside it", map.SpotAt(new(-5, 10)) is null && map.SpotAt(new(100_000, 10)) is null);
            Check($"{family}: drawn again it's the same", Draw(now, 700).SequenceEqual(drawn));
            Check($"{family}: another temperature is seen", !Draw(now with { Spots = now.Spots.Select(s => s.Spot == BoardSpot.Cpu ? s with { Color = Color.Red } : s).ToArray() }, 700).SequenceEqual(drawn));
            Check($"{family}: a darker board is", Draw(now with { Look = look with { Light = 20 } }, 700) is var dark && dark.Sum(p => (long)(p >> 8 & 255)) < drawn.Sum(p => (long)(p >> 8 & 255)));
            Check($"{family}: what's moving isn't drawn with it", !Draw(now with { Look = look with { Moves = true } }, 700).SequenceEqual(drawn));
            foreach (int width in new[] { 60, 200, 1600 })
                Check($"{family}: also {width} wide", Draw(now, width).Any(p => p != 0));
            map.Forget();
            Check($"{family}: gone, there's nothing for the mouse", map.SpotAt(At(plan.Places[BoardSpot.Cpu].Middle)) is null && !map.Motion.IsMoving);
        }
    }
}
