using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// What moves on a live motherboard: dots along the lines, and fans. It's drawn many times a second, so straight into the
/// pixels of the finished picture, and only a few of those.
/// </summary>
internal sealed class BoardMotion
{
    /// <summary>Dots on their way along a line.</summary>
    /// <param name="Key">The same line has the same one when the board is drawn again: its dots go on from where they were.</param>
    /// <param name="Points">In pixels from the board's upper left corner.</param>
    internal sealed record Run(string Key, PointF[] Points, Color Color, float Radius, float Spacing)
    {
        public float Length { get; } = Points.Zip(Points.Skip(1), (a, b) => MathF.Abs(a.X - b.X) + MathF.Abs(a.Y - b.Y)).Sum();

        /// <summary>How far the first one is, as a share of the way to the next.</summary>
        public double Phase { get; set; }

        /// <summary>Below 0 they go the other way.</summary>
        public float Speed { get; set; }
    }

    /// <summary>A fan's blades.</summary>
    internal sealed record Wheel(string Key, PointF Middle, float Radius, Color Color)
    {
        /// <summary>As a share of the way from one blade to the next: then it looks the same again.</summary>
        public double Phase { get; set; }

        /// <summary>Turns in a second.</summary>
        public float Speed { get; set; }
    }

    public const int BladesOfAFan = 7;
    private const int Steps = 16; // from one blade to the next

    private List<Run> _runs = new();
    private List<Wheel> _wheels = new();
    private readonly Dictionary<string, float> _targets = new();
    private float _zoom = 1;
    private RectangleF[] _covers = [];

    /// <summary>The board has been drawn (again).</summary>
    /// <param name="zoom">Pixels to one of the board's: speeds are in those.</param>
    /// <param name="covers">What the lines go behind: there are no dots over that.</param>
    public void Set(IEnumerable<Run> runs, IEnumerable<Wheel> wheels, float zoom, IEnumerable<RectangleF>? covers = null)
    {
        var (before, turned) = (_runs, _wheels);
        (_runs, _wheels, _zoom, _covers) = (runs.ToList(), wheels.ToList(), zoom, covers?.ToArray() ?? []);
        foreach (var run in _runs)
            (run.Phase, run.Speed) = before.Find(r => r.Key == run.Key) is { } was ? (was.Phase, was.Speed) : (0, _targets.GetValueOrDefault(run.Key));
        foreach (var wheel in _wheels)
            (wheel.Phase, wheel.Speed) = turned.Find(w => w.Key == wheel.Key) is { } was ? (was.Phase, was.Speed) : (0, _targets.GetValueOrDefault(wheel.Key));
    }

    /// <summary>How fast something is to move from now on. It gets there little by little.</summary>
    /// <param name="speed">Of dots in the board's pixels, of a fan in turns, a second.</param>
    public void Aim(string key, float speed) => _targets[key] = speed;

    /// <summary>How fast dots go for something that's this busy, 0 to 1. With nothing to do there are none.</summary>
    public static float SpeedOf(double busy) => busy < 0.004 ? 0 : (float)(34 + 330 * Math.Pow(Math.Min(busy, 1), 0.8));

    /// <summary>
    /// How fast a fan is seen to turn. As fast as it does, it would be a blur, or seem to go backwards, as wheels do in films:
    /// so it's about a sixtieth of that. A faster one turns faster.
    /// </summary>
    public static float TurnsOf(float rpm) => rpm <= 0 ? 0 : 1.7f * (1 - MathF.Exp(-rpm / 1500));

    /// <summary>Whether there's anything to see moving.</summary>
    public bool IsMoving => _runs.Any(r => Math.Abs(r.Speed) > 1 || Math.Abs(Target(r.Key)) > 1) || _wheels.Any(w => w.Speed > 0.01f || Target(w.Key) > 0.01f);

    private float Target(string key) => _targets.GetValueOrDefault(key);

    public void Step(double seconds)
    {
        seconds = Math.Clamp(seconds, 0, 0.25); // after a pause it goes on, and doesn't jump
        float nearer = (float)Math.Min(1, seconds * 2.5);
        foreach (var run in _runs)
        {
            run.Speed += (Target(run.Key) - run.Speed) * nearer;
            run.Phase = Fraction(run.Phase + run.Speed * _zoom * seconds / run.Spacing);
        }
        foreach (var wheel in _wheels)
        {
            wheel.Speed += (Target(wheel.Key) - wheel.Speed) * nearer;
            wheel.Phase = Fraction(wheel.Phase + wheel.Speed * seconds * BladesOfAFan);
        }
    }

    private static double Fraction(double v) => v - Math.Floor(v);

    // ---- drawing ---------------------------------------------------------------------------

    /// <summary>Draws it all as it is now.</summary>
    /// <param name="pixels">Row by row, the colors multiplied by alpha.</param>
    /// <param name="origin">Where the board is in that.</param>
    /// <param name="touched">Gets the areas something was drawn in.</param>
    public void Draw(int[] pixels, Size size, Point origin, List<Rectangle> touched)
    {
        foreach (var run in _runs)
        {
            // They fade away as they get slower, at the ends of the line, and where it goes behind something.
            float strength = Math.Min(1, Math.Abs(run.Speed) / 30);
            if (strength < 0.03f || run.Length < run.Radius * 2)
                continue;
            float fade = Math.Min(run.Spacing * 0.45f, run.Length / 4);
            // As many as fit, with the same room between them all along.
            for (double at = run.Phase * run.Spacing; at < run.Length; at += run.Spacing)
            {
                float ends = Math.Clamp((float)Math.Min(at, run.Length - at) / fade, 0, 1), left = (float)at;
                for (int i = 1; i < run.Points.Length; i++)
                {
                    var (a, b) = (run.Points[i - 1], run.Points[i]);
                    float length = MathF.Abs(a.X - b.X) + MathF.Abs(a.Y - b.Y);
                    if (left > length && i < run.Points.Length - 1)
                    {
                        left -= length;
                        continue;
                    }
                    float share = length > 0 ? left / length : 0, x = a.X + (b.X - a.X) * share, y = a.Y + (b.Y - a.Y) * share, seen = 1;
                    foreach (var c in _covers)
                    {
                        float dx = Math.Max(Math.Max(c.Left - x, x - c.Right), 0), dy = Math.Max(Math.Max(c.Top - y, y - c.Bottom), 0);
                        seen = Math.Min(seen, MathF.Sqrt(dx * dx + dy * dy) / (run.Radius * 1.8f));
                    }
                    Dot(pixels, size, origin.X + x, origin.Y + y, run.Radius, run.Color, strength * ends * seen, touched);
                    break;
                }
            }
        }
        foreach (var wheel in _wheels)
        {
            int across = (int)Math.Ceiling(wheel.Radius * 2) + 2;
            var blades = BladesOf(across, wheel.Radius, wheel.Color)[(int)(wheel.Phase * Steps) % Steps];
            Put(pixels, size, blades, across, (int)Math.Round(origin.X + wheel.Middle.X - across / 2f), (int)Math.Round(origin.Y + wheel.Middle.Y - across / 2f), touched);
        }
    }

    /// <summary>A white dot with some light in the line's color around it, wherever between the pixels it is.</summary>
    private static void Dot(int[] pixels, Size size, float x, float y, float radius, Color color, float strength, List<Rectangle> touched)
    {
        float around = radius * 2.6f;
        int left = Math.Max(0, (int)MathF.Floor(x - around)), top = Math.Max(0, (int)MathF.Floor(y - around));
        int right = Math.Min(size.Width, (int)MathF.Ceiling(x + around) + 1), bottom = Math.Min(size.Height, (int)MathF.Ceiling(y + around) + 1);
        if (left >= right || top >= bottom || strength < 0.02f)
            return;
        touched.Add(Rectangle.FromLTRB(left, top, right, bottom));
        for (int py = top; py < bottom; py++)
        {
            for (int px = left; px < right; px++)
            {
                float dx = px + 0.5f - x, dy = py + 0.5f - y, d = MathF.Sqrt(dx * dx + dy * dy);
                if (d >= around)
                    continue;
                ref int pixel = ref pixels[py * size.Width + px];
                float light = 1 - d / around;
                int glow = (int)(150 * light * light * strength), white = (int)(255 * Math.Clamp(radius + 0.5f - d, 0, 1) * strength);
                if (glow > 0)
                    pixel = Over(pixel, color.R, color.G, color.B, glow);
                if (white > 0)
                    pixel = Over(pixel, 255, 255, 255, white);
            }
        }
    }

    /// <summary>A color over a pixel whose colors are multiplied by alpha.</summary>
    private static int Over(int under, int red, int green, int blue, int alpha)
    {
        int keep = 255 - alpha;
        int C(int shift, int own) => ((under >>> shift & 255) * keep + own * alpha + 127) / 255 << shift;
        return C(24, 255) | C(16, red) | C(8, green) | C(0, blue);
    }

    private static void Put(int[] pixels, Size size, int[] sprite, int across, int x, int y, List<Rectangle> touched)
    {
        var area = Rectangle.Intersect(new Rectangle(x, y, across, across), new Rectangle(Point.Empty, size));
        if (area.IsEmpty)
            return;
        touched.Add(area);
        for (int py = area.Top; py < area.Bottom; py++)
        {
            for (int px = area.Left; px < area.Right; px++)
            {
                int over = sprite[(py - y) * across + px - x], keep = 255 - (over >>> 24);
                if (keep == 255)
                    continue;
                ref int pixel = ref pixels[py * size.Width + px];
                int C(int shift) => Math.Min(255, (over >>> shift & 255) + ((pixels[py * size.Width + px] >>> shift & 255) * keep + 127) / 255) << shift;
                pixel = C(24) | C(16) | C(8) | C(0);
            }
        }
    }

    // A fan's blades, turned a little further in each: they're the same for all fans of a size and color.
    private readonly Dictionary<(int, float, int), int[][]> _blades = new();

    private int[][] BladesOf(int across, float radius, Color color)
    {
        if (_blades.TryGetValue((across, radius, color.ToArgb()), out var ready))
            return ready;
        if (_blades.Count > 6)
            _blades.Clear(); // from other sizes of the window
        var all = new int[Steps][];
        using var bitmap = new Bitmap(across, across, PixelFormat.Format32bppPArgb);
        for (int step = 0; step < Steps; step++)
        {
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                float middle = across / 2f;
                using var blade = new SolidBrush(Color.FromArgb(215, color));
                for (int i = 0; i < BladesOfAFan; i++)
                {
                    double turn = (i + step / (double)Steps) * 2 * Math.PI / BladesOfAFan;
                    PointF Of(double along, double ahead) => new(middle + (float)(radius * (0.2 + 0.66 * along) * Math.Cos(turn + ahead)), middle + (float)(radius * (0.2 + 0.66 * along) * Math.Sin(turn + ahead)));
                    const int points = 8;
                    var edge = Enumerable.Range(0, points + 1).Select(p => p / (double)points).Select(t => Of(t, 0.75 * t))
                        .Concat(Enumerable.Range(0, points + 1).Select(p => 1 - p / (double)points).Select(t => Of(t, 0.38 + 0.6 * t))).ToArray();
                    g.FillPolygon(blade, edge);
                }
                using var hub = new SolidBrush(Color.FromArgb(0xE8, 0xEC, 0xF2));
                g.FillEllipse(hub, middle - radius * 0.2f, middle - radius * 0.2f, radius * 0.4f, radius * 0.4f);
            }
            all[step] = new int[across * across];
            var bits = bitmap.LockBits(new Rectangle(0, 0, across, across), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(bits.Scan0, all[step], 0, all[step].Length);
            bitmap.UnlockBits(bits);
        }
        return _blades[(across, radius, color.ToArgb())] = all;
    }
}
