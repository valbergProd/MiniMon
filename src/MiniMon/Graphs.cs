using System.Drawing.Drawing2D;
using System.Globalization;

namespace MiniMon;

/// <summary>Where the small graphs are.</summary>
internal enum GraphPlace { Off, Beside, Behind }

internal enum GraphStyle { Smooth, Step, Bars, Area }

/// <summary>The small graphs of the latest values (Settings → Appearance → Graphs).</summary>
/// <param name="Seconds">How far back they go.</param>
/// <param name="Width">How wide one beside its value is, px.</param>
/// <param name="Line">Thickness of the line, px.</param>
/// <param name="Opacity">In percent.</param>
/// <param name="Gradient">Colored by the value, from cool to hot; otherwise all in the cool color.</param>
/// <param name="Fit">As tall as its changes allow; otherwise from 0 to 100 (°C or %).</param>
/// <param name="Readings">Which values have one, if they're shown.</param>
internal readonly record struct GraphLook(GraphPlace Place, GraphStyle Style, int Seconds, int Width, int Line, int Opacity, bool Gradient, bool Fit, Reading Readings)
{
    public const int MinWidth = 16, MaxWidth = 160, MaxLine = 4;

    public static readonly (int Seconds, string Name)[] Periods = { (30, "30 sec"), (120, "2 min"), (600, "10 min") };

    public static readonly GraphLook Default = new(GraphPlace.Off, GraphStyle.Area, 120, 48, 1, 90, true, false,
        Reading.All & ~(Reading.GpuFree | Reading.RamFree)); // free is used upside down

    /// <summary>Whether a value has a graph.</summary>
    public bool Has(LookColor value) => Place != GraphPlace.Off && (Readings & ReadingOf(value)) != 0;

    public static Reading ReadingOf(LookColor value) => value switch
    {
        LookColor.GpuTemp => Reading.GpuTemp,
        LookColor.GpuLoad => Reading.GpuLoad,
        LookColor.GpuMemory => Reading.GpuMemory,
        LookColor.GpuFree => Reading.GpuFree,
        LookColor.RamTemp => Reading.RamTemp,
        LookColor.RamMemory => Reading.RamMemory,
        LookColor.RamFree => Reading.RamFree,
        LookColor.CpuTemp => Reading.CpuTemp,
        LookColor.CpuLoad => Reading.CpuLoad,
        _ => Reading.None,
    };

    public string Save() => FormattableString.Invariant($"{Place}|{Style}|{Seconds}|{Width}|{Line}|{Opacity}|{Gradient}|{Fit}|{Readings}");

    public static GraphLook Parse(string text)
    {
        var p = text.Split('|');
        if (p.Length != 9)
            return Default;
        var d = Default;
        T Choice<T>(string s, T otherwise) where T : struct, Enum => Enum.TryParse<T>(s, out var v) && Enum.IsDefined(v) ? v : otherwise;
        int Number(string s, int min, int max, int otherwise) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Clamp(n, min, max) : otherwise;
        int seconds = Number(p[2], 0, 600, d.Seconds);
        return new GraphLook(Choice(p[0], d.Place), Choice(p[1], d.Style), Periods.Any(x => x.Seconds == seconds) ? seconds : d.Seconds,
            Number(p[3], MinWidth, MaxWidth, d.Width), Number(p[4], 1, MaxLine, d.Line), Number(p[5], 5, 100, d.Opacity), p[6] != "False", p[7] == "True",
            Enum.TryParse<Reading>(p[8], out var r) ? r & Reading.All : d.Readings);
    }
}

/// <summary>
/// The values of the last ten minutes, in a ring: its memory is all taken at once and never grows.
/// </summary>
internal sealed class GraphHistory
{
    // 10 minutes at a value every 2 seconds, and a bit.
    private const int Size = 320, Kinds = 7;
    private const long SoonestMs = 1500; // extra readings, such as when the process list opens, don't fill it up

    private readonly long[] _times = new long[Size];
    private readonly float[] _values = new float[Size * Kinds];
    private int _next, _count;

    /// <summary>When the latest values came (Environment.TickCount64).</summary>
    public long Latest { get; private set; }

    public void Add(Readings r)
    {
        long now = Environment.TickCount64;
        if (_count > 0 && now - Latest < SoonestMs)
            return;
        Latest = _times[_next] = now;
        int at = _next * Kinds;
        _values[at] = r.GpuTemp ?? float.NaN;
        _values[at + 1] = r.GpuLoad ?? float.NaN;
        _values[at + 2] = r.VramLoad ?? float.NaN;
        _values[at + 3] = r.CpuTemp ?? float.NaN;
        _values[at + 4] = r.CpuLoad ?? float.NaN;
        _values[at + 5] = r.RamTemp ?? float.NaN;
        _values[at + 6] = r.RamLoad ?? float.NaN;
        _next = (_next + 1) % Size;
        _count = Math.Min(_count + 1, Size);
    }

    private float ValueAt(int i, LookColor what) => what switch
    {
        LookColor.GpuTemp => _values[i * Kinds],
        LookColor.GpuLoad => _values[i * Kinds + 1],
        LookColor.GpuMemory or LookColor.GpuFree => _values[i * Kinds + 2],
        LookColor.CpuTemp => _values[i * Kinds + 3],
        LookColor.CpuLoad => _values[i * Kinds + 4],
        LookColor.RamTemp => _values[i * Kinds + 5],
        LookColor.RamMemory or LookColor.RamFree => _values[i * Kinds + 6],
        _ => float.NaN,
    };

    /// <summary>The values of the last seconds, oldest first; NaN where there was none.</summary>
    public IEnumerable<(long Time, float Value)> Since(LookColor what, int seconds)
    {
        for (int n = _count; n > 0; n--)
        {
            int i = (_next - n + Size) % Size;
            if (Latest - _times[i] <= seconds * 1000L)
                yield return (_times[i], ValueAt(i, what));
        }
    }

    /// <summary>The value nearest a time, if there's one close to it.</summary>
    public (long Time, float Value)? Nearest(LookColor what, int seconds, long time)
    {
        (long Time, float Value)? best = null;
        foreach (var s in Since(what, seconds))
        {
            if (!float.IsNaN(s.Value) && (best is null || Math.Abs(s.Time - time) < Math.Abs(best.Value.Time - time)))
                best = s;
        }
        return best is { } b && Math.Abs(b.Time - time) <= Math.Max(3000, seconds * 1000L / 15) ? best : null;
    }
}

/// <summary>Draws a small graph.</summary>
internal static class GraphPainter
{
    private const long GapMs = 10_000; // longer without a value (the PC slept): the line is broken

    /// <param name="marked">The time of the value the mouse is at, if it is.</param>
    public static void Paint(Graphics g, Rectangle area, GraphLook look, GraphHistory history, LookColor what, Color cool, Color hot, bool ownColors, long? marked, Color mark)
    {
        if (area.Width < 4 || area.Height < 4)
            return;
        long span = look.Seconds * 1000L, end = history.Latest, start = end - span;
        var samples = history.Since(what, look.Seconds).ToList();
        var values = samples.Where(s => !float.IsNaN(s.Value)).Select(s => s.Value).ToList();
        if (values.Count == 0)
            return;

        float lo = 0, hi = 100;
        if (look.Fit)
        {
            lo = values.Min();
            hi = values.Max();
            float more = Math.Max(0, 10 - (hi - lo)) / 2; // a change of 1 isn't a mountain
            (lo, hi) = (Math.Max(0, lo - more), hi + more);
        }
        int alpha = Math.Clamp(look.Opacity * 255 / 100 / (look.Place == GraphPlace.Behind ? 2 : 1), 1, 255); // the number must stay readable
        float X(long time) => area.Left + (area.Width - 1) * (time - start) / (float)span;
        float Y(float value) => area.Bottom - 1 - (Math.Clamp(value, lo, hi) - lo) / (hi - lo) * (area.Height - 2);
        Color ColorAt(float value) => look.Gradient ? HeatColor(value, cool, hot, ownColors) : cool;

        var state = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        g.SmoothingMode = look.Style is GraphStyle.Smooth or GraphStyle.Area ? SmoothingMode.AntiAlias : SmoothingMode.None;
        if (look.Style == GraphStyle.Bars)
            PaintBars();
        else
            PaintLine();
        if (marked is long m && samples.Find(s => s.Time == m) is { Time: > 0 } at)
        {
            g.SmoothingMode = SmoothingMode.None;
            using var pen = new Pen(Color.FromArgb(0x90, mark));
            g.DrawLine(pen, X(at.Time), area.Top, X(at.Time), area.Bottom);
            using var dot = new SolidBrush(mark);
            g.FillRectangle(dot, X(at.Time) - 1, Y(at.Value) - 1, 3, 3);
        }
        g.Restore(state);

        // Averages over equal pieces of time. They don't start at the window's edge but at whole
        // multiples, or every value would change pieces as time goes by, and the graph would wobble.
        IEnumerable<(long Time, float Value)> Pieces(long length) =>
            samples.GroupBy(s => s.Time / length).Select(p =>
            {
                var known = p.Where(s => !float.IsNaN(s.Value)).Select(s => s.Value).ToList();
                return (p.Key * length, known.Count > 0 ? known.Average() : float.NaN);
            });

        void PaintBars()
        {
            int pitch = Math.Max(3, look.Line + 2);
            long length = Math.Max(span * pitch / area.Width, 2500); // at least one value each
            float wide = Math.Max(1, (area.Width - 1) * length / (float)span - 1);
            foreach (var (time, value) in Pieces(length))
            {
                if (float.IsNaN(value))
                    continue;
                using var brush = new SolidBrush(Color.FromArgb(alpha, ColorAt(value)));
                float top = Math.Min(Y(value), area.Bottom - 1);
                g.FillRectangle(brush, X(time), top, wide, area.Bottom - top);
            }
        }

        void PaintLine()
        {
            var points = samples.Count > area.Width ? Pieces(Math.Max(1, span / area.Width)).Select(p => (Time: Math.Min(p.Time, end), p.Value)) : samples;
            var runs = new List<List<PointF>>();
            long last = long.MinValue / 2;
            foreach (var (time, value) in points)
            {
                if (float.IsNaN(value))
                {
                    last = long.MinValue / 2;
                    continue;
                }
                if (time - last > Math.Max(GapMs, span / 20))
                    runs.Add(new List<PointF>());
                var run = runs[^1];
                var point = new PointF(X(time), Y(value));
                if (look.Style == GraphStyle.Step && run.Count > 0)
                    run.Add(new PointF(point.X, run[^1].Y));
                run.Add(point);
                last = time;
            }

            using var line = VerticalBrush(area, v => Color.FromArgb(alpha, ColorAt(v)));
            using var pen = new Pen(line, look.Line) { LineJoin = LineJoin.Round };
            foreach (var run in runs)
            {
                if (run.Count < 2)
                {
                    g.FillRectangle(line, run[0].X - 1, run[0].Y - 1, 2, 2);
                    continue;
                }
                var all = run.ToArray();
                using var path = new GraphicsPath();
                if (look.Style == GraphStyle.Step)
                    path.AddLines(all);
                else
                    path.AddCurve(all, 0.35f);
                if (look.Style == GraphStyle.Area)
                {
                    using var fill = (GraphicsPath)path.Clone();
                    fill.AddLine(all[^1].X, area.Bottom, all[0].X, area.Bottom);
                    fill.CloseFigure();
                    // Fades out towards the bottom, from the highest point.
                    float highest = lo + (hi - lo) * (area.Bottom - 1 - all.Min(p => p.Y)) / Math.Max(1, area.Height - 2);
                    using var brush = VerticalBrush(area, v => Color.FromArgb((int)(alpha * (0.1 + 0.5 * Math.Clamp((v - lo) / Math.Max(1, highest - lo), 0, 1))), ColorAt(v)));
                    g.FillPath(brush, fill);
                }
                g.DrawPath(pen, path);
            }
        }

        // Each height the color of the value there.
        LinearGradientBrush VerticalBrush(Rectangle box, Func<float, Color> color)
        {
            const int steps = 12;
            var brush = new LinearGradientBrush(Rectangle.Inflate(box, 0, 1), Color.Black, Color.White, LinearGradientMode.Vertical) { WrapMode = WrapMode.TileFlipXY };
            brush.InterpolationColors = new ColorBlend
            {
                Positions = Enumerable.Range(0, steps + 1).Select(i => i / (float)steps).ToArray(),
                Colors = Enumerable.Range(0, steps + 1).Select(i => color(hi - (hi - lo) * i / steps)).ToArray(),
            };
            return brush;
        }
    }

    /// <summary>From cool to hot, by way of amber with the standard colors, at the limits of the automatic colors.</summary>
    private static Color HeatColor(float value, Color cool, Color hot, bool ownColors)
    {
        float from = View.WarmFrom * 0.6f, middle = (View.WarmFrom + View.HotAbove) / 2f, to = Math.Min(100, View.HotAbove + 8);
        var amber = ownColors ? Look.Mix(cool, hot, 0.5) : Color.FromArgb(0xF2, 0xB8, 0x4B);
        static double Part(float v, float a, float b) => b <= a ? v >= b ? 1 : 0 : Math.Clamp((v - a) / (b - a), 0, 1);
        return value < middle ? Look.Mix(cool, amber, Part(value, from, middle)) : Look.Mix(amber, hot, Part(value, middle, to));
    }
}
