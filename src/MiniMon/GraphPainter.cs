using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MiniMon;

/// <summary>The colors a graph is drawn in.</summary>
/// <param name="Own">The user picked them: then what's between cool and hot is a mix of the two.</param>
/// <param name="Text">For the number in a gauge, and for what the mouse is at.</param>
internal readonly record struct GraphColors(Color Cool, Color Hot, bool Own, Color Text)
{
    /// <summary>The same, told apart from what's behind the graph if that's known.</summary>
    public GraphColors Against(Color? behind) => behind is not Color b ? this
        : this with { Cool = Backdrop.Readable(Cool, b, 2.5), Hot = Backdrop.Readable(Hot, b, 2.5), Text = Backdrop.Readable(Text, b) };
}

/// <summary>Draws a graph, in any of the styles.</summary>
internal static class GraphPainter
{
    private const long GapMs = 10_000; // longer without a value (the PC slept): the line is broken

    /// <summary>The styles' names, as <see cref="GraphStyle"/>.</summary>
    public static readonly string[] Names =
    {
        "Smooth line", "Step (retro)", "Bars", "Filled area",
        "Neon glow", "LED equalizer", "Dot matrix", "Sound wave", "Heat strip", "Horizon", "Oscilloscope", "Heartbeat", "Lollipops", "Candlesticks",
        "Mountain ridges", "Radar clock", "Night skyline", "Flames", "Digital rain",
        "Ring gauge", "Speedometer", "Liquid tank", "Thermometer", "LED meter", "Waffle",
    };

    /// <summary>Whether a style has time going from left to right, so a point in it is a time.</summary>
    public static bool IsTimeline(GraphStyle style) => style is < GraphStyle.Ring and not (GraphStyle.Ridges or GraphStyle.Radial);

    /// <param name="marked">The time of the value the mouse is at, if it is.</param>
    /// <param name="behind">It's behind text, which must stay readable.</param>
    /// <param name="number">A speedometer has its value in it; not needed where that's right beside.</param>
    public static void Paint(Graphics g, Rectangle area, GraphLook look, GraphStyle style, GraphHistory history, LookColor what, GraphColors colors, long? marked = null, bool behind = false, bool number = true)
    {
        if (area.Width < 4 || area.Height < 4)
            return;
        var sheet = new Sheet(g, area, look, history, what, colors, behind) { HasNumber = number };
        if (float.IsNaN(sheet.Latest))
            return;
        var state = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        sheet.Paint(style);
        if (marked is long time && IsTimeline(style) && sheet.Samples.Find(s => s.Time == time) is { Time: > 0 } at)
        {
            g.SmoothingMode = SmoothingMode.None;
            using var pen = new Pen(Color.FromArgb(0x90, colors.Text));
            g.DrawLine(pen, sheet.X(at.Time), area.Top, sheet.X(at.Time), area.Bottom);
            using var dot = new SolidBrush(colors.Text);
            g.FillRectangle(dot, sheet.X(at.Time) - 1, sheet.Y(at.Value) - 1, 3, 3);
        }
        g.Restore(state);
    }

    /// <summary>From cool to hot, by way of amber with the standard colors, at the limits of the automatic colors.</summary>
    private static Color HeatColor(float value, GraphColors colors)
    {
        float from = View.WarmFrom * 0.6f, middle = (View.WarmFrom + View.HotAbove) / 2f, to = Math.Min(100, View.HotAbove + 8);
        var amber = colors.Own ? Look.Mix(colors.Cool, colors.Hot, 0.5) : Color.FromArgb(0xF2, 0xB8, 0x4B);
        static double Part(float v, float a, float b) => b <= a ? v >= b ? 1 : 0 : Math.Clamp((v - a) / (b - a), 0, 1);
        if (!colors.Own && Look.IsLight(colors.Cool) != Look.IsLight(amber))
            amber = Look.Mix(colors.Cool, colors.Hot, 0.5); // made darker, for something light behind
        return value < middle ? Look.Mix(colors.Cool, amber, Part(value, from, middle)) : Look.Mix(amber, colors.Hot, Part(value, middle, to));
    }

    /// <summary>A number from 0 to 1 that looks random, and is the same every time for the same input.</summary>
    private static float Noise(long a, long b = 0, long c = 0)
    {
        ulong h = (ulong)(a * 0x1E3779B97F4A7C15 + b * 0x3F58476D1CE4E5B9 + c * 0x14D049BB133111EB);
        h ^= h >> 31;
        h *= 0xBF58476D1CE4E5B9;
        h ^= h >> 29;
        return (h & 0xFFFFFF) / (float)0x1000000;
    }

    /// <summary>One graph being drawn.</summary>
    private sealed class Sheet
    {
        private readonly Graphics _g;
        private readonly Rectangle _area;
        private readonly GraphLook _look;
        private readonly GraphHistory _history;
        private readonly LookColor _what;
        private readonly GraphColors _colors;
        private readonly long _span, _start, _end;
        private readonly float _lo, _hi = 100;
        private readonly int _alpha;

        public List<(long Time, float Value)> Samples { get; }

        /// <summary>The value now, or NaN if there's been none in all that time.</summary>
        public float Latest { get; } = float.NaN;

        public bool HasNumber { get; init; }

        public Sheet(Graphics g, Rectangle area, GraphLook look, GraphHistory history, LookColor what, GraphColors colors, bool behind)
        {
            (_g, _area, _look, _history, _what, _colors) = (g, area, GraphHistory.IsHeat(what) ? look : look with { Gradient = false }, history, what, colors);
            _span = look.Seconds * 1000L;
            _end = history.LatestOf(what);
            _start = _end - _span;
            _alpha = Math.Clamp(look.Opacity * 255 / 100 / (behind ? 2 : 1), 1, 255);
            Samples = history.Since(what, look.Seconds).ToList();
            var values = Samples.Where(s => !float.IsNaN(s.Value)).Select(s => s.Value).ToList();
            if (values.Count == 0)
                return;
            Latest = values[^1];
            if (look.Fit)
            {
                _lo = values.Min();
                _hi = values.Max();
                float more = Math.Max(0, 10 - (_hi - _lo)) / 2; // a change of 1 isn't a mountain
                (_lo, _hi) = (Math.Max(0, _lo - more), _hi + more);
            }
        }

        private int W => _area.Width;
        private int H => _area.Height;

        public float X(long time) => _area.Left + (W - 1) * (time - _start) / (float)_span;

        public float Y(float value) => _area.Bottom - 1 - Share(value) * (H - 2);

        /// <summary>How far up a value is, 0 to 1.</summary>
        private float Share(float value) => (Math.Clamp(value, _lo, _hi) - _lo) / (_hi - _lo);

        private float ValueAt(float share) => _lo + (_hi - _lo) * share;

        private Color Plain(float value) => _look.Gradient ? HeatColor(value, _colors) : _colors.Cool;

        private Color Faded(Color color, double opacity) => Color.FromArgb(Math.Clamp((int)Math.Round(_alpha * opacity), 0, 255), color);

        private Color At(float value, double opacity = 1) => Faded(Plain(value), opacity);

        private void Fill(Color color, float x, float y, float width, float height)
        {
            if (width <= 0 || height <= 0)
                return;
            using var brush = new SolidBrush(color);
            _g.FillRectangle(brush, x, y, width, height);
        }

        private void Disc(Color color, float x, float y, float radius)
        {
            using var brush = new SolidBrush(color);
            _g.FillEllipse(brush, x - radius, y - radius, 2 * radius, 2 * radius);
        }

        public void Paint(GraphStyle style)
        {
            switch (style)
            {
                case GraphStyle.Step: PaintLine(step: true); break;
                case GraphStyle.Bars: PaintBars(); break;
                case GraphStyle.Area: PaintLine(filled: true); break;
                case GraphStyle.Neon: PaintLine(neon: true); break;
                case GraphStyle.Equalizer: PaintEqualizer(); break;
                case GraphStyle.Dots: PaintDots(); break;
                case GraphStyle.Wave: PaintWave(); break;
                case GraphStyle.Heat: PaintHeat(); break;
                case GraphStyle.Horizon: PaintHorizon(); break;
                case GraphStyle.Scope: PaintScope(); break;
                case GraphStyle.Heartbeat: PaintHeartbeat(); break;
                case GraphStyle.Lollipop: PaintLollipops(); break;
                case GraphStyle.Candles: PaintCandles(); break;
                case GraphStyle.Ridges: PaintRidges(); break;
                case GraphStyle.Radial: PaintRadial(); break;
                case GraphStyle.Skyline: PaintSkyline(); break;
                case GraphStyle.Flames: PaintFlames(); break;
                case GraphStyle.Matrix: PaintMatrix(); break;
                case GraphStyle.Ring: PaintRing(); break;
                case GraphStyle.Speedometer: PaintSpeedometer(); break;
                case GraphStyle.Liquid: PaintLiquid(); break;
                case GraphStyle.Thermometer: PaintThermometer(); break;
                case GraphStyle.Meter: PaintMeter(); break;
                case GraphStyle.Waffle: PaintWaffle(); break;
                default: PaintLine(); break;
            }
        }

        // ---- what they're made of --------------------------------------------------------------

        /// <summary>
        /// The values in equal pieces of time. They don't start at the graph's edge but at whole
        /// multiples, or every value would change pieces as time goes by, and the graph would wobble.
        /// </summary>
        private IEnumerable<(long Key, List<float> Values)> Pieces(long length) =>
            Samples.Where(s => !float.IsNaN(s.Value)).GroupBy(s => s.Time / length).Select(p => (p.Key, p.Select(s => s.Value).ToList()));

        /// <summary>The same, as columns about so many px wide, with the average of each.</summary>
        /// <param name="least">At least so long, ms: the values are 2 seconds apart.</param>
        private IEnumerable<(long Key, float Left, float Width, float Value, List<float> Values)> Columns(int pitch, long least = 2500)
        {
            long length = Math.Max(_span * pitch / W, least);
            float width = (W - 1) * length / (float)_span;
            foreach (var (key, values) in Pieces(length))
                yield return (key, X(key * length), width, values.Average(), values);
        }

        /// <summary>The value at every px from left to right, for a stretch of time; NaN where there's none.</summary>
        private float[] Curve(long start, long span, IEnumerable<(long Time, float Value)> samples)
        {
            var known = samples.Where(s => !float.IsNaN(s.Value)).ToList();
            var curve = new float[W];
            for (int x = 0, i = 0; x < W; x++)
            {
                long time = start + span * x / Math.Max(1, W - 1);
                while (i + 1 < known.Count && known[i + 1].Time <= time)
                    i++;
                curve[x] = float.NaN;
                if (known.Count == 0)
                    continue;
                var (before, value) = known[i];
                if (time < before || i + 1 == known.Count)
                {
                    if (Math.Abs(time - before) < 3000)
                        curve[x] = value;
                    continue;
                }
                var (after, next) = known[i + 1];
                if (after - before <= GapMs)
                    curve[x] = value + (next - value) * (time - before) / (after - before);
            }
            return curve;
        }

        /// <summary>The line, in pieces where values are missing.</summary>
        private List<List<PointF>> Runs(bool step = false)
        {
            var runs = new List<List<PointF>>();
            long last = long.MinValue / 2;
            void Add(float x, float value, bool broken)
            {
                if (broken)
                    runs.Add(new List<PointF>());
                var run = runs[^1];
                if (step && run.Count > 0)
                    run.Add(new PointF(x, run[^1].Y));
                run.Add(new PointF(x, Y(value)));
            }
            if (Samples.Count > W) // more values than px
            {
                long length = Math.Max(1, _span / W);
                foreach (var (key, values) in Pieces(length))
                {
                    long time = Math.Min(key * length, _end);
                    Add(X(time), values.Average(), time - last > Math.Max(GapMs, 2 * length));
                    last = time;
                }
                return runs;
            }
            foreach (var (time, value) in Samples)
            {
                if (float.IsNaN(value))
                {
                    last = long.MinValue / 2;
                    continue;
                }
                Add(X(time), value, time - last > GapMs);
                last = time;
            }
            return runs;
        }

        /// <summary>At each height the color of the value there.</summary>
        private LinearGradientBrush Vertical(Func<float, Color> color)
        {
            const int steps = 12;
            return new LinearGradientBrush(Rectangle.Inflate(_area, 0, 1), Color.Black, Color.White, LinearGradientMode.Vertical)
            {
                WrapMode = WrapMode.TileFlipXY,
                InterpolationColors = new ColorBlend
                {
                    Positions = Enumerable.Range(0, steps + 1).Select(i => i / (float)steps).ToArray(),
                    Colors = Enumerable.Range(0, steps + 1).Select(i => color(_hi - (_hi - _lo) * i / steps)).ToArray(),
                },
            };
        }

        /// <summary>The value now as text, without its unit's letter: "45°", "45".</summary>
        private string Number => Extras.Of(_what) is { IsTemperature: true } || _what is LookColor.GpuTemp or LookColor.RamTemp or LookColor.CpuTemp
            ? View.Degrees(Latest)[..^1] : _history.TextOf(_what, Latest).Split(' ')[0].TrimEnd('%');

        private void DrawNumber(float px, float x, float y, Color color)
        {
            using var font = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(color);
            using var format = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            _g.DrawString(Number, font, brush, x, y, format);
        }

        // ---- lines -----------------------------------------------------------------------------

        private void PaintLine(bool step = false, bool filled = false, bool neon = false)
        {
            if (step)
                _g.SmoothingMode = SmoothingMode.None; // sharp
            using var line = Vertical(v => neon ? Faded(Look.Mix(Plain(v), Color.White, 0.55), 1) : At(v));
            using var pen = new Pen(line, _look.Line) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            foreach (var run in Runs(step))
            {
                if (run.Count < 2)
                {
                    _g.FillRectangle(line, run[0].X - 1, run[0].Y - 1, 2, 2);
                    continue;
                }
                var points = run.ToArray();
                using var path = new GraphicsPath();
                if (step)
                    path.AddLines(points);
                else
                    path.AddCurve(points, 0.35f);
                if (filled)
                {
                    using var fill = (GraphicsPath)path.Clone();
                    fill.AddLine(points[^1].X, _area.Bottom, points[0].X, _area.Bottom);
                    fill.CloseFigure();
                    // Fades out towards the bottom, from the highest point.
                    float highest = ValueAt((_area.Bottom - 1 - points.Min(p => p.Y)) / Math.Max(1, H - 2));
                    using var brush = Vertical(v => At(v, 0.1 + 0.5 * Math.Clamp((v - _lo) / Math.Max(1, highest - _lo), 0, 1)));
                    _g.FillPath(brush, fill);
                }
                if (neon)
                {
                    float reach = Math.Clamp(H / 6f, 3, 9);
                    foreach (var (wide, opacity) in new[] { (reach, 0.10), (reach * 0.65f, 0.16), (reach * 0.35f, 0.3) })
                    {
                        using var glow = Vertical(v => At(v, opacity));
                        using var halo = new Pen(glow, _look.Line + wide) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
                        _g.DrawPath(halo, path);
                    }
                }
                _g.DrawPath(pen, path);
            }
        }

        private void PaintScope()
        {
            // The grid of an old oscilloscope, and a beam that fades behind itself.
            using (var grid = new Pen(Faded(_colors.Cool, 0.16)))
            {
                _g.SmoothingMode = SmoothingMode.None;
                int down = H < 24 ? 2 : 4, across = Math.Max(2, W * down / H);
                for (int i = 1; i < across; i++)
                    _g.DrawLine(grid, _area.Left + W * i / across, _area.Top, _area.Left + W * i / across, _area.Bottom);
                for (int i = 1; i < down; i++)
                    _g.DrawLine(grid, _area.Left, _area.Top + H * i / down, _area.Right, _area.Top + H * i / down);
                _g.SmoothingMode = SmoothingMode.AntiAlias;
            }
            foreach (var run in Runs())
            {
                for (int i = 1; i < run.Count; i++)
                {
                    double age = Math.Clamp((run[i].X - _area.Left) / W, 0, 1), strength = 0.2 + 0.8 * Math.Pow(age, 1.4);
                    var color = Plain(ValueAt((_area.Bottom - 1 - run[i].Y) / Math.Max(1, H - 2)));
                    using (var glow = new Pen(Faded(color, 0.22 * strength), _look.Line + 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        _g.DrawLine(glow, run[i - 1], run[i]);
                    using var beam = new Pen(Faded(color, strength), _look.Line) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    _g.DrawLine(beam, run[i - 1], run[i]);
                }
            }
            Disc(At(Latest, 0.3), X(_end) - 2, Y(Latest), 4);
            Disc(Faded(Color.White, 0.9), X(_end) - 2, Y(Latest), 1.5f);
        }

        private void PaintHeartbeat()
        {
            // One beat a column: as high as the value.
            var beat = new[] { (0f, 0f), (0.16f, 0f), (0.24f, 0.12f), (0.31f, 0f), (0.39f, -0.12f), (0.47f, 1f), (0.55f, -0.28f), (0.62f, 0f), (0.74f, 0.2f), (0.85f, 0f), (1f, 0f) };
            float ground = _area.Top + H * 0.74f;
            var points = new List<PointF>();
            foreach (var (_, left, width, value, _) in Columns(Math.Clamp(H * 3 / 4, 12, 60)))
            {
                foreach (var (along, up) in beat)
                    points.Add(new PointF(left + along * width, ground - up * Share(value) * (up > 0 ? H * 0.7f : H * 0.8f)));
            }
            if (points.Count < 2)
                return;
            using (var glow = new Pen(Faded(Plain(Latest), 0.18), _look.Line + 4) { LineJoin = LineJoin.Round })
                _g.DrawLines(glow, points.ToArray());
            using var pen = new Pen(At(Latest), _look.Line) { LineJoin = LineJoin.Round };
            _g.DrawLines(pen, points.ToArray());
        }

        // ---- columns ---------------------------------------------------------------------------

        private void PaintBars()
        {
            _g.SmoothingMode = SmoothingMode.None;
            foreach (var (_, left, width, value, _) in Columns(Math.Max(3, _look.Line + 2)))
            {
                float top = Math.Min(Y(value), _area.Bottom - 1);
                Fill(At(value), left, top, Math.Max(1, width - 1), _area.Bottom - top);
            }
        }

        private void PaintEqualizer()
        {
            _g.SmoothingMode = SmoothingMode.None;
            int led = Math.Max(2, H / 12), step = led + 1, count = Math.Max(2, H / step);
            foreach (var (_, left, width, value, values) in Columns(Math.Clamp(W / 28, 4, 12)))
            {
                int lit = (int)Math.Round(Share(value) * count), peak = (int)Math.Round(Share(values.Max()) * count);
                for (int i = 0; i < count; i++)
                {
                    float level = ValueAt((i + 0.5f) / count);
                    Fill(i < lit ? At(level) : i == peak ? At(level, 0.6) : At(level, 0.1), left, _area.Bottom - (i + 1) * step + 1, Math.Max(2, width - 1), led);
                }
            }
        }

        private void PaintDots()
        {
            int pitch = H >= 40 ? 5 : 3;
            float dot = H >= 40 ? 3 : 2;
            if (H < 40)
                _g.SmoothingMode = SmoothingMode.None; // too small to be round
            int count = Math.Max(2, H / pitch);
            foreach (var (_, left, width, value, _) in Columns(pitch))
            {
                int lit = Math.Max(1, (int)Math.Round(Share(value) * count));
                for (float x = left; x < left + width - 1; x += pitch) // several across if one is long
                {
                    for (int i = 0; i < count; i++)
                    {
                        var color = At(ValueAt((i + 0.5f) / count), i < lit ? 1 : 0.12);
                        float y = _area.Bottom - (i + 1) * pitch + 1;
                        if (H < 40)
                            Fill(color, x, y, dot, dot);
                        else
                            Disc(color, x + dot / 2, y + dot / 2, dot / 2);
                    }
                }
            }
        }

        private void PaintWave()
        {
            float middle = _area.Top + H / 2f;
            foreach (var (_, left, width, value, _) in Columns(W < 120 ? 3 : 5))
            {
                float thick = Math.Max(1.5f, width * 0.6f), half = Math.Max(0.5f, (Share(value) * (H - 2) - thick) / 2);
                using var pen = new Pen(At(value), thick) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                _g.DrawLine(pen, left + width / 2, middle - half, left + width / 2, middle + half);
            }
        }

        private void PaintHeat()
        {
            _g.SmoothingMode = SmoothingMode.None;
            foreach (var (_, left, width, value, _) in Columns(3))
                Fill(At(value), left, _area.Top, width + 0.6f, H);
        }

        private void PaintHorizon()
        {
            // A tall graph folded into three: what rises out of the top comes in again at the bottom, darker.
            _g.SmoothingMode = SmoothingMode.None;
            const int bands = 3;
            var curve = Curve(_start, _span, Samples);
            for (int x = 0; x < W; x++)
            {
                if (float.IsNaN(curve[x]))
                    continue;
                float folded = Share(curve[x]) * bands;
                for (int band = 0; band < bands && band < folded; band++)
                {
                    float tall = Math.Clamp(folded - band, 0, 1) * H;
                    Fill(At(ValueAt((band + 0.6f) / bands), 0.35 + 0.65 * (band + 1) / bands), _area.Left + x, _area.Bottom - tall, 1, tall);
                }
            }
        }

        private void PaintLollipops()
        {
            float radius = Math.Clamp(H / 9f, 1.5f, 5);
            foreach (var (_, left, width, value, _) in Columns((int)(radius * 3)))
            {
                float x = left + width / 2, y = Math.Clamp(Y(value), _area.Top + radius, _area.Bottom - radius);
                using (var stem = new Pen(At(value, 0.5), Math.Max(1, _look.Line)))
                    _g.DrawLine(stem, x, _area.Bottom, x, y);
                Disc(At(value), x, y, radius);
            }
        }

        private void PaintCandles()
        {
            // As in the stock market: from the first to the last value of each piece of time, with a
            // wick from the lowest to the highest. Rising is hot, falling is cool.
            _g.SmoothingMode = SmoothingMode.None;
            foreach (var (_, left, width, _, values) in Columns(Math.Clamp(W / 16, 5, 14), least: 8000))
            {
                float open = values[0], close = values[^1], x = (float)Math.Round(left + width / 2);
                var color = Faded(close > open ? _colors.Hot : _colors.Cool, 1);
                Fill(color, x, Y(values.Max()), 1, Math.Max(1, Y(values.Min()) - Y(values.Max())));
                float body = Math.Max(3, (float)Math.Floor(width * 0.65f)), top = Math.Min(Y(open), Y(close));
                Fill(color, x - (float)Math.Floor(body / 2), top, body, Math.Max(1, Math.Abs(Y(open) - Y(close))));
            }
        }

        private void PaintSkyline()
        {
            // A city at night: the higher the value, the taller the house.
            _g.SmoothingMode = SmoothingMode.None;
            foreach (var (key, left, width, value, _) in Columns(Math.Clamp(H / 4, 6, 16)))
            {
                float tall = Math.Max(3, Share(value) * (H - 4)), top = _area.Bottom - tall, wide = Math.Max(3, width - 1);
                Fill(Faded(Look.Mix(Plain(value), Color.Black, 0.62), 1), left, top, wide, tall);
                Fill(At(value), left, top, wide, 1);
                if (Noise(key) < 0.3f && tall < H - 6)
                    Fill(At(value, 0.8), left + wide / 2, top - 4, 1, 4); // a mast
                int pane = H >= 60 ? 2 : 1, every = pane + 2;
                for (int row = 0; top + 3 + row * every < _area.Bottom - 2; row++)
                {
                    for (int column = 0; 2 + column * every + pane < wide; column++)
                        Fill(Faded(Look.Mix(Plain(value), Color.White, 0.45), Noise(key, row, column) < 0.55f ? 0.95 : 0.14), left + 2 + column * every, top + 3 + row * every, pane, pane);
                }
            }
        }

        private void PaintFlames()
        {
            _g.SmoothingMode = SmoothingMode.None;
            var (ember, flame, tip) = _colors.Own ? (Look.Mix(_colors.Hot, Color.White, 0.6), _colors.Hot, _colors.Cool)
                : (Color.FromArgb(0xFF, 0xF0, 0xB0), Color.FromArgb(0xFF, 0xA0, 0x2A), Color.FromArgb(0xD8, 0x30, 0x1C));
            var curve = Curve(_start, _span, Samples);
            int cell = Math.Clamp(W / 70, 2, 5);
            long tick = _end / 2000;
            for (int x = 0; x < W; x += cell)
            {
                if (float.IsNaN(curve[x]))
                    continue;
                // Neighbors lick up together, each a bit differently every time.
                float lick = 0.55f + 0.3f * Noise(x / cell / 3, tick) + 0.35f * Noise(x / cell, tick, 7), tall = Math.Max(2, Share(curve[x]) * H * lick);
                for (float y = 0; y < tall; y += 2)
                {
                    float up = y / tall;
                    var color = up < 0.35f ? Look.Mix(ember, flame, up / 0.35f) : Look.Mix(flame, tip, (up - 0.35f) / 0.65f);
                    Fill(Faded(color, 1 - 0.85 * up * up), _area.Left + x, _area.Bottom - y - 2, cell, 2);
                }
            }
        }

        private void PaintMatrix()
        {
            // Falling signs, as many as the value is high; the lowest just written.
            const string signs = "0123456789ABCDEFΔΣΨΩΞΠ<>+=*";
            float px = Math.Clamp(H / 6f, 6, 12), tall = px * 1.05f;
            int rows = Math.Max(2, (int)(H / tall));
            using var font = new Font("Consolas", px, FontStyle.Bold, GraphicsUnit.Pixel);
            long tick = _end / 2000;
            foreach (var (key, left, _, value, _) in Columns((int)Math.Ceiling(px * 0.85f)))
            {
                int length = Math.Max(1, (int)Math.Round(Share(value) * rows));
                for (int row = 0; row < length; row++)
                {
                    bool head = row == length - 1;
                    var color = head ? Faded(Look.Mix(Plain(value), Color.White, 0.6), 1) : At(value, 0.25 + 0.65 * (row + 1) / length);
                    using var brush = new SolidBrush(color);
                    string sign = signs[(int)(Noise(key, row, head || Noise(key, row, tick) < 0.2f ? tick : 0) * signs.Length)].ToString();
                    _g.DrawString(sign, font, brush, left, _area.Top + row * tall, StringFormat.GenericTypographic);
                }
            }
        }

        // ---- shapes ----------------------------------------------------------------------------

        private void PaintRidges()
        {
            // The last minutes as a range of mountains, the newest in front. What's behind another
            // ridge isn't drawn, rather than covered: the window may be see-through.
            int count = Math.Clamp(H / 6, 3, 14);
            long each = Math.Min(_span, 600_000 / count);
            float apart = H * 0.72f / count, tall = Math.Max(apart * 2.4f, H * 0.3f);
            var skyline = Enumerable.Repeat(float.MaxValue, W).ToArray();
            var all = _history.Since(_what, 600).ToList();
            for (int i = 0; i < count; i++)
            {
                var curve = Curve(_end - (i + 1) * each, each, all);
                float ground = _area.Bottom - 2 - i * apart, highest = curve.Where(v => !float.IsNaN(v)).DefaultIfEmpty(float.NaN).Max();
                if (float.IsNaN(highest))
                    continue;
                using var pen = new Pen(At(highest, 1 - 0.65 * i / count), Math.Max(1, _look.Line));
                var run = new List<PointF>();
                void Flush()
                {
                    if (run.Count > 1)
                        _g.DrawLines(pen, run.ToArray());
                    run.Clear();
                }
                for (int x = 0; x < W; x++)
                {
                    // Flat at both ends.
                    float at = x / (float)Math.Max(1, W - 1), ease = Math.Clamp(Math.Min(at, 1 - at) / 0.22f, 0, 1);
                    float y = ground - (float.IsNaN(curve[x]) ? 0 : Share(curve[x]) * tall * ease * ease * (3 - 2 * ease));
                    if (y < skyline[x])
                    {
                        skyline[x] = y;
                        run.Add(new PointF(_area.Left + x, y));
                    }
                    else
                    {
                        Flush();
                    }
                }
                Flush();
            }
        }

        private void PaintRadial()
        {
            // Once around is the whole time, up to now at the top; further out is higher.
            float outer = Math.Min(W, H) / 2f - 1, inner = outer * 0.45f, cx = _area.Left + W / 2f, cy = _area.Top + H / 2f;
            if (outer < 3)
                return;
            int count = Math.Clamp((int)(2 * Math.PI * outer / (outer > 30 ? 6 : 3)), 10, 60);
            using (var circle = new Pen(Faded(_colors.Cool, 0.25)))
                _g.DrawEllipse(circle, cx - inner, cy - inner, 2 * inner, 2 * inner);
            var curve = Curve(_start, _span, Samples);
            for (int i = 0; i < count; i++)
            {
                float value = curve[Math.Min(W - 1, i * W / count)];
                if (float.IsNaN(value))
                    continue;
                double angle = -Math.PI / 2 + 2 * Math.PI * (i + 0.5) / count;
                float far = inner + Math.Max(0.06f, Share(value)) * (outer - inner);
                using var pen = new Pen(At(value, 0.35 + 0.65 * i / count), Math.Max(1.2f, 3.6f * inner / count)) { EndCap = LineCap.Round };
                _g.DrawLine(pen, cx + inner * (float)Math.Cos(angle), cy + inner * (float)Math.Sin(angle), cx + far * (float)Math.Cos(angle), cy + far * (float)Math.Sin(angle));
            }
            if (inner > 10)
                DrawNumber(inner * 0.85f, cx, cy, At(Latest));
        }

        // ---- gauges: how it is now -------------------------------------------------------------

        private void PaintRing()
        {
            float radius = Math.Min(W, H) / 2f - 1, thick = Math.Max(2, radius * 0.24f);
            if (radius < 3)
                return;
            var r = new RectangleF(_area.Left + W / 2f - radius + thick / 2, _area.Top + H / 2f - radius + thick / 2, 2 * radius - thick, 2 * radius - thick);
            using (var track = new Pen(At(Latest, 0.18), thick))
                _g.DrawEllipse(track, r);
            float sweep = 360 * Math.Clamp(Latest, 0, 100) / 100;
            if (sweep > 0.5f)
            {
                if (radius > 18)
                {
                    using var glow = new Pen(At(Latest, 0.16), thick * 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    _g.DrawArc(glow, r, -90, sweep);
                }
                using var arc = new Pen(At(Latest), thick) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                _g.DrawArc(arc, r, -90, sweep);
            }
            if (radius > 13)
                DrawNumber(radius * 0.62f, _area.Left + W / 2f, _area.Top + H / 2f, At(Latest));
        }

        private void PaintSpeedometer()
        {
            // Three quarters of a circle or so, open at the bottom.
            const float from = 150, around = 240;
            float radius = Math.Min(W / 2f, H / 1.55f) - 1, thick = Math.Max(2, radius * 0.17f), cx = _area.Left + W / 2f, cy = _area.Top + (H - radius * 1.5f) / 2 + radius;
            if (radius < 4)
                return;
            var r = new RectangleF(cx - radius + thick / 2, cy - radius + thick / 2, 2 * radius - thick, 2 * radius - thick);
            int count = radius > 24 ? 30 : 15;
            float now = Math.Clamp(Latest, 0, 100);
            for (int i = 0; i < count; i++)
            {
                float value = 100f * (i + 0.5f) / count;
                using var piece = new Pen(At(value, value <= now ? 1 : 0.2), thick);
                _g.DrawArc(piece, r, from + around * i / count, around / count * 0.82f);
            }
            double angle = (from + around * now / 100) * Math.PI / 180;
            float reach = radius - thick * 1.4f;
            using (var needle = new Pen(Faded(_colors.Text, 1), Math.Max(1.2f, radius * 0.06f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                _g.DrawLine(needle, cx, cy, cx + reach * (float)Math.Cos(angle), cy + reach * (float)Math.Sin(angle));
            Disc(Faded(_colors.Text, 1), cx, cy, Math.Max(1.5f, radius * 0.09f));
            if (HasNumber && radius > 20)
                DrawNumber(radius * 0.32f, cx, cy + radius * 0.34f, At(Latest));
        }

        private void PaintLiquid()
        {
            var tank = new RectangleF(_area.Left + 0.5f, _area.Top + 0.5f, W - 1, H - 1);
            using var glass = Chrome.Rounded(tank, Math.Clamp(Math.Min(W, H) / 5f, 2, 10));
            var state = _g.Save();
            _g.SetClip(glass, CombineMode.Intersect);
            float level = _area.Bottom - Math.Clamp(Latest, 0, 100) / 100 * H, swell = Math.Clamp(H * 0.05f, 0.8f, 4);
            double phase = _end / 2000 % 12 * 0.9;
            void Wave(double shift, float height, double opacity)
            {
                using var path = new GraphicsPath();
                var top = new List<PointF>();
                for (int x = 0; x <= W; x += 2)
                    top.Add(new PointF(_area.Left + x, height + swell * (float)Math.Sin(x / Math.Max(6.0, W / 9.0) + phase + shift)));
                top.Add(new PointF(_area.Right + 1, top[^1].Y));
                path.AddLines(top.ToArray());
                path.AddLine(_area.Right + 1, _area.Bottom + 1, _area.Left, _area.Bottom + 1);
                path.CloseFigure();
                using var brush = new LinearGradientBrush(Rectangle.Inflate(_area, 1, 1), At(Latest, opacity), Faded(Look.Mix(Plain(Latest), Color.Black, 0.45), opacity), LinearGradientMode.Vertical);
                _g.FillPath(brush, path);
            }
            Wave(2.4, level - swell, 0.4);
            Wave(0, level, 0.9);
            for (int i = 0; i < 6 && H > 24; i++)
            {
                float y = _area.Bottom - (Noise(i, 3) + (_end / 2000 % 8) / 8f) % 1 * (_area.Bottom - level);
                if (y > level + 4)
                    Disc(Faded(Color.White, 0.25), _area.Left + W * (0.1f + 0.8f * Noise(i)), y, 1 + 1.5f * Noise(i, 9));
            }
            _g.Restore(state);
            using (var edge = new Pen(At(Latest, 0.55)))
                _g.DrawPath(edge, glass);
            if (H > 24 && W > 30)
                DrawNumber(Math.Min(H * 0.4f, W * 0.3f), _area.Left + W / 2f, _area.Top + H / 2f, Faded(_colors.Text, 1));
        }

        private void PaintThermometer()
        {
            bool lying = W >= H;
            float across = lying ? H : W, along = lying ? W : H, bulb = Math.Min(across, along * 0.3f), tube = bulb * 0.5f, middle = across / 2;
            if (bulb < 4)
                return;
            // Along the tube, from the bulb at the left or the bottom.
            RectangleF Place(float start, float length, float thick) => lying
                ? new RectangleF(_area.Left + start, _area.Top + middle - thick / 2, length, thick)
                : new RectangleF(_area.Left + middle - thick / 2, _area.Bottom - start - length, thick, length);
            float share = Math.Clamp(Latest, 0, 100) / 100, reach = along - bulb / 2 - tube / 2;
            using (var glass = new SolidBrush(At(Latest, 0.18)))
            using (var shape = Chrome.Rounded(Place(bulb / 2, along - bulb / 2, tube), tube / 2))
                _g.FillPath(glass, shape);
            float thin = tube * 0.62f;
            using (var fluid = new SolidBrush(At(Latest)))
            {
                using var column = Chrome.Rounded(Place(bulb / 2, Math.Max(thin, reach * share + thin / 2), thin), thin / 2);
                _g.FillPath(fluid, column);
                _g.FillEllipse(fluid, Place(0, bulb, bulb));
            }
            Disc(Faded(Color.White, 0.35), Place(bulb * 0.3f, 0, 0).X + (lying ? 0 : -bulb * 0.15f), Place(bulb * 0.65f, 0, 0).Y - (lying ? bulb * 0.15f : 0), bulb * 0.1f);
            using var mark = new Pen(Faded(_colors.Text, 0.35));
            for (int i = 1; i < 4; i++)
            {
                var tick = Place(bulb / 2 + reach * i / 4, 0, tube * 1.5f);
                if (lying)
                    _g.DrawLine(mark, tick.X, tick.Bottom - tube * 0.3f, tick.X, tick.Bottom);
                else
                    _g.DrawLine(mark, tick.Right - tube * 0.3f, tick.Y, tick.Right, tick.Y);
            }
        }

        private void PaintMeter()
        {
            _g.SmoothingMode = SmoothingMode.None;
            bool lying = W >= H;
            int along = lying ? W : H, count = Math.Clamp(along / 6, 6, 40);
            float peak = Samples.Where(s => !float.IsNaN(s.Value)).Max(s => s.Value);
            for (int i = 0; i < count; i++)
            {
                float value = 100f * (i + 0.5f) / count;
                bool top = (int)(Math.Clamp(peak, 0, 99.9f) / 100 * count) == i;
                var color = At(value, value <= Latest ? 1 : top ? 0.7 : 0.13);
                int from = along * i / count, size = Math.Max(1, along * (i + 1) / count - from - Math.Max(1, along / count / 4));
                if (lying)
                    Fill(color, _area.Left + from, _area.Top, size, H);
                else
                    Fill(color, _area.Left, _area.Bottom - from - size, W, size);
            }
        }

        private void PaintWaffle()
        {
            _g.SmoothingMode = SmoothingMode.None;
            var (columns, rows) = W >= H * 3 ? (20, 5) : W >= H * 1.6 ? (14, 7) : H >= W * 1.6 ? (7, 14) : (10, 10);
            if (H / rows < 3)
                (columns, rows) = (Math.Max(4, W / 4), Math.Max(2, H / 4));
            float cell = Math.Min(W / (float)columns, H / (float)rows), gap = cell >= 6 ? 2 : 1;
            float left = _area.Left + (W - cell * columns) / 2, bottom = _area.Bottom - (H - cell * rows) / 2;
            int count = columns * rows, lit = (int)Math.Round(Math.Clamp(Latest, 0, 100) / 100 * count);
            for (int i = 0; i < count; i++)
                Fill(At(Latest, i < lit ? 1 : 0.13), left + i % columns * cell, bottom - (i / columns + 1) * cell + gap, cell - gap, cell - gap);
        }
    }
}
