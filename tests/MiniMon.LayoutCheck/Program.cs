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
    using var readout = new Readout(scale);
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
}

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
