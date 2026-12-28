using System.Drawing.Imaging;
using MiniMon;
using GridItem = MiniMon.GridItem;
using View = MiniMon.View;

// For each design and scale: draw every cell of the readout on its own with the widest realistic
// value, find where its ink actually lands, and check that neighbouring columns keep a clear gap and
// that nothing spills outside the readout's measured size. Also saves a PNG of the full readout.
// Exit code 0 = everything fits.

var outDir = args.Length > 0 ? args[0] : ".";
const double MaxMB = 999.9 * 1024;               // "999.9 / 999.9 GB (100%)", the widest memory text
var longest = new Readings(
    GpuTemp: 100, GpuLoad: 100, VramUsedMB: MaxMB, VramTotalMB: MaxMB,
    CpuTemp: 100, CpuLoad: 100,
    RamUsedMB: MaxMB, RamTotalMB: MaxMB, RamTemp: 100);
var full = View.From(longest, new Peaks(100, 100, 100)); // "(100°C top)", the widest peak text
var b = Display.Blank;
var blank = new View(b, b, b, b, b, b, b, b, b, b, b, b, b);
// The widest free text: 999.9 GB free (all of a 999.9 GB total unused).
var mostFree = View.From(longest with { VramUsedMB = 0, RamUsedMB = 0 }, new Peaks(100, 100, 100));

Console.WriteLine($"On .NET {Environment.Version}");
bool ok = true;
foreach (var (design, palette) in new[] { ("classic", Palette.Classic), ("minimal", Palette.Dark) })
foreach (var scale in new[] { 1.0f, 1.5f })
{
    using var readout = new Readout(scale, oneLine: false, Contents.Everything);
    var size = readout.Size;
    int margin = 20;
    Console.WriteLine($"{design}, scale {scale:0.0} ({scale * 96:0} DPI): readout {size.Width} x {size.Height} px");

    // Ink extents of single cells (labels are drawn too; they're the same in every render).
    var labelsOnly = Ink(readout, blank, palette, margin);
    (int L, int R) Col(View v) { var ink = Ink(readout, v, palette, margin, exclude: labelsOnly.Mask); return (ink.Left, ink.Right); }

    var temp = Col(blank with { GpuTemp = full.GpuTemp, CpuTemp = full.CpuTemp, RamTemp = full.RamTemp });
    var peak = Col(blank with { GpuPeak = full.GpuPeak, CpuPeak = full.CpuPeak, RamPeak = full.RamPeak });
    var load = Col(blank with { GpuLoad = full.GpuLoad, CpuLoad = full.CpuLoad });
    var memory = Col(blank with { GpuMemory = full.GpuMemory, RamMemory = full.RamMemory });
    var free = Col(blank with { GpuFree = mostFree.GpuFree, RamFree = mostFree.RamFree });
    var fps = Col(blank with { Fps = View.FpsOf(999) }); // "999 FPS" in the CPU row, after its load
    (int L, int R) labels = (labelsOnly.Left, labelsOnly.Right);

    void Gap(string a, (int L, int R) x, string c, (int L, int R) y, int minAt96)
    {
        int minGap = (int)Math.Round(minAt96 * scale);
        int gap = y.L - x.R;
        bool pass = gap >= minGap;
        ok &= pass;
        Console.WriteLine($"  {a,-7} ends at {x.R - margin,4}, {c,-7} starts at {y.L - margin,4}: gap {gap,3} px  {(pass ? "OK" : "TOO TIGHT")}");
    }
    Gap("labels", labels, "temp", temp, 6);
    Gap("temp", temp, "peak", peak, 3);   // "100°C (100°C top)": one space-like gap by design
    Gap("peak", peak, "load", load, 6);
    Gap("load", load, "memory", memory, 6);
    Gap("memory", memory, "free", free, 6);
    Gap("load", load, "fps", fps, 6);

    // 1 px tolerance on the left for anti-aliasing fringe; the window adds its own margin around the readout.
    bool inside = Math.Max(free.R, fps.R) - margin <= size.Width && labels.L - margin >= -1;
    ok &= inside;
    Console.WriteLine($"  ink spans {labels.L - margin} .. {free.R - margin} of {size.Width} px: {(inside ? "inside" : "OUTSIDE")}");

    using var bmp = Render(readout, full with { GpuFree = mostFree.GpuFree, RamFree = mostFree.RamFree, Fps = View.FpsOf(999) }, palette, margin);
    bmp.Save(Path.Combine(outDir, $"readout-{design}-{scale * 100:0}.png"), ImageFormat.Png);

    // Without the peaks the table is narrower: the load follows the temperature.
    using (var noPeaks = new Readout(scale, oneLine: false, Contents.Everything with { Peaks = false }))
    {
        var mask = Ink(noPeaks, blank, palette, margin).Mask;
        var t = Ink(noPeaks, blank with { GpuTemp = full.GpuTemp }, palette, margin, exclude: mask);
        var l = Ink(noPeaks, blank with { GpuLoad = full.GpuLoad }, palette, margin, exclude: mask);
        Console.WriteLine($"{design}, scale {scale:0.0}, without peaks: readout {noPeaks.Size.Width} x {noPeaks.Size.Height} px");
        Gap("temp", (t.Left, t.Right), "load", (l.Left, l.Right), 6);
    }

    // The one-line layout, with and without FPS: each value on its own, left to right.
    foreach (bool withFps in new[] { false, true })
    {
        using var line = new Readout(scale, oneLine: true, Contents.Everything with { Fps = withFps });
        using var small = new Readout(scale, oneLine: true, Contents.Everything with { Fps = withFps, LargeMemory = false });
        Console.WriteLine($"{design}, scale {scale:0.0}, one line{(withFps ? " with FPS" : "")}: {line.Size.Width} x {line.Size.Height} px ({small.Size.Width} px under 100 GB)");
        var lineLabels = Ink(line, blank, palette, margin);
        var cells = new List<(string Name, View View)>
        {
            ("gpu temp", blank with { GpuTemp = full.GpuTemp }), ("gpu peak", blank with { GpuPeak = full.GpuPeak }),
            ("gpu load", blank with { GpuLoad = full.GpuLoad }), ("vram", blank with { GpuMemory = full.GpuMemory }),
            ("vram free", blank with { GpuFree = mostFree.GpuFree }),
            ("ram temp", blank with { RamTemp = full.RamTemp }), ("ram peak", blank with { RamPeak = full.RamPeak }),
            ("ram", blank with { RamMemory = full.RamMemory }), ("ram free", blank with { RamFree = mostFree.RamFree }),
            ("cpu temp", blank with { CpuTemp = full.CpuTemp }), ("cpu peak", blank with { CpuPeak = full.CpuPeak }),
            ("cpu load", blank with { CpuLoad = full.CpuLoad }),
        };
        if (withFps)
            cells.Add(("fps", blank with { Fps = View.FpsOf(999) }));
        (string Name, int L, int R) previous = ("start", margin, margin);
        foreach (var (name, view) in cells)
        {
            // Ink that isn't the labels' or dividers', and no pixel of theirs covered by it.
            var ink = Ink(line, view, palette, margin, exclude: lineLabels.Mask);
            bool pass = ink.Left - previous.R >= (previous.Name == "start" ? 0 : (int)Math.Round(3 * scale));
            for (int x = ink.Left - 2; x < ink.Right + 2 && pass; x++)
                for (int y = 0; y < lineLabels.Mask.GetLength(1); y++)
                    pass &= x < 0 || x >= lineLabels.Mask.GetLength(0) || !lineLabels.Mask[x, y];
            ok &= pass;
            if (!pass)
                Console.WriteLine($"  {name} at {ink.Left - margin}..{ink.Right - margin} is too close to {previous.Name} or a label");
            previous = (name, ink.Left, ink.Right);
        }
        bool fits = previous.R - margin <= line.Size.Width;
        ok &= fits;
        Console.WriteLine($"  {cells.Count} values end at {previous.R - margin} of {line.Size.Width} px: {(fits ? "inside" : "OUTSIDE")}");
        using var lineBmp = Render(line, full with { GpuFree = mostFree.GpuFree, RamFree = mostFree.RamFree, Fps = withFps ? View.FpsOf(999) : b }, palette, margin);
        lineBmp.Save(Path.Combine(outDir, $"line-{design}-{scale * 100:0}{(withFps ? "-fps" : "")}.png"), ImageFormat.Png);
        var typical = View.From(new Readings(GpuTemp: 43, GpuLoad: 2, VramUsedMB: 1638, VramTotalMB: 24576, CpuTemp: 56, CpuLoad: 50,
            RamUsedMB: 19763, RamTotalMB: 81715, RamTemp: 53), new Peaks(78, 65, 58));
        using var typicalBmp = Render(small, typical with { Fps = withFps ? View.FpsOf(144) : b }, palette, margin);
        typicalBmp.Save(Path.Combine(outDir, $"line-{design}-{scale * 100:0}{(withFps ? "-fps" : "")}-typical.png"), ImageFormat.Png);
    }
}

// With readings hidden: everything left stays inside the measured size, whichever are hidden, and
// nothing is drawn for the hidden ones (the readout can't be wider or taller than the full one).
// 1 px on the right, too: the last letter in italics leans out of its room, into the window's margin.
int combinations = 0;
foreach (bool oneLine in new[] { false, true })
foreach (bool withFps in new[] { false, true })
foreach (var reading in Enum.GetValues<Reading>().Where(r => r is not (Reading.None or Reading.All) && (r & ~Reading.All) == 0)) // the extra ones are below
foreach (var left in new[] { reading, Reading.All & ~reading })
{
    using var some = new Readout(1, oneLine, Contents.Everything with { Readings = left, Fps = withFps });
    using var all = new Readout(1, oneLine, Contents.Everything with { Fps = withFps });
    var ink = Ink(some, full with { GpuFree = mostFree.GpuFree, RamFree = mostFree.RamFree, Fps = withFps ? View.FpsOf(999) : b }, Palette.Dark, 20);
    bool pass = ink.Left - 20 >= -1 && ink.Right - 20 <= some.Size.Width + 1 && some.Size.Width < all.Size.Width && some.Size.Height <= all.Size.Height;
    // Leaving a reading that others share a column with doesn't make the table narrower.
    if (!oneLine && left != reading)
        pass = ink.Left - 20 >= -1 && ink.Right - 20 <= some.Size.Width + 1 && some.Size.Width <= all.Size.Width;
    ok &= pass;
    combinations++;
    if (!pass)
        Console.WriteLine($"  {(oneLine ? "one line" : "table")} with {left}{(withFps ? " and FPS" : "")}: ink {ink.Left - 20}..{ink.Right - 20} of {some.Size.Width} px (all: {all.Size.Width})");
}
Console.WriteLine($"hidden readings: {combinations} combinations checked");

// Modules: what's released is gone from the rest, and what's left is all there.
void Check(string what, bool pass)
{
    ok &= pass;
    if (!pass)
        Console.WriteLine($"  {what}: FAILED");
}
var withExtra = Contents.Everything with { Readings = Reading.All | Reading.Extra };
foreach (var id in Enum.GetValues<ModuleId>().Where(id => !Modules.IsGraph(id)))
{
    using var module = new Readout(1, true, withExtra with { Without = ~Modules.Mask(Modules.Shown(id)) });
    using var rest = new Readout(1, true, withExtra with { Without = Modules.Mask(Modules.Taken(id)) });
    using var all = new Readout(1, true, withExtra);
    Check($"{id} as a module", !module.IsEmpty && module.Size.Width < all.Size.Width);
    Check($"MiniMon without {id}", !rest.IsEmpty && (id == ModuleId.StatusWord /* which has no place of its own in it */ || rest.Size.Width < all.Size.Width));
}
using (var nothing = new Readout(1, true, Contents.Everything with { Without = -1 }))
    Check("MiniMon with everything released", nothing.IsEmpty && nothing.Size == new Size(1, 1));

// Snapping: the last bit, edge to edge and in line; not from further away; and what's attached to what.
var still = new Rectangle(100, 100, 200, 30);
Check("snaps below and in line", Snapping.Move(new Rectangle(106, 136, 80, 20), new[] { still }, 10) == new Rectangle(100, 130, 80, 20));
Check("snaps to the right and in line", Snapping.Move(new Rectangle(293, 104, 80, 20), new[] { still }, 10) == new Rectangle(300, 105, 80, 20) // centered is nearest
    || Snapping.Move(new Rectangle(293, 104, 80, 20), new[] { still }, 10) == new Rectangle(300, 100, 80, 20));
Check("leaves what's far away", Snapping.Move(new Rectangle(400, 300, 80, 20), new[] { still }, 10) == new Rectangle(400, 300, 80, 20));
Check("snaps an edge", Snapping.Resize(new Rectangle(100, 130, 194, 20), false, false, true, false, new[] { still }, 10) == new Rectangle(100, 130, 200, 20));
var hanging = new[] { ("below", new Rectangle(100, 130, 80, 20)), ("below that", new Rectangle(100, 150, 80, 20)), ("apart", new Rectangle(500, 130, 80, 20)) };
Check("finds what's attached", Snapping.AttachedTo(still, hanging).Select(a => a.Window).SequenceEqual(new[] { "below", "below that" }));
Check("moves it along", Snapping.Along(Side.Bottom, still, new Rectangle(100, 100, 200, 218)) == new Size(0, 188));

// Every graph style draws, at every size, whatever there is to draw.
foreach (bool some in new[] { false, true })
{
    var history = new GraphHistory();
    if (some)
        history.Add(longest);
    using var bmp = new Bitmap(220, 120);
    using var g = Graphics.FromImage(bmp);
    foreach (var style in Enum.GetValues<GraphStyle>())
    foreach (var size in new[] { new Size(4, 4), new Size(16, 8), new Size(48, 14), new Size(14, 60), new Size(200, 100) })
        GraphPainter.Paint(g, new Rectangle(new Point(2, 2), size), GraphLook.Default, style, history, LookColor.GpuLoad, new GraphColors(Color.Aqua, Color.Red, false, Color.White), history.Latest);
}
Check("every style has a name", GraphPainter.Names.Length == Enum.GetValues<GraphStyle>().Length);

// Extra nerdy monitoring: every value at its widest, in every arrangement, stays inside and apart; so does the
// word that goes with the status message, wherever it's been moved.
{
    var most = new ExtraReadings
    {
        GpuHotSpot = 100, GpuMemTemp = 100, GpuPower = 999, GpuPowerLimit = 999, GpuClock = 9999, GpuClockMax = 9999, GpuMemClock = 99999, GpuMemClockMax = 99999,
        GpuFan = 100, CpuPower = 999, CpuClock = 9999, SsdTemp = 100, NetDown = 999, NetUp = 999,
    };
    var wide = View.From(longest with { Extra = most }, new Peaks(100, 100, 100));
    wide = wide with { Fps = View.FpsOf(999), Extra = wide.Extra.With(LookColor.LowFps, Extras.Show(Extras.Of(LookColor.LowFps)!, 999, null, 0)).With(LookColor.FrameTime, Extras.Show(Extras.Of(LookColor.FrameTime)!, 99, null, 0)) };
    int arranged = 0;
    foreach (int spacing in new[] { 100, 0, 200 })
    foreach (string way in new[] { "line", "table", "stacked", "pairs", "columns", "list", "single" })
    foreach (var label in new[] { StatusLabel.Default, new StatusLabel(true, "Status:", 0, 0), new StatusLabel(true, "Status:", -20, -18), new StatusLabel(true, "Status:", 90, 25) })
    foreach (bool names in new[] { true, false }) // without them, the label has a look of its own too
    foreach (var some in new[] { Reading.All | Reading.Extra, Reading.Extra, Reading.GpuTemp | Reading.CpuTemp | Reading.LowFps | Reading.FrameTime | Reading.NetDown })
    {
        var look = new Look { StatusLabel = label, Spacing = spacing };
        foreach (var name in names ? Array.Empty<LookColor>() : new[] { LookColor.GpuLabel, LookColor.RamLabel, LookColor.CpuLabel })
            look.SetName(name, new NameLook(true, false, "Not seen") { Hidden = true });
        if (!names)
        {
            look.SetText(LookColor.StatusWord, new TextLook("Arial", false, 70, null, null));
            look.SetFrame(LookColor.StatusWord, new TextFrame(2, null, false, default));
        }
        var contents = withExtra with { Readings = some, StatusMessage = "FEELSGOODMAN", Status = Status.Optimal };
        using var readout = Way.Named(way, item => Enum.TryParse<Reading>(item.ToString(), out var r) ? (some & r) != 0 : item is not (GridItem.GpuName or GridItem.RamName or GridItem.CpuName) || names && some != Reading.Extra).Make(1, contents, look);
        var ink = Ink(readout, wide with { Status = Status.Optimal }, Palette.Dark, 60);
        Check($"{way} with {some}, label {label}: ink {ink.Left - 60}..{ink.Right - 60} of {readout.Size.Width}", ink.Left - 60 >= -2 && ink.Right - 60 <= readout.Size.Width + 1);
        for (int y = 0; y < ink.Mask.GetLength(1); y++)
            for (int x = 0; x < ink.Mask.GetLength(0); x++)
                if (ink.Mask[x, y] && (y < 58 || y > 61 + readout.Size.Height))
                {
                    Check($"{way} with {some}, label {label}: ink at height {y - 60} of {readout.Size.Height}", false);
                    (x, y) = (int.MaxValue - 1, int.MaxValue - 1);
                }
        var areas = readout.TextAreas;
        for (int i = 0; i < areas.Count; i++)
            for (int j = i + 1; j < areas.Count; j++)
                if (Rectangle.Intersect(areas[i], areas[j]) is { Width: > 1, Height: > 3 } both)
                    Check($"{way} with {some}, label {label}: {areas[i]} and {areas[j]} overlap by {both.Size}", label.X == 90);
        arranged++;
    }
    Console.WriteLine($"extra readings: {arranged} arrangements checked");

    static Look Moved(Part part, Point move)
    {
        var look = new Look();
        look.SetMove(part, move);
        return look;
    }

    // Each part of the PC, moved from its place: it moves just as far, and nothing else does.
    int moves = 0;
    foreach (string way in new[] { "line", "table", "stacked", "pairs", "columns", "list", "single", "Stack", "Panel" })
    foreach (var part in new[] { Part.Gpu, Part.Ram, Part.Cpu, Part.Ssd, Part.Network, Part.Status })
    foreach (var move in new[] { new Point(40, 0), new Point(-60, 0), new Point(0, 30), new Point(300, 100), new Point(-300, -100) })
    foreach (var place in new[] { GraphPlace.Off, GraphPlace.Beside, GraphPlace.Above })
    foreach (float scale in new[] { 1f, 1.5f })
    {
        Readout With(Point at)
        {
            var look = new Look();
            bool ready = way is "Stack" or "Panel";
            if (ready)
                look.Restore(ReadyMade.Profile(way, look, _ => true));
            look.SetMove(part, at);
            var contents = withExtra with { Readings = Reading.All | Reading.Extra, StatusMessage = "FEELSGOODMAN", Status = Status.Optimal, Graphs = new GraphLayout(place, Reading.All, 60, 0) };
            return ready ? new Readout(scale, false, contents, look) : Way.Named(way, _ => true).Make(scale, contents, look);
        }
        using var unmoved = With(Point.Empty);
        using var there = With(move);
        var (old, now) = (unmoved.PlacesByPart, there.PlacesByPart);
        var by = new Size((int)Math.Round(move.X * scale), (int)Math.Round(move.Y * scale));
        string which = $"{way}, {part} moved {move}, graphs {place}, {scale}";
        Check($"{which}: same texts and graphs", old.Count == now.Count && old.Any(o => o.Part == part));
        Check($"{which}: only that moved", old.Zip(now).All(z => z.Second.Area.Location - (Size)there.MadeRoom == z.First.Area.Location + (z.First.Part == part ? by : Size.Empty) && z.First.Area.Size == z.Second.Area.Size));
        Check($"{which}: all within the window", now.All(t => t.Area.X >= 0 && t.Area.Y >= 0 && t.Area.Right <= there.Size.Width && t.Area.Bottom <= there.Size.Height));
        moves++;
    }
    Console.WriteLine($"moves: {moves} checked");

    // The download and the upload, further from each other or closer.
    int distances = 0;
    foreach (string way in new[] { "line", "divided line", "table", "stacked", "pairs", "columns", "list", "single", "Stack", "Panel" })
    foreach (int apart in new[] { 1, 40, 300, -1, -20, -1000 })
    foreach (bool all in new[] { true, false })
    foreach (var place in new[] { GraphPlace.Off, GraphPlace.Beside })
    foreach (float scale in new[] { 0.737f, 1f, 1.5f })
    {
        Readout With(float px)
        {
            var look = new Look();
            bool ready = way is "Stack" or "Panel";
            if (ready)
                look.Restore(ReadyMade.Profile(way, look, _ => true));
            if (way == "divided line")
                look.SetDividerBefore(LookColor.NetUp, true);
            look.NetworkApart = px / scale;
            var contents = withExtra with { Readings = all ? Reading.All | Reading.Extra : Reading.All | Reading.NetDown | Reading.NetUp, StatusMessage = "FEELSGOODMAN", Status = Status.Optimal, Graphs = new GraphLayout(place, Reading.All, 60, 0) };
            return ready ? new Readout(scale, false, contents, look) : Way.Named(way == "divided line" ? "line" : way, _ => true).Make(scale, contents, look);
        }
        using var usual = With(0);
        using var there = With(apart);
        string which = $"{way}, network {apart} px apart, {(all ? "all values" : "network only")}, graphs {place}, {scale}";
        var (down, up, down2, up2) = (usual.AreaOf(LookColor.NetDown)!.Value, usual.AreaOf(LookColor.NetUp)!.Value, there.AreaOf(LookColor.NetDown)!.Value, there.AreaOf(LookColor.NetUp)!.Value);
        bool aside = Math.Abs(down.Y - up.Y) < down.Height / 2, downFirst = aside ? down.X <= up.X : down.Y <= up.Y;
        int Between(Rectangle d, Rectangle u) => (aside ? u.X - d.X : u.Y - d.Y) * (downFirst ? 1 : -1);
        if (apart > -1000)
            Check($"{which}: just that far, not {Between(down2, up2) - Between(down, up)}", Between(down2, up2) - Between(down, up) == apart || !aside && apart == -20 && Between(down2, up2) == 0);
        Check($"{which}: they don't change places", Between(down2, up2) >= 0);
        Check($"{which}: the first stays", downFirst ? down2 == down : up2 == up);
        Check($"{which}: all within the window", there.TextAreas.All(t => t.X >= 0 && t.Y >= 0 && t.Right <= there.Size.Width + 1 && t.Bottom <= there.Size.Height + 1));
        int Overlaps(Readout r) => r.TextAreas.SelectMany((a, i) => r.TextAreas.Skip(i + 1).Where(z => Rectangle.Intersect(a, z) is { Width: > 1, Height: > 3 })).Count();
        if (apart > 0 && way is not ("Stack" or "Panel"))
            Check($"{which}: nothing over anything else", Overlaps(there) <= Overlaps(usual));
        distances++;
    }
    Console.WriteLine($"network distances: {distances} checked");
    var farther = new Look { NetworkApart = -12.25f };
    var farther2 = new Look();
    foreach (var line in farther.Save())
        farther2.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("the network's distance is kept", farther2.NetworkApart == -12.25f && farther2.MovesKey == farther.MovesKey && farther.MovesKey.Length > 0);
    farther2.ResetPart(Part.Network);
    Check("reset, the network's distance is as before", farther2.NetworkApart == 0 && farther2.MovesKey.Length == 0);
    foreach (var (mb, text) in new[] { (0f, "0 KB/s"), (0.009f, "9 KB/s"), (0.5f, "512 KB/s"), (0.99f, "1.0 MB/s"), (12.4f, "12.4 MB/s"), (118f, "118 MB/s") })
        Check($"{mb} MB/s is written {Extras.Text(Extras.Of(LookColor.NetDown)!, mb, 1)}", Extras.Text(Extras.Of(LookColor.NetDown)!, mb, 1).Replace(',', '.') == text);

    // A graph for one value: the only one where graphs were off, one more where they're on.
    var graphed = new Look();
    graphed.ShowGraph(Reading.GpuLoad);
    Check("a graph for one value turns graphs on, for just that", graphed.Graphs is { Place: GraphPlace.Beside, Readings: Reading.GpuLoad });
    graphed.Graphs = graphed.Graphs with { Place = GraphPlace.Bottom };
    graphed.ShowGraph(Reading.CpuTemp);
    Check("another one is added where the first is", graphed.Graphs is { Place: GraphPlace.Bottom, Readings: Reading.GpuLoad | Reading.CpuTemp });

    // A style for all graphs is for those with one of their own too; one picked afterwards is kept.
    graphed.SetGraphStyle(LookColor.GpuLoad, GraphStyle.Flames);
    graphed.SetAllGraphStyles(GraphStyle.Bars);
    Check("a style for all graphs is for all of them", graphed.GraphStyleOf(LookColor.GpuLoad) == GraphStyle.Bars && graphed.GraphStyleOf(LookColor.CpuLoad) == GraphStyle.Bars);
    graphed.SetGraphStyle(LookColor.GpuLoad, GraphStyle.Flames);
    Check("one graph can have another style afterwards", graphed.GraphStyleOf(LookColor.GpuLoad) == GraphStyle.Flames && graphed.GraphStyleOf(LookColor.CpuLoad) == GraphStyle.Bars);

    // The status message, moved from its place.
    foreach (string way in new[] { "line", "table", "stacked", "columns", "list" })
    foreach (var move in new[] { new Point(40, 0), new Point(-60, 0), new Point(0, 30), new Point(0, -30), new Point(-300, -100) })
    {
        Readout With(Point place) => Way.Named(way, _ => true).Make(1, withExtra with { Readings = Reading.All, StatusMessage = "FEELSGOODMAN", Status = Status.Optimal }, Moved(Part.Status, place));
        using var unmoved = With(Point.Empty);
        using var there = With(move);
        var (old, now) = (unmoved.TextAreas, there.TextAreas);
        var by = new Size(now[^1].X - old[^1].X - (now[0].X - old[0].X), now[^1].Y - old[^1].Y - (now[0].Y - old[0].Y));
        Check($"{way}: the message moved by {by}, not {move}", by == new Size(move));
        Check($"{way}, message moved {move}: all within the window", now.All(t => t.X >= 0 && t.Y >= 0 && t.Right <= there.Size.Width && t.Bottom <= there.Size.Height));
    }

    // The profiles MiniMon comes with: with any readings nothing overlaps or sticks out, all can be read, and the user's own words stay.
    // One has pictures: as MiniMon draws them, or found ones of any shape. Another has the live motherboard, which is one large picture.
    ShownPicture DrawnOf(PicturePart part, PictureKind kind, string family, int count = 1)
    {
        var its = new HardwarePart(part, kind, "", "", [], family, count);
        return new(Drawings.IdOf(its), Drawings.SizeOf(its).Width, Drawings.SizeOf(its).Height);
    }
    var pictures = new[]
    {
        new PictureSet(DrawnOf(PicturePart.Gpu, PictureKind.GraphicsCard, "3 fans"), DrawnOf(PicturePart.Ram, PictureKind.Memory, "DDR5", 4), DrawnOf(PicturePart.Cpu, PictureKind.Processor, "LGA1700"), 0)
        {
            Drives = PerDrive<ShownPicture>.Of(i => DrawnOf(PicturePart.Drive1 + i, PictureKind.Drive, new[] { DriveModels.Stick, DriveModels.Box, DriveModels.HardDisk, DriveModels.SmallDisk }[i])),
            Board = DrawnOf(PicturePart.Board, PictureKind.Motherboard, HardwareParts.Atx),
        },
        new PictureSet(new("wide", 1000, 130), new("high", 120, 900), new("small", 30, 24), 0)
        {
            Drives = PerDrive<ShownPicture>.Of(i => i % 2 == 0 ? new("wide", 1000, 130) : new("high", 120, 900)), Board = new("small", 30, 24),
        },
    };
    PictureSet LiveBoard(int width, int height) => new(default, default, default, 0) { Board = new("live", width, height) { Zoom = 0.46f }, IsLive = true };
    var boards = new[] { LiveBoard(1480, 1262), LiveBoard(1270, 1024), LiveBoard(1756, 1024) };
    // It has these itself.
    bool IsOnBoard(GridItem item) => item is GridItem.GpuTemp or GridItem.GpuTop or GridItem.GpuLoad or GridItem.GpuMemory or GridItem.GpuFree or GridItem.RamTemp or GridItem.RamTop or GridItem.RamMemory or GridItem.RamFree
        or GridItem.CpuTemp or GridItem.CpuTop or GridItem.CpuLoad or GridItem.NetDown or GridItem.NetUp or GridItem.GpuFan || Drives.Has(item);
    // MiniMon standard's font comes with Office and not with Windows. So it's tried in the font that stands in as well,
    // and in a font that isn't there: the server that builds releases has neither, and Windows then picks one itself.
    foreach (var (name, font) in ReadyMade.Names.SelectMany(n => n.Name == ReadyMade.Standard ? new[] { null, ReadyMade.Narrow, "Not a font" } : new string?[] { null }, (n, f) => (n.Name, f)))
    {
        ReadyMade.Slim = font; // null: what this PC has
        if (font is not null)
            Console.WriteLine($"  {name} in {font}");
        bool live = name == ReadyMade.WithBoard;
        var mine = new Look { WarmFrom = 61 };
        mine.SetName(LookColor.GpuLabel, new NameLook(true, true, "My card"));
        mine.SetMessage(LookColor.StatusOptimal, "All | good");
        mine.SetFormat(LookColor.GpuTemp, 1);
        var look = new Look();
        string profile = ReadyMade.Profile(name, mine);
        look.Restore(profile);
        Check($"{name}: it's the same once saved and read", profile.EndsWith(look.Snapshot(), StringComparison.Ordinal) && ReadyMade.Profile(name, look) == profile);
        Check($"{name}: messages, formats and limits stay", look.Messages[0] == "All | good" && look.FormatOf(LookColor.GpuTemp) == 1 && look.WarmFrom == 61);
        // The user's own names stay, too, but not where the hardware's own belong. The next one has them again.
        mine.SetName(LookColor.RamLabel, new NameLook(false, false, "") { Hidden = true });
        look.Restore(ReadyMade.Profile(name, mine));
        var hardware = new NameLook(true, false, "");
        bool Named(Look its, NameLook gpu, NameLook ram, NameLook cpu) => (its.NameOf(LookColor.GpuLabel), its.NameOf(LookColor.RamLabel), its.NameOf(LookColor.CpuLabel)) == (gpu, ram, cpu);
        var (card, memory) = (mine.NameOf(LookColor.GpuLabel), mine.NameOf(LookColor.RamLabel));
        Check($"{name}: whose names", look.HardwareNamed == (ReadyMade.HasPictures(name) || live) && look.Board.Live == live && (look.HardwareNamed ? Named(look, hardware, hardware, hardware) : Named(look, card, memory, NameLook.Default)));
        Look Next(string? next, Look now)
        {
            var its = new Look();
            its.Restore(ReadyMade.Profile(next, now));
            return its;
        }
        Check($"{name}: the names in the next", Named(Next("Crisp", look), card, memory, NameLook.Default) && Named(Next(null, look), card, memory, NameLook.Default)
            && Named(Next(null, Next(ReadyMade.WithPictures, Next(ReadyMade.WithPictures, look))), card, memory, NameLook.Default));
        var (called, brief) = (new NameLook(true, false, "Beast"), new NameLook(true, true, ""));
        look.SetName(LookColor.GpuLabel, called); // while it's in use
        look.SetName(LookColor.CpuLabel, brief);
        Check($"{name}: names given in it", Named(Next(name, look), called, look.HardwareNamed ? hardware : memory, brief) && Named(Next("Crisp", look), called, memory, brief));
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") is null && font != "Not a font") // the server that builds releases doesn't have all of Windows' fonts
            Check($"{name}: its font is here", new FontFamily(look.Text.Font).Name == look.Text.Font);
        var behind = look[LookColor.GridFill] ?? look[LookColor.Background]!.Value;
        Color Seen(LookColor color) => look.InEffect(color, minimal: true)!.Value; // its own, or the standard one where it has none
        foreach (var color in new[] { LookColor.GpuLabel, LookColor.RamLabel, LookColor.CpuLabel, LookColor.Low, LookColor.Medium, LookColor.High, LookColor.Fps, LookColor.StatusOptimal, LookColor.StatusMedium, LookColor.StatusHeavy, LookColor.StatusWarning })
            Check($"{name}: {color} can be read, contrast {Look.Contrast(Seen(color), behind):0.0}", Look.Contrast(Seen(color), behind) >= 4.5);
        using (var small = ReadyMade.Picture(name, 1.5f))
            Check($"{name}: a picture for the menu", small.Size == new Size(69, 30));
        bool models = name == ReadyMade.WithModels; // without the drives
        foreach (var some in new[] { Reading.All, Reading.All & ~(Reading.GpuMemory | Reading.RamMemory), Reading.GpuTemp | Reading.CpuTemp, Reading.GpuLoad | Reading.CpuLoad, Reading.RamFree, Reading.All & ~(Reading.GpuMemory | Reading.RamMemory | Reading.RamTemp), Reading.All | Reading.Extra })
        foreach (bool peaks in new[] { false, true })
        foreach (float scale in new[] { 1f, 1.5f })
        foreach (var picture in ReadyMade.HasPictures(name) ? pictures : live ? boards : [null!])
        foreach (int drives in models ? [0, 2] : ReadyMade.HasPictures(name) ? new[] { 0, 1, 2, 3, 4 } : live ? [0, 2] : [0]) // and a motherboard, if there are any
        {
            var own = new Look();
            own.Restore(profile);
            bool Shows(GridItem item) => item switch
            {
                GridItem.GpuTemp => (some & Reading.GpuTemp) != 0,
                GridItem.GpuTop => peaks && (some & Reading.GpuTemp) != 0,
                GridItem.GpuLoad => (some & Reading.GpuLoad) != 0,
                GridItem.GpuMemory => (some & Reading.GpuMemory) != 0,
                GridItem.GpuFree => (some & Reading.GpuFree) != 0,
                GridItem.RamTemp => (some & Reading.RamTemp) != 0,
                GridItem.RamTop => peaks && (some & Reading.RamTemp) != 0,
                GridItem.RamMemory => (some & Reading.RamMemory) != 0,
                GridItem.RamFree => (some & Reading.RamFree) != 0,
                GridItem.CpuTemp => (some & Reading.CpuTemp) != 0,
                GridItem.CpuTop => peaks && (some & Reading.CpuTemp) != 0,
                GridItem.CpuLoad => (some & Reading.CpuLoad) != 0,
                _ when PictureSet.PartOf(item) is not null => false,
                GridItem.Drive2Temp => false, // that one doesn't say how warm it is
                _ when Drives.Has(item) => Drives.Of(item) < drives,
                GridItem.BoardName => drives > 0,
                _ when Extras.Has(item) => (some & Extras.All.First(e => e.Box == item).Flag) != 0,
                _ => true,
            };
            ReadyMade.Arrange(name, own, Shows);
            Check($"{name} with {some}: it's arranged once", !ReadyMade.Arrange(name, own, Shows));
            // This one was chosen when MiniMon knew of no drives: it's as if it had been chosen now, and they look like the rest.
            var fresh = new Look();
            fresh.Restore(ReadyMade.Profile(name, own, Shows));
            Check($"{name} with {some}, {drives} drives: as if it had been chosen now", fresh.FontsKey == own.FontsKey && fresh.Grid.Key == own.Grid.Key);
            Check($"{name}, {drives} drives: their texts are like the graphics card's", live || Enumerable.Range(0, drives).All(i => own.TextOf(Drives.At(LookColor.Drive1Label, i)) == own.TextOf(LookColor.GpuLabel)
                && own.TextOf(Drives.At(LookColor.Drive1Temp, i)) == own.TextOf(LookColor.GpuTemp) && own.TextOf(Drives.At(LookColor.Drive1Load, i)) == own.TextOf(LookColor.GpuLoad) with { Size = 100 })
                && (drives == 0 || own.TextOf(LookColor.BoardLabel) == own.TextOf(LookColor.GpuLabel)));
            Check($"{name}, {drives} drives: nothing is saved for a drive that isn't there", !own.Save().Any(l => Enumerable.Range(drives, Drives.Most - drives).Any(i => l.Contains($"Text.Drive{i + 1}"))));
            foreach (var item in Enum.GetValues<GridItem>().Where(i => i is not (GridItem.GpuName or GridItem.RamName or GridItem.CpuName) && Drives.Kind(i) != GridItem.Drive1Used && Shows(i)))
                Check($"{name} with {some}, top {peaks}, {drives} drives: {item} has one place", !own.Grid.On // one without boxes
                    || Enumerable.Range(0, own.Grid.Rows).SelectMany(own.Grid.Boxes).Count(b => b.Items.Contains(item)) == ((live ? IsOnBoard(item) : item == GridItem.BoardName || models && Drives.Has(item)) ? 0 : 1)); // the motherboard has no values: it's only in the live one
            // Those with pictures show a load large where there's no temperature.
            Check($"{name} with {some}: what's large", new[] { (LookColor.GpuTemp, LookColor.GpuLoad, Reading.GpuTemp), (LookColor.CpuTemp, LookColor.CpuLoad, Reading.CpuTemp) }.All(p =>
                !ReadyMade.HasPictures(name) || own.TextOf(p.Item2).Size == ((some & p.Item3) != 0 ? 100 : own.TextOf(p.Item1).Size) && own.TextOf(p.Item1).Size > 150));
            var contents = withExtra with
            {
                Readings = some, Peaks = peaks, StatusMessage = "FEELSGOODMAN", Status = Status.Optimal, Pictures = picture is null ? null : picture with { Size = own.Pictures.Size },
                Names = own.HardwareNamed ? new PartNames("ASUS TUF Gaming GeForce RTX 4090 OG OC", "Corsair Vengeance RGB Pro SL DDR4", "Core i7-12700")
                {
                    Drives = PerDrive<string?>.Of(i => i < drives ? new[] { "WD_BLACK SN750 SE 1TB", "Crucial MX500 1TB", "Seagate BarraCuda 4TB", "ADATA XPG GAMMIX S70 BLADE 1TB" }[i] : null),
                    Board = drives > 0 ? "ASUS ROG STRIX B550-F GAMING (WI-FI)" : live ? "Motherboard" : null, // it's there even if Windows doesn't know which one it is
                } : default,
            };
            using var readout = new Readout(scale, false, contents, own);
            var areas = readout.TextAreas;
            string which = $"{name} with {some}, top {peaks}, {drives} drives, {scale}";
            if (live)
            {
                var its = readout.PictureAreas;
                Check($"{which}: one picture, as large as the look says, within the window and on nothing else", its.Count == 1 && its[0].Part == PicturePart.Board && its[0].Area.Size == picture!.Board.At(scale * own.TextSize / 100f * own.Pictures.Size / 100)
                    && new Rectangle(Point.Empty, readout.Size).Contains(its[0].Area) && !areas.Any(a => a.IntersectsWith(its[0].Area)));
                var sizes = Way.All(contents, own, 1, 0.75f, _ => true);
                Check($"{which}: it stays one in any window, and in a small one nothing goes", sizes.Count == 2 && sizes.All(w => w.Setup is null) && sizes[0].Less is null && sizes[1].Less is { Without: 0 });
                using var small = sizes[1].Make(sizes[1].LeastZoom, contents, own);
                using var smallest = sizes[0].Make(sizes[0].LeastZoom, contents, own);
                var (smallTexts, board) = (small.TextAreas, small.PictureAreas.Single().Area);
                Check($"{which}: it gets small ({small.Size}, before {smallest.Size})", sizes[1].Smallest == small.Size && small.Size.Width * small.Size.Height < smallest.Size.Width * smallest.Size.Height * 0.55f && Math.Abs(board.Width / (float)board.Height - its[0].Area.Width / (float)its[0].Area.Height) < 0.02f);
                Check($"{which}: all is there then, large enough, and nothing overlaps", smallTexts.Count == areas.Count && smallTexts.Min(a => a.Height) >= smallest.TextAreas.Min(a => a.Height) && smallTexts.Append(board).All(new Rectangle(Point.Empty, small.Size).Contains)
                    && !smallTexts.Any(board.IntersectsWith) && !smallTexts.Where((a, i) => smallTexts.Take(i).Any(b => Rectangle.Intersect(a, b) is { Width: > 1, Height: > 3 })).Any());
            }
            else if (picture is not null)
            {
                var its = readout.PictureAreas;
                bool Any(Reading readings) => (some & readings) != 0;
                var parts = new[] { (PicturePart.Gpu, Any(Reading.GpuTemp | Reading.GpuLoad | Reading.GpuMemory | Reading.GpuFree)), (PicturePart.Ram, Any(Reading.RamTemp | Reading.RamMemory | Reading.RamFree)), (PicturePart.Cpu, Any(Reading.CpuTemp | Reading.CpuLoad)) };
                var others = Enumerable.Range(0, models ? 0 : drives).Select(i => PicturePart.Drive1 + i);
                Check($"{which}: a picture of each part that's shown", its.Select(p => p.Part).SequenceEqual(parts.Where(p => p.Item2).Select(p => p.Item1).Concat(others)));
                // At most four are side by side, and as many below as above, or one fewer.
                var lines = its.GroupBy(p => areas.Where(a => a.Top >= p.Area.Bottom).Min(a => a.Top) / (int)(20 * scale)).Select(g => g.Count()).ToList();
                Check($"{which}: arranged {string.Join(" + ", lines)}", its.Count == 0 || lines[0] <= 4 && lines.Count == (its.Count > 4 ? 2 : 1) && lines[0] - lines[^1] is 0 or 1);
                Check($"{which}: as large as the look says, in its own shape", its.All(p => p.Area.Size == picture[p.Part].At(scale * own.TextSize / 100f * own.Pictures.Size / 100)));
                Check($"{which}: the pictures are within the window, and on nothing else", its.All(p => new Rectangle(Point.Empty, readout.Size).Contains(p.Area) && !areas.Any(a => a.IntersectsWith(p.Area)) && its.All(o => o == p || !o.Area.IntersectsWith(p.Area))));
                Check($"{which}: each is right above its name", its.All(p => areas.Any(a => a.Top >= p.Area.Bottom && a.Top - p.Area.Bottom < 30 * scale && Math.Abs(a.Left + a.Right - p.Area.Left - p.Area.Right) <= 4 * scale)));
            }
            Check($"{which}: within the window", areas.Count > 0 && areas.All(a => a.X >= 0 && a.Y >= 0 && a.Right <= readout.Size.Width && a.Bottom <= readout.Size.Height));
            for (int i = 0; i < areas.Count; i++)
                for (int j = i + 1; j < areas.Count; j++)
                    if (Rectangle.Intersect(areas[i], areas[j]) is { Width: > 1, Height: > 3 } both)
                        Check($"{which}: {areas[i]} and {areas[j]} overlap by {both.Size}", false);

            // In a window of another shape, the same parts are on one line, on more, or below each other.
            if (picture is null || picture != pictures[0] || peaks || scale != 1)
                continue;
            int count = readout.PictureAreas.Count;
            bool IsThere(GridItem item) => PictureSet.PartOf(item) is not null || Shows(item);
            var all = Way.All(contents, own, 1, 0.75f, IsThere);
            CheckSmall(which, all, contents, own, count);
            if (count > 0 && drives > 0)
            {
                // The user can add the motherboard.
                var more = new Look();
                more.Restore(own.Snapshot());
                more.Grid.SetPicture(GridItem.BoardPicture, true);
                CheckSmall($"{which} and the motherboard", Way.All(contents, more, 1, 0.75f, IsThere), contents, more, count + 1, added: true);
            }
            var ways = all.Where(w => w.Less is null).ToList();
            Check($"{which}: {string.Join(", ", ways.Select(w => w.Name))}", all.Select(w => w.Name).Distinct().Count() == all.Count
                && ways.Count == Enumerable.Range(1, Math.Max(count, 1)).Select(lines => (count + lines - 1) / lines).Distinct().Count());
            var texts = own.Grid.Rows > 0 ? Enumerable.Range(0, own.Grid.Rows).SelectMany(own.Grid.Boxes).SelectMany(b => b.Items).Where(IsThere).Order().ToList() : [];
            foreach (var way in ways.Skip(1))
            {
                using var other = way.Make(1, contents, own);
                var (its, texts1) = (other.PictureAreas, other.TextAreas);
                int lines = way.Name == "parts in a column" ? count : int.Parse(way.Name["parts in ".Length..]);
                var onEach = its.GroupBy(p => texts1.Where(a => a.Top >= p.Area.Bottom).Min(a => a.Top) / 20).Select(g => g.Count()).ToList();
                Check($"{which}, {way.Name}: {string.Join(" + ", onEach)}", its.Count == count && onEach.Count == lines && onEach.SkipLast(1).All(n => n == (count + lines - 1) / lines) && onEach[^1] <= onEach[0]);
                Check($"{which}, {way.Name}: the parts are in their order", its.OrderBy(p => texts1.Where(a => a.Top >= p.Area.Bottom).Min(a => a.Top) / 20).ThenBy(p => p.Area.Left).Select(p => p.Part)
                    .SequenceEqual(readout.PictureAreas.OrderBy(p => areas.Where(a => a.Top >= p.Area.Bottom).Min(a => a.Top) / 20).ThenBy(p => p.Area.Left).Select(p => p.Part)));
                Check($"{which}, {way.Name}: everything is there, once", texts1.Count == areas.Count && Enumerable.Range(0, way.Setup!.Rows).SelectMany(way.Setup.Boxes).SelectMany(b => b.Items).Order().SequenceEqual(texts));
                Check($"{which}, {way.Name}: each picture is right above its name, and on nothing else", its.All(p => texts1.Any(a => a.Top >= p.Area.Bottom && a.Top - p.Area.Bottom < 30 && Math.Abs(a.Left + a.Right - p.Area.Left - p.Area.Right) <= 4)
                    && !texts1.Any(a => a.IntersectsWith(p.Area)) && its.All(o => o == p || !o.Area.IntersectsWith(p.Area))));
                Check($"{which}, {way.Name}: within the window, and nothing overlaps", texts1.Concat(its.Select(p => p.Area)).All(new Rectangle(Point.Empty, other.Size).Contains)
                    && !texts1.Where((a, i) => texts1.Take(i).Any(b => Rectangle.Intersect(a, b) is { Width: > 1, Height: > 3 })).Any());
            }
            if (count > 1)
            {
                string In(int width, int height) => Way.BestIn(ways, new Size(width, height)).Name;
                Check($"{which}: on one line in a wide window, and below each other in a narrow one", In(6000, 300) == (count > 4 ? "parts in 1" : Way.Table) && In(250, 3000) == "parts in a column");
                Check($"{which}: as it is in the window it asks for", Way.BestIn(ways, readout.Size).Name == Way.Table);
            }
        }
    }

    // In a small window it makes do with less: first without names, then with one value for each part, and at last with nothing else.
    void CheckSmall(string which, List<Way> all, Contents contents, Look own, int count, bool added = false)
    {
        var levels = all.GroupBy(w => w.Less).ToList();
        Check($"{which}: without pictures there's nothing to do without", count > 0 || levels.Count == 1);
        if (count == 0)
            return;
        Check($"{which}: {string.Join(", ", levels.Select(l => l.Key?.Name ?? "all"))}", levels.Count == 4 && levels[0].Key is null && levels.Skip(1).All(l => l.Key is not null));
        using var most = levels[0].First().Make(0.75f, contents, own);
        int least = most.TextAreas.Min(a => a.Height), parts = most.PictureAreas.Count(p => p.Part != PicturePart.Board);
        for (int level = 1; level < levels.Count; level++)
        {
            var (its, before) = (levels[level].ToList(), levels[level - 1].ToList());
            int pictured = level == 1 ? count : parts;
            Check($"{which}: {string.Join(", ", its.Select(w => w.Name))}", its.Count - Enumerable.Range(1, pictured).Select(lines => (pictured + lines - 1) / lines).Distinct().Count() is int more && (more == 0 || more == 1 && added)); // a user's own arrangement is one more
            foreach (var way in its)
            {
                foreach (float zoom in new[] { way.LeastZoom, (way.LeastZoom + 1) / 2, 1 })
                {
                    using var readout = way.Make(zoom, contents, own);
                    var (pictures, texts) = (readout.PictureAreas, readout.TextAreas);
                    string where = $"{which},{way.Name} at {zoom}";
                    Check($"{where}: {pictures.Count} pictures", pictures.Count == pictured && pictures.Select(p => p.Part).Distinct().Count() == pictures.Count);
                    Check($"{where}: within the window, and nothing overlaps", texts.Concat(pictures.Select(p => p.Area)).All(new Rectangle(Point.Empty, readout.Size).Contains)
                        && !texts.Where((a, i) => texts.Take(i).Any(b => Rectangle.Intersect(a, b) is { Width: > 1, Height: > 3 })).Any()
                        && pictures.All(p => !texts.Any(p.Area.IntersectsWith) && pictures.All(o => o == p || !o.Area.IntersectsWith(p.Area))));
                    Check($"{where}: each picture but the motherboard's has a value right below it", pictures.Where(p => p.Part != PicturePart.Board).All(p => texts.Any(a => a.Top >= p.Area.Bottom && a.Top - p.Area.Bottom < 30 && a.Left < p.Area.Right && a.Right > p.Area.Left)));
                    Check($"{where}: its texts can be read ({texts.Min(a => a.Height)} px high)", texts.Min(a => a.Height) >= least);
                    if (level == 3)
                        Check($"{where}: one value for each", texts.Count == parts);
                    // The motherboard has no value: without its name it's in the middle beside the others. (Extra values are right below them, and would count as theirs.)
                    if (!contents.Readings.ToString().Contains("Extra") && pictures.FirstOrDefault(p => p.Part == PicturePart.Board).Area is { IsEmpty: false } board && pictures.Where(p => p.Part != PicturePart.Board && p.Area.Top < board.Bottom && p.Area.Bottom > board.Top).ToList() is { Count: > 0 } besides)
                    {
                        // The line begins where the highest picture does, and that may be the motherboard's: they all stand on the same line but for that one.
                        int top = Math.Min(besides.Min(p => p.Area.Top), besides.Max(p => p.Area.Bottom) - board.Height), low = texts.Where(t => besides.Exists(p => t.Top >= p.Area.Bottom && t.Top - p.Area.Bottom < 60 && t.Left < p.Area.Right && t.Right > p.Area.Left)).Max(t => t.Bottom);
                        Check($"{where}: the motherboard is in the middle ({board} in {top}-{low})", board.Top >= top - 2 && Math.Abs(board.Top + board.Bottom - top - low) / 2 <= 0.1 * (low - top) + 2);
                    }
                }
                // The text's size for an area is about right: then it's found in a few steps.
                var between = new Size((way.Smallest.Width + way.Base.Width) / 2, (way.Smallest.Height + way.Base.Height) / 2);
                using var fitted = way.Make(way.ZoomIn(between) * 0.94f, contents, own);
                Check($"{which},{way.Name}: {fitted.Size} in {between}", fitted.Size.Width <= between.Width && fitted.Size.Height <= between.Height && fitted.Size.Height > between.Height * 0.8f);
                Check($"{which},{way.Name}: it's shown in the smallest window it goes into", Way.BestIn(all, way.Smallest).Less == way.Less || all.TakeWhile(w => w.Less != way.Less).Any(w => w.Smallest.Width <= way.Smallest.Width && w.Smallest.Height <= way.Smallest.Height));
            }
            var (now, was) = (its.Select(w => w.Smallest).ToList(), before.Select(w => w.Smallest).ToList());
            Check($"{which},{its[0].Name}: smaller than what has more ({string.Join(" ", now)}, before {string.Join(" ", was)})", now.Min(s => s.Width) <= was.Min(s => s.Width) && now.Min(s => s.Height) < was.Min(s => s.Height) && Area(its) < Area(before));
        }
        static int Area(IEnumerable<Way> ways) => ways.Min(w => w.Smallest.Width * w.Smallest.Height);
        Check($"{which}: a lot smaller ({Area(levels[^1])} of {Area(levels[0])} pixels)", Area(levels[^1]) < Area(levels[0]) / 4 && Area(levels[1]) < Area(levels[0]) / 2);
        Check($"{which}: everything as long as there's room for it", levels[0].All(w => Way.BestIn(all, w.Smallest).Less is null) && Way.BestIn(all, new Size(3000, 2000)).Less is null);
        Check($"{which}: the least in the smallest window", Way.BestIn(all, new Size(20, 20)).Less == levels[^1].Key && Way.WithLeast(all).SequenceEqual(levels[^1]));
    }

    // What stands for a part on its own is the value that the user has made the largest, or its temperature.
    {
        var its = new Look();
        its.Restore(ReadyMade.Profile(ReadyMade.WithPictures, its));
        var contents = Contents.Everything with { Pictures = new PictureSet(new("g", 300, 130), new("r", 300, 130), new("c", 100, 110), 150) };
        Sparing Least() => Sparing.Of(its, contents, i => !Extras.Has(i) && !FrameSetup.IsOther(i) || i <= GridItem.CpuPicture && PictureSet.PartOf(i) is not null).Last();
        bool Keeps(params GridItem[] items) => items.All(i => !Least().LeavesOut(i));
        Check("small: the temperatures stay", Keeps(GridItem.GpuTemp, GridItem.RamTemp, GridItem.CpuTemp, GridItem.GpuPicture) && !Keeps(GridItem.GpuLoad) && !Keeps(GridItem.CpuLoad) && !Keeps(GridItem.RamFree) && !Keeps(GridItem.GpuName));
        its.SetText(LookColor.GpuLoad, TextLook.Default with { Size = 300 });
        Check("small: or what's larger", Keeps(GridItem.GpuLoad, GridItem.RamTemp) && !Keeps(GridItem.GpuTemp));
        contents = contents with { Pictures = contents.Pictures with { Gpu = default } };
        Check("small: without a picture, it keeps its name", Keeps(GridItem.GpuName, GridItem.GpuLoad) && !Keeps(GridItem.CpuName));
        Check("small: every value can stand for its part", Enum.GetValues<GridItem>().Where(i => FrameSetup.PartOf(i) is not null && Look.NameIn(i) is null && PictureSet.PartOf(i) is null && !i.ToString().EndsWith("Top"))
            .All(i => Sparing.MainText(i)?.ToString() == i.ToString()));
        its.Grid.Flow = false;
        Check("small: not where the user has placed the parts to stay", !Sparing.Of(its, contents, _ => true).Any());
    }

    // A MiniMon before 2.0, started in between, drops the settings it doesn't know. The design with pictures has them again at the next start.
    {
        var its = new Look();
        its.Restore(ReadyMade.Profile(ReadyMade.WithPictures, its));
        var (snapshot, was) = (its.Snapshot(), its.Pictures);
        (its.HardwareNamed, its.Pictures) = (false, PictureLook.Default);
        Check("Hardware has back what an older MiniMon dropped", ReadyMade.Arrange(ReadyMade.WithPictures, its, i => !Extras.Has(i) && !FrameSetup.IsOther(i)) && its.HardwareNamed && its.Pictures == was && its.Snapshot() == snapshot);
        var board = new Look();
        board.Restore(ReadyMade.Profile(ReadyMade.WithBoard, board));
        (snapshot, board.HardwareNamed, board.Board) = (board.Snapshot(), false, BoardLook.Default);
        Check("those with pictures are the first of the designs", ReadyMade.Names.Take(3).Select(n => n.Name).SequenceEqual(new[] { ReadyMade.WithPictures, ReadyMade.WithBoard, ReadyMade.WithModels }));
        // The one in 3D: models that turn by the load, the graphics card's with a thinner line, and all of that again as well.
        var turning = new Look();
        turning.Restore(ReadyMade.Profile(ReadyMade.WithModels, turning));
        var (all3D, card3D, before3D) = (turning.Pictures, turning.PictureOf(PicturePart.Gpu), turning.Snapshot());
        Check($"3D: models that turn by the load ({all3D.Save()})", all3D is { Shape: PictureShape.Model, ByLoad: true, OutlineByLoad: true, GlowByLoad: true, Outline: 2, Glow: 14, Size: 150 } && all3D.Moves
            && card3D == all3D with { Outline = 1, Glow = 10 } && !turning.HasOwnPicture(PicturePart.Ram) && !turning.HasOwnPicture(PicturePart.Cpu));
        (turning.HardwareNamed, turning.Pictures) = (false, PictureLook.Default);
        turning.SetPicture(PicturePart.Gpu, null);
        Check("3D has back what an older MiniMon dropped", ReadyMade.Arrange(ReadyMade.WithModels, turning, i => !Extras.Has(i) && !FrameSetup.IsOther(i)) && turning.Snapshot() == before3D);
        // The one that's a line is one when it's chosen, whatever the window was like; the others are as the window has them.
        var standard = new Look();
        standard.Restore(ReadyMade.Profile(ReadyMade.Standard, standard));
        Check("MiniMon standard: no boxes, one line, the texts close together", !standard.Grid.On && ReadyMade.WayOf(ReadyMade.Standard) == Way.Line && ReadyMade.WayOf("Crisp") is null && ReadyMade.WayOf(null) is null
            && standard is { TextSize: 150, BorderWidth: 1, Spacing: 35 } && standard[LookColor.Border] == Color.FromArgb(0xFF, 0x80, 0x00));
        // The plain look is in the menu, too, and it's another than that one, which a new MiniMon starts as.
        using (var plain = ReadyMade.Picture(null, 1))
            Check("the plain look has a picture for the menu, too", plain.Size == new Size(46, 20) && plain.GetPixel(3, 3).ToArgb() == Palette.Dark.Background.ToArgb());
        Check("and it's none of the designs", ReadyMade.Names.All(n => n.Name != ReadyMade.Plain) && ReadyMade.Profile(null, new Look()) != ReadyMade.Profile(ReadyMade.Standard, new Look()));
        Check("a new MiniMon starts as a design that's there", ReadyMade.Names.Count(n => n.Name == ReadyMade.Standard) == 1);
        Check("and so has the live board", ReadyMade.Arrange(ReadyMade.WithBoard, board, i => !Extras.Has(i) && !FrameSetup.IsOther(i)) && board.Board.Live && board.Snapshot() == snapshot);
        // What the user has changed on it stays, whichever design comes in between.
        board.Board = new BoardLook(true, false, 80, 0).With(BoardSpot.Fans, false);
        var between = new Look();
        between.Restore(ReadyMade.Profile("Crisp", board));
        board.Restore(ReadyMade.Profile(ReadyMade.WithBoard, between));
        Check($"the live board as the user has it: {board.Board}", board.Board == new BoardLook(true, false, 80, 0).With(BoardSpot.Fans, false));
        // It's kept that the parts rearrange themselves, in a place where older ones see nothing they'd misread.
        var saved = new Look();
        foreach (var line in its.Save())
            saved.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
        Check("that its parts rearrange themselves is kept", its.Grid.Flow && saved.Grid.Flow && saved.Grid.Key == its.Grid.Key && its.Save().Single(l => l.StartsWith("Look.GridStyle=")).Split('|').Length == 7);
        saved.Grid.Flow = false;
        Check("not unless that's wanted", Way.All(Contents.Everything, saved, 1, 0.75f, _ => true).Count == 1 && !new Look().Grid.Flow);
        // The user's own boxes: with two parts in one, there's no telling them apart, and they stay as they are.
        foreach (var (boxes, ways) in new[] { ("GpuName,RamName|CpuName/GpuTemp,RamTemp|CpuTemp", 1), ("GpuName|RamName|CpuName/GpuTemp|RamTemp|CpuTemp", 3), ("GpuName|GpuTemp/RamName|RamTemp/CpuName|CpuTemp", 3), ("GpuTemp|GpuName", 1) })
        {
            var mine = new Look();
            (mine.Grid.On, mine.Grid.Flow) = (true, true);
            mine.Grid.Use(boxes);
            mine.Grid.Flow = true;
            Check($"{boxes}: {ways} ways", Way.All(Contents.Everything, mine, 1, 0.75f, _ => true).Count == ways);
        }
    }

    Check("the standard status messages", new Look().Messages.SequenceEqual(new[] { "LOW LOAD", "MEDIUM LOAD", "HEAVY LOAD", "WARNING" }));
    // The word and a look for all of a part are kept.
    var kept = new Look { Spacing = 35, StatusLabel = new StatusLabel(true, "Now | then:", -12, 7) };
    kept.SetPartText(Part.Gpu, new TextLook { Size = 150 });
    var again = new Look();
    foreach (var line in kept.Save())
        again.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("the spacing is kept", again.Spacing == 35);
    var spaced = Moved(Part.Status, new Point(-120, 35));
    spaced.SetMove(Part.Gpu, new PointF(15.125f, 0));
    spaced.SetMove(Part.Network, new Point(-1900, 8));
    spaced.SetPartText(Part.Status, new TextLook { Size = 130 });
    var spaced2 = new Look();
    foreach (var line in spaced.Save())
        spaced2.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("where each component and the message are is kept", spaced2.MovesKey == spaced.MovesKey && spaced2.MoveOf(Part.Gpu) == new PointF(15.125f, 0) && spaced2.MoveOf(Part.Ram).IsEmpty && spaced2.MoveOf(Part.Network) == new Point(-Look.MaxMoveX, 8) && spaced2.MoveOf(Part.Status) == new Point(-120, 35));
    Check("a look for all status messages reaches each, and the label", spaced2.FontOf(LookColor.StatusWarning).Size == 130 && spaced2.FontOfWord(LookColor.StatusOptimal).Size == 130);
    spaced2.ResetPart(Part.Gpu);
    spaced2.ResetPart(Part.Network);
    spaced2.ResetPart(Part.Status);
    Check("reset, they're as before", spaced2.MovesKey.Length == 0);
    Check("the word beside the status message is kept", again.StatusLabel == kept.StatusLabel);
    var labeled = new Look();
    labeled[LookColor.StatusWord] = Color.Red;
    labeled.SetText(LookColor.StatusOptimal, new TextLook { Size = 150 });
    var label2 = new Look();
    foreach (var line in labeled.Save())
        label2.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("the label's own color is kept, and it's as large as the message", label2[LookColor.StatusWord] == Color.FromArgb(255, 0, 0) && label2.FontOfWord(LookColor.StatusOptimal).Size == 150 && new Look().InEffect(LookColor.StatusWord, true) is null);
    using (var alone = new Readout(1, true, Contents.Everything with { Without = ~Modules.Mask(Modules.Shown(ModuleId.StatusWord)), IsWord = true, StatusMessage = "Status:" }, new Look { StatusLabel = new StatusLabel(true, "Status:", 0, 0) { Beside = true } }))
        Check("the label's window has no label of its own, also while it's put back", !alone.IsEmpty && alone.TextAreas.Count == 1);
    Check("that word is released by default", again.IsReleased(ModuleId.StatusWord) && !new Look().IsReleased(ModuleId.StatusWord));
    again.Release(ModuleId.StatusWord, false);
    again.SetName(LookColor.GpuLabel, new NameLook(true, true, "A | B") { Hidden = true });
    var third = new Look();
    foreach (var line in again.Save())
        third.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("put back, it stays so", third.StatusLabel == again.StatusLabel && third.StatusLabel.On && !third.IsReleased(ModuleId.StatusWord));
    Check("a hidden name is kept", third.NameOf(LookColor.GpuLabel) == again.NameOf(LookColor.GpuLabel) && third.IsHiddenName(GridItem.GpuName) && !third.IsHiddenName(GridItem.RamName));
    Check("what's chosen for all of the GPU is kept, and used", again.PartTextOf(Part.Gpu).Size == 150 && again.FontsKey != new Look().FontsKey);
}

// Formats: no value is written wider than there's room for.
foreach (var what in Enum.GetValues<LookColor>())
for (int format = 0; format < ValueFormat.Examples(what).Length; format++)
{
    string widest = ValueFormat.Widest(what, format, largeMemory: false);
    foreach (bool fahrenheit in new[] { false, true })
    {
        View.Fahrenheit = fahrenheit;
        View.Formats = new Dictionary<LookColor, int> { [what] = format };
        for (int n = 0; n <= 100; n++)
        {
            float part = n + 0.44f > 100 ? 100 : n + 0.44f;
            // Drives of half a terabyte, two, four and 22.
            var drives = PerDrive<DriveReading>.Of(i => new[] { 476_940.0, 1_907_729, 3_815_447, 20_981_760 }[i] is var room ? new(part, part, room * n / 100, room) : default);
            var v = View.From(new Readings(part, part, 99.4 * 1024 * n / 100, 99.4 * 1024, part, part, 99.4 * 1024 * n / 100, 99.4 * 1024, part) with { Drives = drives }, new Peaks(part, part, part)) with { Fps = View.FpsOf(n * 9.98f) };
            var extra = Extras.Of(what);
            string text = (what switch
            {
                LookColor.GpuTemp => v.GpuTemp, LookColor.GpuLoad => v.GpuLoad, LookColor.GpuMemory => v.GpuMemory, LookColor.GpuFree => v.GpuFree,
                LookColor.RamTemp => v.RamTemp, LookColor.RamMemory => v.RamMemory, LookColor.RamFree => v.RamFree,
                LookColor.CpuTemp => v.CpuTemp, LookColor.CpuLoad => v.CpuLoad, LookColor.TopTemp => v.GpuPeak,
                _ when Drives.Has(what) => v.Drives[Drives.Of(what)] is var d && Drives.Kind(what) switch { LookColor.Drive1Temp => d.Temp, LookColor.Drive1Load => d.Load, LookColor.Drive1Used => d.Used, _ => d.Free } is var shown ? shown : default,
                _ => extra is null ? v.Fps : Extras.Show(extra, extra.Widest * n / 100, null, format),
            }).Text;
            if (text.Length == 0 || text.Length > widest.Length)
            {
                Check($"{what} written as \"{text}\", but there's room for \"{widest}\"", false);
                break;
            }
        }
    }
}
View.Fahrenheit = false;
View.Formats = new Dictionary<LookColor, int>();

// Colors that adapt: readable over anything, and unchanged where they already are.
foreach (var text in new[] { Palette.Dark.Cool, Palette.Dark.Warm, Palette.Dark.Hot, Palette.Dark.Gpu })
for (int gray = 0; gray < 256; gray += 5)
{
    var behind = Color.FromArgb(gray, gray, gray);
    var adapted = Backdrop.Readable(text, behind);
    Check($"{Look.ToHex(text)} over {Look.ToHex(behind)} became {Look.ToHex(adapted)}", Look.Contrast(adapted, behind) >= Math.Max(3, Math.Min(Look.Contrast(text, behind), 5.5)));
}

// Windows snapped together and dragged as one land as the one nearest another would; one that's
// freed goes the shortest way out, a gap from all the others.
{
    var screen = new Rectangle(-2000, -2000, 6000, 6000);
    var group = Snapping.MoveGroup(new[] { new Rectangle(0, 0, 100, 30), new Rectangle(0, 30, 100, 26) }, new[] { new Rectangle(105, 31, 50, 26) }, 10);
    Check($"a group snapped by {group}, not 5,1", group == new Size(5, 1));
    var freed = Snapping.Free(new Rectangle(0, 30, 100, 26), new[] { new Rectangle(0, 0, 200, 30) }, screen, 16);
    Check($"one below was freed to {freed}, not 0,46", freed == new Point(0, 46));
    var between = Snapping.Free(new Rectangle(100, 0, 50, 30), new[] { new Rectangle(0, 0, 100, 30), new Rectangle(150, 0, 100, 30) }, screen, 16);
    Check($"one between two was freed to {between}, not 100,-46", between == new Point(100, -46));
    var atTop = Snapping.Free(new Rectangle(0, 0, 100, 26), new[] { new Rectangle(0, 26, 200, 30) }, new Rectangle(0, 0, 1000, 1000), 16);
    Check($"one at the top of the screen was freed to {atTop}, not 0,72 (down past the other, not up off the screen)", atTop == new Point(0, 72));
}

// Automatic colors: off for all, or for one; a color of its own still wins, and "—" stays gray.
{
    var all = new Look { AutoColors = false };
    var one = new Look();
    one.SetFixed(LookColor.CpuLoad, true);
    one[LookColor.GpuTemp] = Color.FromArgb(0xFF, 0x00, 0xFF);
    var dark = Palette.Dark;
    Check("automatic colors off: a value isn't red", all.ColorOf(LookColor.GpuTemp, Tone.Hot, dark) == dark.Normal && all.InEffect(LookColor.GpuTemp, true) == dark.Normal);
    Check("automatic colors off for CPU load only", one.ColorOf(LookColor.CpuLoad, Tone.Hot, dark) == dark.Normal && one.ColorOf(LookColor.GpuLoad, Tone.Hot, dark) == dark.Hot && one.InEffect(LookColor.GpuLoad, true) is null);
    Check("a color of its own", one.ColorOf(LookColor.GpuTemp, Tone.Cool, dark) == Color.FromArgb(0xFF, 0x00, 0xFF));
    Check("top temperatures and missing values keep theirs", all.ColorOf(LookColor.TopTemp, Tone.Peak, dark) == dark.Peak && all.ColorOf(LookColor.GpuTemp, Tone.Missing, dark) == dark.Missing);
    var back = new Look();
    foreach (var line in one.Save().Append("Look.AutoColors=False"))
        back.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("automatic colors are saved", !back.AutoColors && back.IsFixed(LookColor.CpuLoad) && !back.IsFixed(LookColor.GpuLoad));
}

// Modules snapped together have one frame around them: none where they touch, and no gap at the corners.
{
    var wide = new Rectangle(0, 0, 200, 30);
    var below = new Rectangle(0, 30, 100, 26);
    var touching = Snapping.Touching(below, new[] { wide });
    Check($"where one below touches: {string.Join(", ", touching)}", touching.Count == 1 && touching[0] == (Side.Top, 0, 100));
    using var picture = new Bitmap(220, 70);
    using (var g = Graphics.FromImage(picture))
    {
        g.Clear(Color.Black);
        foreach (var (window, other) in new[] { (wide, below), (below, wide) })
        {
            var open = Snapping.Touching(window, new[] { other }).Select(t => (t.Side, t.From - (t.Side is Side.Top or Side.Bottom ? window.X : window.Y), t.To - (t.Side is Side.Top or Side.Bottom ? window.X : window.Y))).ToList();
            var state = g.Save();
            g.TranslateTransform(window.X, window.Y);
            g.SetClip(new Rectangle(0, 0, window.Width, window.Height));
            Chrome.PaintFrame(g, new Rectangle(0, 0, window.Width, window.Height), 1, Color.White, 0, open);
            g.Restore(state);
        }
    }
    bool Line(int x, int y) => picture.GetPixel(x, y).R > 128;
    Check("no frame between modules that touch", !Line(50, 29) && !Line(50, 30));
    Check("the frame goes on where they don't touch", Line(150, 29) && Line(199, 15));
    Check("one line down the left side of both", Enumerable.Range(0, 56).All(y => Line(0, y)));
    Check("the inner corner is closed", Line(99, 29) && Enumerable.Range(30, 26).All(y => Line(99, y)) && Line(50, 55));

    // Three that meet in a T: two side by side on top of a wide one. Nothing at all where they meet.
    var left = new Rectangle(0, 0, 100, 30);
    var right = new Rectangle(100, 0, 100, 30);
    var under = new Rectangle(0, 30, 200, 26);
    using var t = new Bitmap(220, 70);
    using (var g = Graphics.FromImage(t))
    {
        g.Clear(Color.Black);
        var all = new[] { left, right, under };
        foreach (var window in all)
        {
            var open = Snapping.Touching(window, all.Where(o => o != window)).Select(o => (o.Side, o.From - (o.Side is Side.Top or Side.Bottom ? window.X : window.Y), o.To - (o.Side is Side.Top or Side.Bottom ? window.X : window.Y))).ToList();
            var state = g.Save();
            g.TranslateTransform(window.X, window.Y);
            g.SetClip(new Rectangle(0, 0, window.Width, window.Height));
            Chrome.PaintFrame(g, new Rectangle(0, 0, window.Width, window.Height), 2, Color.White, 0, open);
            g.Restore(state);
        }
    }
    bool At(int x, int y) => t.GetPixel(x, y).R > 128;
    var inside = Enumerable.Range(2, 196).SelectMany(x => Enumerable.Range(2, 52).Select(y => (x, y))).Where(p => At(p.x, p.y)).ToList();
    Check($"nothing inside three modules that meet in a T ({inside.Count} px, first at {inside.FirstOrDefault()})", inside.Count == 0);
    Check("one frame around the T", Enumerable.Range(0, 200).All(x => At(x, 0) && At(x, 55)) && Enumerable.Range(0, 56).All(y => At(0, y) && At(199, y)));
}

// Updates: what GitHub says about a release, and the download checked against it.
{
    using var json = System.Text.Json.JsonDocument.Parse("""
        {"tag_name":"v9.8.7","name":"MiniMon 9.8.7","html_url":"https://github.com/valbergProd/MiniMon/releases/tag/v9.8.7",
         "body":"## What's new\n\n![Picture](x.png)\n\n- **Modules:** move as one. [More](#a)\n\n## Download\n\nGet it.",
         "assets":[{"name":"admin-shortcut.ps1","size":1,"browser_download_url":"https://github.com/valbergProd/MiniMon/releases/download/v9.8.7/admin-shortcut.ps1"},
                   {"name":"MiniMon.exe","size":5906348,"digest":"sha256:ABCDEF","browser_download_url":"https://github.com/valbergProd/MiniMon/releases/download/v9.8.7/MiniMon.exe"}]}
        """);
    var release = Updates.Parse(json.RootElement);
    Check($"a release read as {release}", release.Version == new Version(9, 8, 7) && release.ExeSize == 5906348 && release.ExeSha256 == "abcdef"
        && release.ExeUrl == "https://github.com/valbergProd/MiniMon/releases/download/v9.8.7/MiniMon.exe" && release.Version > Updates.Current);
    string notes = Updates.PlainNotes(release.Notes);
    Check($"release notes as plain text: \"{notes.Replace("\r\n", " | ")}\"", notes == "What's new\r\n\r\n• Modules: move as one. More");
    string file = Path.GetTempFileName();
    File.WriteAllBytes(file, new byte[100]);
    bool refused;
    try { Updates.Verify(file, release); refused = false; } catch (InvalidDataException) { refused = true; }
    Check("a download that isn't the release is refused", refused);
    File.Delete(file);

    // Which .NET it needs: in the release's text, as tools\next-release.ps1 ends it, and in the exe's description (MiniMon.csproj).
    Check("a release that doesn't say which .NET it needs", release.Needs is null && Updates.NeedsIn(null) is null);
    using var later = System.Text.Json.JsonDocument.Parse("""
        {"tag_name":"v9.9.0","body":"## What's new\n\n- 9.8 said: Needs .NET 8.0 or newer.\n\n## Download\n\n**[MiniMonSetup.exe](x)** installs MiniMon.\n\nNeeds .NET 12.0 or newer: the installer gets it if it's missing.\n"}
        """);
    Check("a release that needs .NET 12", Updates.Parse(later.RootElement).Needs == new Version(12, 0));
    Check("an exe that needs .NET 8", Updates.NeedsIn("Tiny GPU/CPU/RAM temperature monitor. Needs .NET 8.0 or newer.") == new Version(8, 0));

    // Which .NET there is: not a preview, nor what's left of one that's been removed.
    var runtimes = Directory.CreateTempSubdirectory();
    foreach (var name in new[] { "8.0.34", "10.0.2", "10.0.16", "11.0.0-rc.1.26000.1", "12.0.0" })
    {
        string folder = runtimes.CreateSubdirectory(name).FullName;
        if (name != "12.0.0")
            File.WriteAllText(Path.Combine(folder, "Microsoft.WindowsDesktop.App.deps.json"), "{}");
    }
    var newest = DotNet.NewestIn(runtimes.FullName, new Version(8, 0, 34));
    Check($"the newest .NET is {newest}", newest == new Version(10, 0, 16));
    runtimes.Delete(recursive: true);
    Check("the .NET that runs is there in any case", DotNet.NewestIn(runtimes.FullName, new Version(8, 0, 34)) == new Version(8, 0, 34));
    Check($"this PC's newest .NET is {DotNet.Newest}, and {Environment.Version} runs", DotNet.Newest == Environment.Version);
}

// Any shape of window: the texts stay inside it and apart from each other, however they're arranged,
// and they use the room there is.
{
    var usual = new Contents(Reading.All & ~Reading.RamTemp, Peaks: false, Fps: false, LargeMemory: false, "FEELSGOODMAN", Status.Medium);
    var look = new Look();
    foreach (var (what, contents) in new[] { ("the usual", usual), ("everything", Contents.Everything with { LargeMemory = false }), ("temperatures", usual with { Readings = Reading.GpuTemp | Reading.CpuTemp, StatusMessage = null, Status = Status.None }) })
    {
        bool Shown(GridItem item) => item switch
        {
            GridItem.GpuName or GridItem.RamName or GridItem.CpuName => true,
            GridItem.GpuTop or GridItem.RamTop or GridItem.CpuTop => contents.Peaks,
            GridItem.Fps => contents.Fps,
            GridItem.Status => contents.StatusMessage is not null,
            _ => (contents.Readings & Enum.Parse<Reading>(item.ToString())) != 0,
        };
        var ways = Way.All(contents, look, 1, 0.6f, Shown);
        foreach (var area in new[] { new Size(600, 930), new Size(600, 480), new Size(600, 230), new Size(290, 690), new Size(390, 390), new Size(880, 280), new Size(1180, 180), new Size(1180, 40) })
        {
            foreach (var way in ways)
            {
                using var readout = way.Make(Math.Max(0.6f, way.ZoomIn(area) * 0.95f), contents, look);
                if (readout.Size.Width > area.Width || readout.Size.Height > area.Height)
                    continue; // not one for this shape
                readout.SpreadTo(area);
                var texts = readout.TextAreas;
                var all = new Rectangle(Point.Empty, readout.Extent);
                Check($"{what} as {way.Name} in {area}: takes {readout.Extent}", readout.Extent.Width <= area.Width && readout.Extent.Height <= area.Height && texts.All(all.Contains));
                for (int i = 0; i < texts.Count; i++)
                    Check($"{what} as {way.Name} in {area}: {texts[i]} over another", texts.Skip(i + 1).All(t => !t.IntersectsWith(texts[i])));
            }
        }
        // A tall window used to keep the table's small text in the middle.
        var tall = new Size(600, 930);
        Check($"{what}: {Way.BestIn(ways, tall).Name} has larger text than the table in a tall window", Way.BestIn(ways, tall).ZoomIn(tall) > (what == "temperatures" ? 1.2f : 1.8f) * ways[0].ZoomIn(tall)); // two short rows are narrow anyway
        Check($"{what}: the table in its own shape", Way.BestIn(ways, ways[0].Base).Name == Way.Table);
        Check($"{what}: one line in its own shape", Way.BestIn(ways, ways[1].Base).Name == Way.Line);
    }
}
// Pictures of the hardware: each finds a place in any frame setup, and leaves the setup as it was when it goes. Their look is kept.
{
    GridItem[] all = [GridItem.GpuPicture, GridItem.RamPicture, GridItem.CpuPicture], disks = [GridItem.Drive1Picture, GridItem.Drive2Picture, GridItem.Drive4Picture, GridItem.BoardPicture];
    foreach (var (name, boxes) in FrameSetup.Presets)
    foreach (var some in new[] { all, all.Reverse().ToArray(), [GridItem.GpuPicture], [GridItem.RamPicture], [GridItem.CpuPicture], [GridItem.Drive1Picture], [GridItem.BoardPicture], disks, [.. disks, .. all] })
    {
        var look = new Look();
        look.Grid.On = true;
        look.Grid.Use(boxes);
        string before = look.Grid.Key;
        var was = Enumerable.Range(0, look.Grid.Rows).SelectMany(look.Grid.Boxes).SelectMany(b => b.Items).ToList();
        foreach (var picture in some)
            look.Grid.SetPicture(picture, true);
        var now = Enumerable.Range(0, look.Grid.Rows).SelectMany(look.Grid.Boxes).SelectMany(b => b.Items).ToList();
        Check($"{name} with {string.Join(", ", some)}: each has one place, and nothing else is gone", some.All(p => now.Count(i => i == p) == 1) && now.Except(some).Where(i => !FrameSetup.IsOther(i)).Order().SequenceEqual(was.Order()));
        // A drive's values and its name come with its picture, and only those.
        var brought = now.Where(FrameSetup.IsOther).Except(some).ToList();
        Check($"{name} with {string.Join(", ", some)}: what comes with a drive's", brought.Count == some.Sum(p => Drives.Has(p) ? 4 : p == GridItem.BoardPicture ? 1 : 0) && brought.All(i => some.Any(p => FrameSetup.IsOther(p) && look.Grid.BoxOf(p) == look.Grid.BoxOf(i))));
        string with = look.Grid.Key;
        foreach (var picture in some)
            look.Grid.SetPicture(picture, true);
        Check($"{name}: once is enough", look.Grid.Key == with);
        foreach (var picture in some)
            look.Grid.SetPicture(picture, false);
        Check($"{name} with {string.Join(", ", some)}, and without again: it's as it was", look.Grid.Key == before);
    }
    var none = new Look();
    none.Grid.SetPicture(GridItem.CpuPicture, true);
    // In the one with pictures a name is moved like any other, and how full a drive is has colors of its own: up to 80 % it's fine.
    foreach (var (part, what) in new[] { (Part.Drive2, LookColor.Drive2Label), (Part.Board, LookColor.BoardLabel) })
    {
        Readout With(PointF move)
        {
            var its = new Look();
            its.Restore(ReadyMade.Profile(ReadyMade.WithPictures, its, i => !Extras.Has(i) && PictureSet.PartOf(i) is null && !(Drives.Has(i) && Drives.Of(i) > 1)));
            if (part == Part.Board)
                its.Grid.SetPicture(GridItem.BoardPicture, true); // only there if the user adds it
            its.SetMove(part, move);
            return new Readout(1, false, Contents.Everything with { Pictures = new PictureSet(new("", 100, 50), new("", 100, 50), new("", 100, 50), its.Pictures.Size), Names = new PartNames("GPU", "RAM", "CPU") { Drives = new("SSD C:", "SSD D:", null, null), Board = "Motherboard" } }, its);
        }
        using var unmoved = With(default);
        using var there = With(new PointF(30, 0));
        var changed = unmoved.TextAreas.Zip(there.TextAreas).Where(t => t.First != t.Second).ToList();
        Check($"{part}: only its name is moved, by {string.Join(", ", changed.Select(c => c.Second.X - c.First.X))}", unmoved.TextAreas.Count == there.TextAreas.Count && changed is [var (old, now)] && now == old with { X = old.X + 30 });
    }
    Check("how full a drive is", View.Fullness(79) == Tone.Cool && View.Fullness(80) == Tone.Warm && View.Fullness(89) == Tone.Warm && View.Fullness(90) == Tone.Hot);
    // What's chosen for them is kept.
    var disk = new Look();
    disk[LookColor.Drive3Free] = Color.Red;
    disk.SetText(LookColor.BoardLabel, new TextLook { Size = 140 });
    disk.SetName(LookColor.Drive1Label, new NameLook(true, false, "Games") { Hidden = true });
    disk.SetFormat(LookColor.Drive4Used, 1);
    disk.SetMove(Part.Board, new PointF(12, -3));
    var kept = new Look();
    foreach (var line in disk.Save())
        kept.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("what's chosen for the drives and the motherboard is kept", kept[LookColor.Drive3Free] == Color.FromArgb(255, 0, 0) && kept[LookColor.Drive2Free] is null && kept.TextOf(LookColor.BoardLabel).Size == 140
        && kept.NameOf(LookColor.Drive1Label) == disk.NameOf(LookColor.Drive1Label) && kept.IsHiddenName(GridItem.Drive1Name) && !kept.IsHiddenName(GridItem.Drive2Name) && kept.FormatOf(LookColor.Drive4Used) == 1 && kept.MoveOf(Part.Board) == new PointF(12, -3)
        && kept.Snapshot() == disk.Snapshot());
    Check("without a frame setup, a picture brings one", none.Grid.On && none.Grid.BoxOf(GridItem.CpuPicture) is not null && none.Grid.BoxOf(GridItem.GpuTemp) is not null);

    var own = new Look { Pictures = new PictureLook(230, PictureColor.Load, Fill: false, Strength: 35, Released: true) };
    var saved = new Look();
    foreach (var line in own.Save())
        saved.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("the pictures' look is kept", saved.Pictures == own.Pictures && !new Look().Save().Any(l => l.StartsWith("Look.Pictures")));
    Check("a strange one is the standard one", PictureLook.Parse("") == PictureLook.Default && PictureLook.Parse("x|Purple|maybe|-5|?") == PictureLook.Default with { Strength = PictureLook.MinStrength } && PictureLook.Parse("9999").Size == PictureLook.MaxSize);

    // All of a look, a part's own, and what both take in the window.
    var complete = new PictureLook(80, PictureColor.Fixed, Fill: false, Strength: 55, Released: true)
    {
        Tint = Color.FromArgb(1, 2, 3), Outline = 3, OutlineColor = Color.FromArgb(200, 100, 50), Glow = 22, GlowStrength = 45, GlowColor = Color.FromArgb(9, 99, 199),
        Shape = PictureShape.Solid, Turn = -170, Tilt = 88, Roll = 33, Speed = -44, Random = true, ByLoad = true, LoadSpeed = 55, FillModel = true, OutlineByLoad = true, GlowByLoad = true,
    };
    Check("all of a picture's look is kept", PictureLook.Parse(complete.Save()) == complete);
    foreach (var one in new[] { complete with { Tint = null, GlowColor = null }, PictureLook.Default with { Glow = 1 }, PictureLook.Default with { Shape = PictureShape.Model }, PictureLook.Default with { Speed = 0 }, PictureLook.Default with { ByLoad = true }, PictureLook.Default with { FillModel = true }, PictureLook.Default with { OutlineByLoad = true }, PictureLook.Default with { GlowByLoad = true }, PictureLook.Default with { LoadSpeed = -12 }, PictureLook.Default with { OutlineColor = Color.FromArgb(0, 0, 0) } })
        Check($"so is each thing in it: {one.Save()}", PictureLook.Parse(one.Save()) == one);
    Check("what's not used isn't written", PictureLook.Default.Save().Count(c => c == '|') == 4 && PictureLook.Parse("230|Load|False|35|True") == own.Pictures);
    Check("nothing goes beyond its limits", PictureLook.Parse("100|None|True|70|False|x|99||99|900||Ball|999|-999|999|999|maybe|perhaps|-999") is { Outline: PictureLook.MaxOutline, Glow: PictureLook.MaxGlow, GlowStrength: 100, Shape: PictureShape.Flat, Turn: 180, Tilt: -90, Roll: 180, Speed: PictureLook.MaxSpeed, Random: false, ByLoad: false, LoadSpeed: -PictureLook.MaxSpeed, Tint: null });
    Check("one from before the speed by load is as it was", PictureLook.Parse("80|Load|True|70|False||0||0|70||Model|-28|14|0|12|True") is { Speed: 12, Random: true, ByLoad: false, LoadSpeed: 30, FillModel: false, OutlineByLoad: false, GlowByLoad: false });
    own.SetPicture(PicturePart.Gpu, complete);
    own.SetPicture(PicturePart.Drive2, own.Pictures with { Size = 60 });
    own.SetPicture(PicturePart.Cpu, own.Pictures);
    Check("a part can have a look of its own, and the others don't", own.PictureOf(PicturePart.Gpu) == complete && own.PictureOf(PicturePart.Ram) == own.Pictures && own.HasOwnPicture(PicturePart.Drive2) && !own.HasOwnPicture(PicturePart.Cpu));
    var again = new Look();
    foreach (var line in own.Save())
        again.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("that's kept", Enum.GetValues<PicturePart>().All(p => again.PictureOf(p) == own.PictureOf(p) && again.HasOwnPicture(p) == own.HasOwnPicture(p)) && again.Snapshot() == own.Snapshot());
    own.ChangePictures(p => p with { Glow = 7 });
    Check("a change to all is one to those, too, and only of that", own.Pictures.Glow == 7 && own.PictureOf(PicturePart.Gpu) == complete with { Glow = 7 } && own.PictureOf(PicturePart.Drive2).Size == 60);
    own.ChangePictures(p => p with { Size = 90 });
    own.SetPicture(PicturePart.Gpu, null);
    Check("one that's the same as all has none", !own.HasOwnPicture(PicturePart.Drive2) && !own.HasOwnPicture(PicturePart.Gpu) && !own.Save().Any(l => l.StartsWith("Look.Picture.")));
    var set = new PictureSet(new ShownPicture("a", 150, 50) { Percent = 200, Around = 10 }, new ShownPicture("b", 150, 50), default, 100);
    Check("each takes the room of its own size, and that around it", set.RoomFor(PicturePart.Gpu, 1) == new Size(320, 120) && set.RoomFor(PicturePart.Ram, 1) == new Size(150, 50) && set.RoomFor(PicturePart.Cpu, 1).IsEmpty && (set with { Most = 50 }).RoomFor(PicturePart.Gpu, 2) == new Size(190, 90));
    Check("a picture is as large as goes into its room", new ShownPicture("", 1000, 100).At(1) == new Size(150, 15) && new ShownPicture("", 100, 1000).At(2) == new Size(17, 168) && new ShownPicture("", 0, 5).At(1).IsEmpty);
}

// The outline is where the background is, however large that is made; its own pixels come on top.
foreach (int thick in new[] { 1, 4, 20 })
foreach (float dpi in new[] { 1f, 1.5f })
foreach (var background in new[] { default, new Edges(0, -10, 0, -4), new Edges(30, 5, 7, 60) })
{
    var look = new Look { BorderWidth = thick, BackgroundEdges = background };
    var window = new Size(700, 220);
    Check($"the outline of {thick} px follows the background {background.Save()}", Chrome.Frame(look, true, dpi, window) == Chrome.Background(look, true, dpi, window));
    look.FrameEdges = new Edges(3, 3, 3, 3);
    var saved = new Look();
    foreach (var line in look.Save())
        saved.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("the outline's own pixels are kept", saved.FrameEdges == look.FrameEdges && saved.BackgroundEdges == background);
}
var older = new Look();
older.Load("Look.BackgroundEdges", "0|-10|0|-4");
older.Load("Look.FrameEdges", "0|-11|7|-11");
Check("an outline from before 1.8.3 follows the background", older.FrameEdges == default);

// Where the dividers are: the user's own choice of places is kept, and comes before the standard.
{
    var look = new Look();
    Check("no choice to begin with", look.DividerBefore(LookColor.GpuTemp) is null && !look.Save().Any(l => l.StartsWith("Look.DividersAt")));
    look.SetDividerBefore(LookColor.GpuTemp, true);
    look.SetDividerBefore(LookColor.CpuLabel, false);
    look.SetDividerBefore(LookColor.StatusHeavy, false);
    var saved = new Look();
    foreach (var line in look.Save())
        saved.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
    Check("divider places kept", saved.DividersKey == look.DividersKey && saved.DividerBefore(LookColor.GpuTemp) == true && saved.DividerBefore(LookColor.CpuLabel) == false && saved.DividerBefore(LookColor.StatusOptimal) == false);
    saved.Load("Look.DividersAt", "+GpuLoad,nonsense,-,+999,-RamLabel");
    Check("divider places read", saved.DividersKey.EndsWith("-RamLabel") && saved.DividerBefore(LookColor.GpuLoad) == true && saved.DividerBefore(LookColor.GpuTemp) is null);
    saved.ResetDividers();
    Check("divider places reset", saved.DividersKey == new Look().DividersKey);
}

// Dividers: every style can be drawn at any size, stays in its place, and has the room it needs.
foreach (var about in DividerLook.Styles)
{
    foreach (var (width, height) in new[] { (1, 1), (1, 200), (2, 4), (60, 4), (60, 200), (about.Width, 23), (about.Width, 90) })
    foreach (bool own in new[] { false, true })
    {
        using var bitmap = new Bitmap(width + 40, height + 40);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Black);
        DividerPainter.Paint(g, new Rectangle(20, 20, width, height), about.Style, about.Color ?? Color.White, own, index: height % 2);
        bool drawn = false, outside = false;
        for (int px = 0; px < bitmap.Width; px++)
        for (int py = 0; py < bitmap.Height; py++)
        {
            if (bitmap.GetPixel(px, py) is not { R: 0, G: 0, B: 0 })
                (drawn, outside) = (true, outside || width >= 8 && height >= 20 && (px < 18 || px > width + 21 || py < 18 || py > height + 21));
        }
        Check($"divider {about.Name} {width}x{height}: drawn, in its place", drawn == (about.Style != DividerStyle.None) && !outside);
    }
    foreach (int height in new[] { 0, 4, 40, 200 })
    foreach (var background in new[] { default, new Edges(0, -10, 0, -4), new Edges(5, 30, 5, 2), new Edges(0, -50, 0, 60) })
    {
        var look = new Look { Divider = new DividerLook(about.Style, about.Width, height), BackgroundEdges = background };
        var room = Chrome.Around(look, minimal: true, 1);
        var content = new Rectangle(room.Left, room.Top, 300, 37);
        var at = look.Divider.Place(new Rectangle(100, content.Top + 7, about.Width, 23), new DividerRoom(content, background, content, 1));
        Check($"divider {about.Name}, {height} px, background {background.Save()}: room for it", about.Style == DividerStyle.None || at.Top >= 0 && at.Bottom <= content.Bottom + room.Bottom && at.Height >= 1 && (height == 0 || at.Height == height));
        var kept = new Look();
        foreach (var line in look.Save())
            kept.Load(line.Split('=', 2)[0], line.Split('=', 2)[1]);
        Check($"divider {about.Name}, {height} px, is kept", kept.Divider == look.Divider);
    }
}
Check("a strange divider is the standard one", DividerLook.Parse("Nothing|x") == DividerLook.Default && DividerLook.Parse("Gem|999|1") == new DividerLook(DividerStyle.Gem, DividerLook.MaxWidth, DividerLook.MinHeight));

Console.WriteLine("modules, snapping, graphs, formats, colors, frames, pictures, updates and window shapes checked");

Console.WriteLine(ok ? "RESULT: all columns fit" : "RESULT: overlap or overflow");
return ok ? 0 : 1;

static Bitmap Render(Readout readout, View v, Palette palette, int margin)
{
    var bmp = new Bitmap(readout.Size.Width + 2 * margin, readout.Size.Height + 2 * margin);
    using var g = Graphics.FromImage(bmp);
    g.Clear(palette.Background);
    readout.Paint(g, new Point(margin, margin), v, palette);
    return bmp;
}

static (int Left, int Right, bool[,] Mask) Ink(Readout readout, View v, Palette palette, int margin, bool[,]? exclude = null)
{
    using var bmp = Render(readout, v, palette, margin);
    var face = palette.Background.ToArgb();
    var mask = new bool[bmp.Width, bmp.Height];
    int left = int.MaxValue, right = int.MinValue;
    for (int x = 0; x < bmp.Width; x++)
        for (int y = 0; y < bmp.Height; y++)
        {
            if (bmp.GetPixel(x, y).ToArgb() == face) continue;
            mask[x, y] = true;
            if (exclude is not null && exclude[x, y]) continue;
            left = Math.Min(left, x);
            right = Math.Max(right, x + 1);
        }
    return (left, right, mask);
}
