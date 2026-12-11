using System.Drawing.Imaging;
using MiniMon;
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
int combinations = 0;
foreach (bool oneLine in new[] { false, true })
foreach (bool withFps in new[] { false, true })
foreach (var reading in Enum.GetValues<Reading>().Where(r => r is not (Reading.None or Reading.All)))
foreach (var left in new[] { reading, Reading.All & ~reading })
{
    using var some = new Readout(1, oneLine, Contents.Everything with { Readings = left, Fps = withFps });
    using var all = new Readout(1, oneLine, Contents.Everything with { Fps = withFps });
    var ink = Ink(some, full with { GpuFree = mostFree.GpuFree, RamFree = mostFree.RamFree, Fps = withFps ? View.FpsOf(999) : b }, Palette.Dark, 20);
    bool pass = ink.Left - 20 >= -1 && ink.Right - 20 <= some.Size.Width && some.Size.Width < all.Size.Width && some.Size.Height <= all.Size.Height;
    // Leaving a reading that others share a column with doesn't make the table narrower.
    if (!oneLine && left != reading)
        pass = ink.Left - 20 >= -1 && ink.Right - 20 <= some.Size.Width && some.Size.Width <= all.Size.Width;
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
foreach (var id in Enum.GetValues<ModuleId>().Where(id => !Modules.IsGraph(id)))
{
    using var module = new Readout(1, true, Contents.Everything with { Without = ~Modules.Mask(Modules.Shown(id)) });
    using var rest = new Readout(1, true, Contents.Everything with { Without = Modules.Mask(Modules.Taken(id)) });
    using var all = new Readout(1, true, Contents.Everything);
    Check($"{id} as a module", !module.IsEmpty && module.Size.Width < all.Size.Width);
    Check($"MiniMon without {id}", !rest.IsEmpty && rest.Size.Width < all.Size.Width);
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
            var v = View.From(new Readings(part, part, 99.4 * 1024 * n / 100, 99.4 * 1024, part, part, 99.4 * 1024 * n / 100, 99.4 * 1024, part), new Peaks(part, part, part)) with { Fps = View.FpsOf(n * 9.98f) };
            string text = (what switch
            {
                LookColor.GpuTemp => v.GpuTemp, LookColor.GpuLoad => v.GpuLoad, LookColor.GpuMemory => v.GpuMemory, LookColor.GpuFree => v.GpuFree,
                LookColor.RamTemp => v.RamTemp, LookColor.RamMemory => v.RamMemory, LookColor.RamFree => v.RamFree,
                LookColor.CpuTemp => v.CpuTemp, LookColor.CpuLoad => v.CpuLoad, LookColor.TopTemp => v.GpuPeak, _ => v.Fps,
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
Console.WriteLine("modules, snapping, graphs, formats and adapting colors checked");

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
