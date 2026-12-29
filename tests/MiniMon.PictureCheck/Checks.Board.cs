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

        // Larger and smaller: the parts, and what's written.
        var usual = BoardPlan.Of(Photo(0.8), HardwareParts.Atx, pc, new(true, true, 2), BoardLook.Default);
        foreach (var (larger, text) in new[] { (150, 100), (60, 100), (100, 200), (130, 170), (300, 100), (100, 300), (300, 300), (50, 50) })
        {
            var look = BoardLook.Default with { Parts = larger, Text = text };
            var plan = BoardPlan.Of(Photo(0.8), HardwareParts.Atx, pc, new(true, true, 2), look);
            string what = $"parts at {larger}%, text at {text}%";
            static bool About(double a, double b) => Math.Abs(a - b) <= 1;
            Check($"{what}: all of it is there, and can be seen", plan.Places.Keys.Order().SequenceEqual(usual.Places.Keys.Order()) && plan.Places.Values.All(p => plan.Canvas.Contains(p.Area)), plan.Canvas);
            foreach (var spot in new[] { BoardSpot.Cpu, BoardSpot.Ram, BoardSpot.Gpu })
            {
                var (was, now) = (usual.Places[spot], plan.Places[spot]);
                Check($"{what}: {spot} is that much larger, where it was", About(now.Width, was.Width * larger / 100.0) && About(now.Height, was.Height * larger / 100.0)
                    && About(now.X + now.Width / 2.0, was.X + was.Width / 2.0) && About(now.Y + now.Height / 2.0, was.Y + was.Height / 2.0), $"{was} -> {now}");
            }
            Check($"{what}: the texts of the board's own temperatures are where they were", plan.Places[BoardSpot.Chipset] == usual.Places[BoardSpot.Chipset] && plan.Places[BoardSpot.Power] == usual.Places[BoardSpot.Power]);
            // Larger texts are just that: nothing else is larger for them, and nothing moves.
            Check($"{what}: the network is where it was", plan.Places[BoardSpot.Network] == usual.Places[BoardSpot.Network], plan.Places[BoardSpot.Network]);
            var parts = BoardPlan.Of(Photo(0.8), HardwareParts.Atx, pc, new(true, true, 2), look with { Text = 100 });
            Check($"{what}: the texts change nothing but themselves", plan.Places.All(p => parts.Places[p.Key] == p.Value) && plan.Places.Count == parts.Places.Count && (text > 100 || plan.Key == parts.Key));
            // Beside the board there's room for them, so they can be read whole: that's all that's larger.
            Check($"{what}: larger texts beside the board have room there", plan.Canvas.Contains(parts.Canvas) && (text > 100 ? plan.Canvas.Width > parts.Canvas.Width && plan.Canvas.Left <= parts.Canvas.Left && plan.Key != parts.Key : plan.Canvas == parts.Canvas)
                && plan.Canvas.Width - parts.Canvas.Width < 520 * Math.Max(0, text - 100) / 100 + 1, $"{plan.Canvas}, {parts.Canvas}");
            // A place of the user's own is kept as it is by itself, and seen as large as all the others.
            var seen = new BoardPlace(100, 120, 180, 150);
            foreach (var spot in new[] { BoardSpot.Cpu, BoardSpot.Drive1, BoardSpot.Network, BoardSpot.Fans, BoardSpot.Chipset })
            {
                var kept = BoardPlan.Unsized(spot, seen, look);
                var again = BoardPlan.Sized(spot, kept, look);
                Check($"{what}: where {spot} is put is where it's seen", Math.Abs(again.X - seen.X) <= 2 && Math.Abs(again.Y - seen.Y) <= 2 && Math.Abs(again.Width - seen.Width) <= 2 && Math.Abs(again.Height - seen.Height) <= 2, $"{kept} -> {again}");
            }
            var moved = new BoardPlace(80, 710, 600, 280);
            var its = BoardPlan.Of(Photo(0.8), HardwareParts.Atx, pc, new(true, true, 2), look, s => s switch { BoardSpot.Cpu => seen, BoardSpot.Gpu => moved, _ => null });
            var card = its.Places[BoardSpot.Gpu];
            Check($"{what}: a moved card scales around its own center, even beyond the board", card.Middle == moved.Middle && About(card.Width, moved.Width * larger / 100.0)
                && About(card.Height, moved.Height * larger / 100.0) && its.Canvas.Contains(card.Area), card);
            Check($"{what}: the user's own place is that much larger, too", its.Places[BoardSpot.Cpu] == BoardPlan.Sized(BoardSpot.Cpu, seen, look) && About(its.Places[BoardSpot.Cpu].Width, seen.Width * larger / 100.0), its.Places[BoardSpot.Cpu]);
        }
        // One text that's larger than the others has that room, too; one on the board needs none.
        var net = BoardPlan.Of(Photo(0.8), HardwareParts.Atx, pc, new(true, true, 2), BoardLook.Default, texts: s => s == BoardSpot.Network ? 2 : 1);
        var cpuText = BoardPlan.Of(Photo(0.8), HardwareParts.Atx, pc, new(true, true, 2), BoardLook.Default, texts: s => s == BoardSpot.Cpu ? 3 : 0.5f);
        Check("a larger text of the network's has room at its side", net.Canvas.Left < usual.Canvas.Left - 100 && net.Canvas.Right == usual.Canvas.Right && net.Canvas.Height == usual.Canvas.Height, $"{net.Canvas}, {usual.Canvas}");
        Check("a text on the board needs none, and a smaller one no less", cpuText.Canvas == usual.Canvas, $"{cpuText.Canvas}, {usual.Canvas}");
        Check("as it comes, nothing is larger", BoardPlan.Sized(BoardSpot.Cpu, new(100, 120, 90, 80), BoardLook.Default) == new BoardPlace(100, 120, 90, 80));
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
        var sized = look with { Text = 150, Parts = 120, Shakes = true };
        Check("how large it is and that it shakes, too", BoardLook.Parse(sized.Save()) == sized && sized.Save() == "True|False|80|Drive2,Fans|150|120|True", sized.Save());
        Check("and that the board's own picture isn't there", BoardLook.Parse((sized with { Photo = false }).Save()) == sized with { Photo = false } && (look with { Photo = false }).Save() == "True|False|80|Drive2,Fans|100|100|False|False"
            && BoardLook.Parse(sized.Save()).Photo && BoardLook.Parse("True|False|80|").Photo, (look with { Photo = false }).Save());
        // How a text looks: its own way, and where it says nothing, as all of them.
        var text = new BoardText("Consolas", true, null, 140, Color.FromArgb(255, 0x12, 0x34, 0x56), 3, null, 0, Color.FromArgb(255, 1, 2, 3));
        Check("a text's look is read as it was written", BoardText.Parse(text.Save()) == text && BoardText.Parse(BoardText.Default.Save()) == BoardText.Default && text.Save() == "Consolas|True||140|#123456|3||0|#010203", text.Save());
        Check("an odd one is as far as it goes", BoardText.Parse("") == BoardText.Default && BoardText.Parse("|x|True|9999|red?|99|#FFFFFF|-4|") is { Font: null, Bold: null, Italic: true, Size: BoardText.MaxSize, Color: null, Outline: BoardText.MaxOutline, Back: 0 } odd
            && odd.OutlineColor == Color.FromArgb(255, 255, 255, 255), BoardText.Parse("|x|True|9999|red?|99|#FFFFFF|-4|"));
        var all = BoardText.Default with { Font = "Arial", Outline = 2, Back = 40 };
        var texts = BoardTexts.None.With(null, all).With(BoardSpot.Gpu, text);
        Check("one text has what's its own, and the rest as all of them", texts.Of(BoardSpot.Gpu) is { Font: "Consolas", Bold: true, Size: 140, Outline: 3, Back: 0 } && texts.Of(BoardSpot.Cpu) == all && texts.OwnOf(BoardSpot.Cpu) == BoardText.Default
            && BoardTexts.None.Of(BoardSpot.Cpu) == BoardText.Default, texts);
        Check("the same looks are the same", texts == BoardTexts.None.With(BoardSpot.Gpu, text).With(null, all) && texts != BoardTexts.None && texts.With(null, BoardText.Default).With(BoardSpot.Gpu, BoardText.Default) == BoardTexts.None
            && texts.GetHashCode() == BoardTexts.None.With(BoardSpot.Gpu, text).With(null, all).GetHashCode());
        var back = texts.Save().Aggregate(BoardTexts.None, (t, line) => t.With(line.Key, line.Value));
        Check("they're read as they were written", back == texts && texts.Save().Select(t => t.Key).SequenceEqual(["All", "Gpu"]) && BoardTexts.None.With("Nothing", text.Save()) == BoardTexts.None
            && BoardTexts.None.With("3", text.Save()) == BoardTexts.None && !BoardTexts.None.Save().Any(), string.Join(" ", texts.Save()));
        var whole = new Look { BoardTexts = texts, Board = look with { Photo = false } };
        var kept = new Look();
        foreach (string line in whole.Save())
            if (line.Split('=', 2) is { Length: 2 } pair)
                kept.Load(pair[0], pair[1]);
        Check("and with the rest of the look", kept.BoardTexts == texts && kept.Board == whole.Board && whole.Save().Count(l => l.StartsWith("Look.BoardText.")) == 2, string.Join(" ", whole.Save().Where(l => l.Contains("Board"))));
        kept.Reset();
        Check("a look set back has none of it", kept.BoardTexts == BoardTexts.None && kept.Board == BoardLook.Default && !new Look().Save().Any(l => l.Contains("BoardText")));
        // The frame around the window goes with the background of a live motherboard, and only with that.
        var framed = new Look { BorderWidth = 1 };
        Check("a window with a background has its frame", Chrome.FrameStrength(framed, true, true, 1) == 1 && Chrome.FrameStrength(framed, true, true, 0.8) == 1 && Chrome.FrameStrength(framed, true, false, 0.01) == 1
            && Chrome.FrameStrength(new Look(), true, true, 1) == 0);
        Check("it fades with the last of a live motherboard's background", Chrome.FrameStrength(framed, true, true, 0.1) is > 0.3 and < 0.5 && Chrome.FrameStrength(framed, true, true, 0.01) is > 0 and < 0.05
            && Chrome.FrameStrength(framed, false, true, 0.01) == 1, Chrome.FrameStrength(framed, true, true, 0.01));
        framed.BackgroundHidden = true;
        Check("a live motherboard without a background has none, and another window still has", Chrome.FrameStrength(framed, true, true, 0) == 0 && Chrome.FrameStrength(framed, true, false, 0) == 1 && Chrome.FrameStrength(framed, false, true, 0) == 1);
        Check("a size that can't be is the nearest that can", BoardLook.Parse("True|True|62||9|9999|x") == BoardLook.Default with { Live = true, Text = BoardLook.MinSize, Parts = BoardLook.MaxSize }, BoardLook.Parse("True|True|62||9|9999|x"));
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
            settings.Look.Board = sized;
            (settings.FanNames["System Fan #1"], settings.FanNames["CPU Fan"]) = ("Front = \"left\" | #2 ø", "");
            (settings.BoardPlaces["0123456789abcdef.Cpu"], settings.BoardPlaces["Mini-ITX.Drive1"]) = (new(-20, 30, 240, 250), new(1010, 60, 150, 106));
            settings.Save();
            var read = AppSettings.Load();
            Check("the settings are read as they were saved", read.BoardSeen == seen && read.Look.Board == sized && read.FanNames.OrderBy(f => f.Key).SequenceEqual(settings.FanNames.OrderBy(f => f.Key))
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

        // A part that shakes: its picture is drawn over the board, a little beside its place each time, but behind its text.
        const int Red = unchecked((int)0xFFFF0000), Blue = unchecked((int)0xFF0000FF), Gray = unchecked((int)0xFF808080), Black = unchecked((int)0xFF000000);
        int Pixel(int[] pixels, int x, int y) => pixels[y * size.Width + x];
        var shaker = new BoardMotion.Shaker("Gpu", new Rectangle(60, 40, 40, 30), Enumerable.Repeat(Red, 40 * 30).ToArray());
        motion.Set([], [], 1, null, null, [shaker], [new Rectangle(70, 50, 10, 10)]);
        Check("a part that shakes moves by that alone", motion.IsMoving && motion.IsShaking);
        var (places, whole, told, behindText) = (new HashSet<Point>(), true, true, true);
        for (int i = 0; i < 40; i++)
        {
            motion.Step(0.03);
            var (pixels, touched) = Drawn(motion);
            var red = (from y in Enumerable.Range(0, size.Height) from x in Enumerable.Range(0, size.Width) where Pixel(pixels, x, y) == Red select new Point(x, y)).ToList();
            var box = Rectangle.FromLTRB(red.Min(r => r.X), red.Min(r => r.Y), red.Max(r => r.X) + 1, red.Max(r => r.Y) + 1);
            places.Add(box.Location);
            whole &= box.Size == new Size(40, 30) && Math.Abs(box.X - 60) <= 7 && Math.Abs(box.Y - 40) <= 7;
            told &= touched.Count == 1 && touched[0] == box;
            behindText &= Pixel(pixels, 72, 52) == Under && Pixel(pixels, 79, 59) == Under && red.Count == 40 * 30 - 10 * 10;
        }
        Check("it's beside its place, here and there, but never far", places.Count > 8 && whole, places.Count);
        Check("it says where it is each time", told);
        Check("its text stays in front of it", behindText);

        // A fan in a card's picture: what's inside its circle turns. Here the piece is blue on the left where the picture has its color,
        // gray where it hasn't, and black on the right.
        int[] Piece(int left) => Enumerable.Range(0, 40 * 40).Select(i => i % 40 < 20 ? left : Black).ToArray();
        var rotor = new BoardMotion.Rotor("card fan 0", "card fans", "Gpu", new PointF(120, 80), 15, new Rectangle(100, 60, 40, 40), Piece(Blue), Piece(Gray), 80);
        motion.Set([], [], 1, null, [rotor]);
        Check("neither shakes any more, and a card's fans stand until they're told to turn", !motion.IsShaking && !motion.IsMoving);
        var standing = Drawn(motion).Pixels;
        Check("standing, it's the picture as it is: its color up to where that ends", Pixel(standing, 112, 86) == Blue && Pixel(standing, 112, 72) == Gray && Pixel(standing, 128, 80) == Black
            && Pixel(standing, 101, 61) == Under && Pixel(standing, 139, 99) == Under, $"{Pixel(standing, 112, 86):X8} {Pixel(standing, 112, 72):X8} {Pixel(standing, 128, 80):X8}");
        motion.Aim("card fans", 0.3f);
        Check("then they turn", motion.IsMoving);
        for (int i = 0; i < 7; i++)
            motion.Step(0.05);
        var turned = Drawn(motion);
        bool IsNear(int x, int y) => (x + 0.5 - 120) * (x + 0.5 - 120) + (y + 0.5 - 80) * (y + 0.5 - 80) <= 16.5 * 16.5;
        var beside = from y in Enumerable.Range(0, size.Height) from x in Enumerable.Range(0, size.Width) where !IsNear(x, y) && Pixel(turned.Pixels, x, y) != Under select new Point(x, y);
        Check("turned, there's another picture in its circle, and nothing around it", !turned.Pixels.SequenceEqual(standing) && !beside.Any() && turned.Touched is [var circle] && circle.Contains(new Rectangle(105, 65, 30, 30)), string.Join(' ', beside.Take(3)));
        // Above where the color ends there's none of it, whatever has turned to there, and below it there's no gray.
        Check("its color still ends where it did", Enumerable.Range(114, 13).All(x => Pixel(turned.Pixels, x, 70) is var above && (above & 255) == (above >> 8 & 255) && Pixel(turned.Pixels, x, 90) is var below && (below >> 8 & 255) == 0)
            && Enumerable.Range(114, 13).Any(x => Pixel(turned.Pixels, x, 90) == Blue), string.Join(' ', Enumerable.Range(114, 13).Select(x => $"{Pixel(turned.Pixels, x, 70):X6}/{Pixel(turned.Pixels, x, 90):X6}")));
        motion.Step(0.1);
        Check("and it goes on", !Drawn(motion).Pixels.SequenceEqual(turned.Pixels));
        // On a part that shakes, it shakes along.
        motion.Set([], [], 1, null, [rotor], [shaker]);
        var apart = new HashSet<Point>();
        places.Clear();
        for (int i = 0; i < 30; i++)
        {
            motion.Step(0.03);
            var touched = Drawn(motion).Touched;
            places.Add(touched[^1].Location);
            apart.Add(touched[^1].Location - (Size)touched[0].Location);
        }
        Check("a fan on a part that shakes goes with it", places.Count > 8 && apart.Count == 1, $"{places.Count}, {apart.Count}");
        motion.Aim("card fans", 0);
        motion.Set([], [], 1);
        Check("gone, nothing of them is left", !motion.IsMoving && !motion.IsShaking && Drawn(motion).Touched.Count == 0);

        // How far a part's color has got: low, medium or high. That's what it shakes by.
        var byHeat = new PictureLook(100, PictureColor.Temperature, Fill: true, Strength: 75, Released: true);
        (int Now, int Nearly)? Step(int? temp, int? load, PictureLook? look = null) => Tint.StepOf(new Level(temp, load), look ?? byHeat, 60, 80);
        Check("low, medium and high are where the colors are", Step(59, 99) is (0, 1) && Step(60, 0) is (1, 1) && Step(79, 0) is (1, 2) && Step(80, 0) is (2, 2) && Step(20, 0) is (0, 0) && Step(57, 0) is (0, 0) && Step(58, 0) is (0, 1));
        Check("by the load, if the color goes by that", Step(20, 85, byHeat with { Color = PictureColor.Load }) is (2, 2) && Step(90, 10, byHeat with { Color = PictureColor.Load }) is (0, 0));
        Check("by the temperature where the color is its own, or there's none", Step(85, 0, byHeat with { Color = PictureColor.Fixed }) is (2, 2) && Step(65, 99, byHeat with { Color = PictureColor.None }) is (1, 1));
        Check("and nothing where there's no reading", Step(null, null) is null && Step(null, 70) is (1, 1));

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
            // What's not as it was: how many pixels, where, by how much, and the first of them.
            string Off(int[] other, Rectangle? within = null)
            {
                var (count, most, first, box) = (0, 0, -1, Rectangle.Empty);
                for (int i = 0; i < Math.Min(other.Length, drawn.Length); i++)
                {
                    if (other[i] == drawn[i] || within is { } only && !only.Contains(i % 700, i / 700))
                        continue;
                    var here = new Rectangle(i % 700, i / 700, 1, 1);
                    (count, first, box) = (count + 1, first < 0 ? i : first, count == 0 ? here : Rectangle.Union(box, here));
                    for (int shift = 0; shift < 32; shift += 8)
                        most = Math.Max(most, Math.Abs((other[i] >>> shift & 0xFF) - (drawn[i] >>> shift & 0xFF)));
                }
                return other.Length != drawn.Length ? $"{other.Length} pixels, not {drawn.Length}" : count == 0 ? "nothing differs"
                    : $"{count} pixels differ in {box} by up to {most}, the first at {first % 700},{first / 700}: {drawn[first]:X8} is {other[first]:X8}";
            }
            Check($"{family}: there's something to see", drawn.Count(p => p >>> 24 > 128) > drawn.Length * 0.4);
            float zoom = 700f / canvas.Width;
            Point At(Point p) => new((int)((p.X - canvas.X) * zoom), (int)((p.Y - canvas.Y) * zoom));
            foreach (var (spot, place) in plan.Places)
                Check($"{family}: the mouse finds {spot}", map.SpotAt(At(place.Middle)) == spot, map.SpotAt(At(place.Middle)));
            Check($"{family}: and nothing beside it", map.SpotAt(new(-5, 10)) is null && map.SpotAt(new(100_000, 10)) is null);
            // On GitHub's machine, on .NET 8, a few pixels on the edges of the letters aren't the same the first time a board is drawn
            // as when it's drawn again later: 8 of 336,000 (seen 2026-12-29; not on .NET 10 or 11 there, and not on a PC). So "as it was"
            // is but for a few pixels. What these checks are for, a look or a shake that's left behind, changes hundreds of them.
            const int few = 40;
            int Apart(int[] other, Rectangle? within = null) => other.Length != drawn.Length ? int.MaxValue
                : Enumerable.Range(0, drawn.Length).Count(i => other[i] != drawn[i] && (within is not { } only || only.Contains(i % 700, i / 700)));
            bool AsItWas(int[] other, Rectangle? within = null) => Apart(other, within) <= few;
            Check($"{family}: drawn again it's the same", Draw(now, 700) is var twice && twice.SequenceEqual(drawn), Off(twice));
            Check($"{family}: another temperature is seen", !Draw(now with { Spots = now.Spots.Select(s => s.Spot == BoardSpot.Cpu ? s with { Color = Color.Red } : s).ToArray() }, 700).SequenceEqual(drawn));
            Check($"{family}: a darker board is", Draw(now with { Look = look with { Light = 20 } }, 700) is var dark && dark.Sum(p => (long)(p >> 8 & 255)) < drawn.Sum(p => (long)(p >> 8 & 255)));
            Check($"{family}: what's moving isn't drawn with it", !Draw(now with { Look = look with { Moves = true } }, 700).SequenceEqual(drawn));
            foreach (int width in new[] { 60, 200, 1600 })
                Check($"{family}: also {width} wide", Draw(now, width).Any(p => p != 0));

            // How the texts look, each or all of them; what they're read on; and the board without its own picture.
            int[] Shown(BoardTexts texts, BoardLook? other = null, PictureLook? board = null) => Draw(now with { Texts = texts, Look = other ?? look, BoardPicture = board ?? PictureLook.Default }, 700);
            int Differing(int[] other) => other.Zip(drawn).Count(p => p.First != p.Second);
            var outlined = Shown(BoardTexts.None.With(null, BoardText.Default with { Outline = 3, OutlineColor = Color.Magenta }));
            Check($"{family}: a line around the texts is seen", outlined.Count(p => (p & 0xFFFFFF) == 0xFF00FF) > 200 && !drawn.Any(p => (p & 0xFFFFFF) == 0xFF00FF), outlined.Count(p => (p & 0xFFFFFF) == 0xFF00FF));
            var one = Shown(BoardTexts.None.With(BoardSpot.Cpu, BoardText.Default with { Color = Color.Magenta, Bold = true, Italic = true, Font = "Consolas", Size = 150 }));
            // A part's text is right above it, or below it.
            Rectangle Around(BoardSpot spot) => Rectangle.FromLTRB(At(plan.Places[spot].Area.Location).X - 40, At(new(0, plan.Places[spot].Area.Y - 60)).Y, At(new(plan.Places[spot].Area.Right, 0)).X + 40, At(new(0, plan.Places[spot].Area.Bottom + 60)).Y);
            var (byCpu, byGpu) = (Around(BoardSpot.Cpu), Around(BoardSpot.Gpu));
            Check($"{family}: one text looks its own way, and the others as they did", one.Count(p => (p & 0xFFFFFF) == 0xFF00FF) > 40 && AsItWas(one, byGpu) && !AsItWas(one, byCpu), $"{one.Count(p => (p & 0xFFFFFF) == 0xFF00FF)} {byCpu} {byGpu}; by the GPU {Off(one, byGpu)}; in all {Off(one)}");
            var bare = Shown(BoardTexts.None.With(null, BoardText.Default with { Back = 0 }));
            var solid = Shown(BoardTexts.None.With(null, BoardText.Default with { Back = 100, BackColor = Color.Magenta }));
            Check($"{family}: what a text is read on can be another color, or not there", solid.Count(p => (p & 0xFFFFFF) == 0xFF00FF) > 1500 && Differing(bare) > 300 && !bare.SequenceEqual(solid), $"{solid.Count(p => (p & 0xFFFFFF) == 0xFF00FF)} {Differing(bare)}");
            var gone = Shown(BoardTexts.None, look with { Photo = false });
            Check($"{family}: without the board's picture there are the parts and the lines", gone.Count(p => p >>> 24 > 128) is var left && left > 2000 && left < drawn.Count(p => p >>> 24 > 128) / 2, $"{gone.Count(p => p >>> 24 > 128)} of {drawn.Count(p => p >>> 24 > 128)}");
            Check($"{family}: and with it again it's as it was", Shown(BoardTexts.None) is var back && AsItWas(back), Off(back));
            if (PictureStore.IsId(picture.Id) || name is not null)
                Check($"{family}: the board's own picture has an outline, if it's to", Shown(BoardTexts.None, board: PictureLook.Default with { Outline = 6, OutlineColor = Color.Magenta }).Count(p => (p & 0xFFFFFF) == 0xFF00FF) > 100);
            _ = Shown(BoardTexts.None);

            // Larger parts and texts.
            var large = look with { Parts = 130, Text = 170 };
            Check($"{family}: larger, it's another picture", Draw(now with { Plan = BoardPlan.Of(picture, family, parts, new(true, true, 3), large), Look = large }, 700) is var larger && larger.Any(p => p != 0) && !larger.SequenceEqual(drawn));

            // A part that shakes isn't a piece of the board's picture then: what moves draws it.
            var size = new Size(700, 700 * canvas.Height / canvas.Width);
            // The picture keeps its proportions. On Mini-ITX the card's place is considerably wider than the card.
            Rectangle In(BoardSpot spot)
            {
                var place = plan.Places[spot];
                var image = now.Spots.Single(s => s.Spot == spot).Picture;
                float scale = zoom * Math.Min(place.Width / (float)image.Width, place.Height / (float)image.Height);
                var center = At(place.Middle);
                int w = (int)Math.Round(image.Width * scale), h = (int)Math.Round(image.Height * scale);
                return new Rectangle(center.X - w / 2, center.Y - h / 2, w, h);
            }
            int Different(int[] a, int[] b, Rectangle area) => (from y in Enumerable.Range(area.Top, area.Height) from x in Enumerable.Range(area.Left, area.Width) where a[y * size.Width + x] != b[y * size.Width + x] select 1).Count();
            var shakes = look with { Shakes = true };
            Check($"{family}: while nothing shakes it's as it was", Draw(now with { Look = shakes }, 700) is var calm && AsItWas(calm) && !map.Motion.IsMoving, $"{Off(calm)}; moving: {map.Motion.IsMoving}");
            var without = Draw(now with { Look = shakes, Shaking = [BoardSpot.Cpu, BoardSpot.Gpu] }, 700);
            var (cpu, gpu) = (Rectangle.Inflate(In(BoardSpot.Cpu), -8, -8), Rectangle.Inflate(In(BoardSpot.Gpu), -8, -8));
            Check($"{family}: a part that shakes isn't in the picture", Different(without, drawn, cpu) > cpu.Width * cpu.Height / 2 && Different(without, drawn, gpu) > gpu.Width * gpu.Height / 2 && map.Motion.IsShaking && map.Motion.IsMoving,
                $"{Different(without, drawn, cpu)} of {cpu.Width * cpu.Height}, {Different(without, drawn, gpu)} of {gpu.Width * gpu.Height}");
            var (shaken, put) = ((int[])without.Clone(), new List<Rectangle>());
            map.Motion.Draw(shaken, size, Point.Empty, put);
            Check($"{family}: but drawn over it", put.Count >= 2 && put.Any(w => w.Contains(cpu)) && put.Any(w => w.Contains(gpu)) && Different(shaken, without, cpu) > cpu.Width * cpu.Height / 2
                && Different(shaken, without, gpu) > gpu.Width * gpu.Height / 2, $"CPU {cpu}, GPU {gpu}, drawn in {string.Join(' ', put)}");
            var rest = (from y in Enumerable.Range(0, size.Height) from x in Enumerable.Range(0, size.Width) where shaken[y * size.Width + x] != without[y * size.Width + x] && !put.Any(w => w.Contains(x, y)) select 1).Count();
            Check($"{family}: and nothing else is", rest == 0, rest);
            Check($"{family}: when it's over, all is as before", Draw(now with { Look = shakes }, 700) is var over && AsItWas(over) && !map.Motion.IsShaking, $"{Off(over)}; shaking: {map.Motion.IsShaking}");

            // The fans in the card's picture turn, if it's told where they are.
            var card = parts.Find(p => p.Part == PicturePart.Gpu)!;
            Check($"{family}: the card's fans are where MiniMon drew them", pictures.CardFans.Count is >= 1 and <= 3 && pictures.CardFans.SequenceEqual(Drawings.FansOf(card)), pictures.CardFans.Count);
            var moves = now with { Look = look with { Moves = true }, CardFans = pictures.CardFans };
            var still = Draw(moves, 700);
            map.Motion.Aim(BoardMap.CardFans, BoardMotion.CardTurnsOf(1500));
            bool turns = map.Motion.IsMoving; // not where the card stands on its edge: then its fans can't be seen
            Check($"{family}: a card that lies flat has fans that turn", turns || plan.Places[BoardSpot.Gpu].Width < plan.Places[BoardSpot.Gpu].Height || family != HardwareParts.Atx);
            if (turns)
            {
                int[] Moved()
                {
                    var (pixels, touched) = ((int[])still.Clone(), new List<Rectangle>());
                    map.Motion.Draw(pixels, size, Point.Empty, touched);
                    return pixels;
                }
                var first = Moved();
                for (int i = 0; i < 8; i++)
                    map.Motion.Step(0.05);
                var second = Moved();
                var all = new Rectangle(Point.Empty, size);
                var onCard = Rectangle.Inflate(In(BoardSpot.Gpu), 2, 2);
                Check($"{family}: they turn in the card's picture, and nowhere else", Different(first, second, onCard) > 50 && Different(first, second, all) == Different(first, second, onCard), $"{Different(first, second, onCard)} of {Different(first, second, all)}");
            }
            map.Motion.Aim(BoardMap.CardFans, 0);
            map.Forget();
            Check($"{family}: gone, there's nothing for the mouse", map.SpotAt(At(plan.Places[BoardSpot.Cpu].Middle)) is null && !map.Motion.IsMoving);
        }
    }
}
