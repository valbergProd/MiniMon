using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// What moves on a live motherboard: dots along the lines, fans, the fans in the graphics card's picture, and a part that shakes. It's drawn
/// many times a second, so straight into the pixels of the finished picture, and only a few of those.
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

    /// <summary>A fan in a part's picture: what's inside its circle turns, as a real one does.</summary>
    /// <param name="Key">Its own, to go on from where it was; and <paramref name="Speed"/>, the one its speed is aimed by: all of a card's fans have the same.</param>
    /// <param name="Part">The part it's on: it shakes with that.</param>
    /// <param name="Middle">In pixels from the board's upper left corner.</param>
    /// <param name="Square">The piece of the picture it's in, there too.</param>
    /// <param name="Full">That piece where the picture has its color, the colors multiplied by alpha; and <paramref name="Idle"/>, where it hasn't.</param>
    /// <param name="Edge">Down to where it hasn't, from the board's upper edge: a picture can be as full as its part is busy, and a fan doesn't turn that along.</param>
    internal sealed record Rotor(string Key, string Speed, string Part, PointF Middle, float Radius, Rectangle Square, int[] Full, int[] Idle, float Edge)
    {
        /// <summary>How far it has turned, as a share of once around.</summary>
        public double Turned { get; set; }

        /// <summary>Turns in a second.</summary>
        public float Fast { get; set; }
    }

    /// <summary>A part that shakes: it isn't a piece of the board's picture then, but drawn over it, a little beside its place each time.</summary>
    /// <param name="Area">Where it is, with its light, in pixels from the board's upper left corner.</param>
    /// <param name="Pixels">Row by row, the colors multiplied by alpha.</param>
    internal sealed record Shaker(string Key, Rectangle Area, int[] Pixels);

    public const int BladesOfAFan = 7;
    private const int Steps = 16; // from one blade to the next

    /// <summary>How long a part shakes, in seconds.</summary>
    public const double ShakesFor = 1;

    private List<Run> _runs = new();
    private List<Wheel> _wheels = new();
    private List<Rotor> _rotors = new();
    private List<Shaker> _shakers = new();
    private readonly Dictionary<string, float> _targets = new();
    private float _zoom = 1;
    private RectangleF[] _covers = [];
    private Rectangle[] _over = [];
    private double _shaken; // for how long, in seconds: where they are goes by that

    /// <summary>The board has been drawn (again).</summary>
    /// <param name="zoom">Pixels to one of the board's: speeds are in those.</param>
    /// <param name="covers">What the lines go behind: there are no dots over that.</param>
    /// <param name="over">What's on top of the parts, as their texts: a part that turns or shakes does so behind that.</param>
    public void Set(IEnumerable<Run> runs, IEnumerable<Wheel> wheels, float zoom, IEnumerable<RectangleF>? covers = null,
        IEnumerable<Rotor>? rotors = null, IEnumerable<Shaker>? shakers = null, IEnumerable<Rectangle>? over = null)
    {
        var (before, turned, turning) = (_runs, _wheels, _rotors);
        (_runs, _wheels, _zoom, _covers) = (runs.ToList(), wheels.ToList(), zoom, covers?.ToArray() ?? []);
        (_rotors, _shakers, _over) = (rotors?.ToList() ?? [], shakers?.ToList() ?? [], over?.ToArray() ?? []);
        foreach (var run in _runs)
            (run.Phase, run.Speed) = before.Find(r => r.Key == run.Key) is { } was ? (was.Phase, was.Speed) : (0, _targets.GetValueOrDefault(run.Key));
        foreach (var wheel in _wheels)
            (wheel.Phase, wheel.Speed) = turned.Find(w => w.Key == wheel.Key) is { } was ? (was.Phase, was.Speed) : (0, _targets.GetValueOrDefault(wheel.Key));
        foreach (var rotor in _rotors)
            (rotor.Turned, rotor.Fast) = turning.Find(r => r.Key == rotor.Key) is { } was ? (was.Turned, was.Fast) : (0, _targets.GetValueOrDefault(rotor.Speed));
        if (_shakers.Count == 0)
            _shaken = 0;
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

    /// <summary>The same for the fans in a card's picture. Those have up to twice as many blades, so half of it is as fast as they can seem to turn.</summary>
    public static float CardTurnsOf(float rpm) => TurnsOf(rpm) / 2;

    /// <summary>Whether there's anything to see moving.</summary>
    public bool IsMoving => _runs.Any(r => Math.Abs(r.Speed) > 1 || Math.Abs(Target(r.Key)) > 1) || _wheels.Any(w => w.Speed > 0.01f || Target(w.Key) > 0.01f)
        || _rotors.Any(r => r.Fast > 0.005f || Target(r.Speed) > 0.005f) || _shakers.Count > 0;

    /// <summary>Whether a part shakes right now.</summary>
    public bool IsShaking => _shakers.Count > 0;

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
        foreach (var rotor in _rotors)
        {
            rotor.Fast += (Target(rotor.Speed) - rotor.Fast) * nearer;
            rotor.Turned = Fraction(rotor.Turned + rotor.Fast * seconds);
        }
        if (_shakers.Count > 0)
            _shaken += seconds;
    }

    /// <summary>
    /// How far beside its place a part that shakes is now, in pixels. It trembles: fast, and never the same way twice, which two speeds that
    /// don't go together give. On a small board it's less, but never so little that it can't be seen.
    /// </summary>
    private Point ShakeOf(string part)
    {
        int which = _shakers.FindIndex(s => s.Key == part);
        if (which < 0)
            return Point.Empty;
        float reach = Math.Clamp(8 * _zoom, 2, 7);
        double t = _shaken * 2 * Math.PI;
        return new((int)MathF.Round(reach * (float)Math.Sin(t * 12.7 + which * 2.1)), (int)MathF.Round(reach * 0.75f * (float)Math.Sin(t * 16.9 + 1.3 + which)));
    }

    private static double Fraction(double v) => v - Math.Floor(v);

    // ---- drawing ---------------------------------------------------------------------------

    /// <summary>Draws it all as it is now.</summary>
    /// <param name="pixels">Row by row, the colors multiplied by alpha.</param>
    /// <param name="origin">Where the board is in that.</param>
    /// <param name="touched">Gets the areas something was drawn in.</param>
    public void Draw(int[] pixels, Size size, Point origin, List<Rectangle> touched)
    {
        // What shakes is below the dots, as it is when it stands still.
        foreach (var shaker in _shakers)
        {
            var by = ShakeOf(shaker.Key);
            Put(pixels, size, shaker.Pixels, shaker.Area.Size, origin.X + shaker.Area.X + by.X, origin.Y + shaker.Area.Y + by.Y, origin, touched);
        }
        foreach (var rotor in _rotors)
            Turn(pixels, size, rotor, origin, touched);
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

    /// <summary>A picture over the pixels, but not where something is on top of the parts.</summary>
    private void Put(int[] pixels, Size size, int[] sprite, Size its, int x, int y, Point origin, List<Rectangle> touched)
    {
        var area = Rectangle.Intersect(new Rectangle(x, y, its.Width, its.Height), new Rectangle(Point.Empty, size));
        if (area.IsEmpty)
            return;
        touched.Add(area);
        var over = Over(area, origin);
        for (int py = area.Top; py < area.Bottom; py++)
        {
            for (int px = area.Left; px < area.Right; px++)
            {
                int above = sprite[(py - y) * its.Width + px - x];
                if (above >>> 24 != 0 && !IsUnder(over, px, py))
                    pixels[py * size.Width + px] = Onto(pixels[py * size.Width + px], above);
            }
        }
    }

    /// <summary>What's on top of the parts in an area, in the pixels' own places.</summary>
    private Rectangle[] Over(Rectangle area, Point origin) => _over.Length == 0 ? _over
        : _over.Select(o => new Rectangle(o.X + origin.X, o.Y + origin.Y, o.Width, o.Height)).Where(area.IntersectsWith).ToArray();

    private static bool IsUnder(Rectangle[] over, int x, int y)
    {
        foreach (var o in over)
            if (o.Contains(x, y))
                return true;
        return false;
    }

    /// <summary>A pixel over another: the colors of both are multiplied by alpha.</summary>
    private static int Onto(int under, int above)
    {
        int keep = 255 - (above >>> 24);
        if (keep == 0)
            return above;
        int C(int shift) => Math.Min(255, (above >>> shift & 255) + ((under >>> shift & 255) * keep + 127) / 255) << shift;
        return C(24) | C(16) | C(8) | C(0);
    }

    /// <summary>
    /// A fan in a picture, turned as far as it is: each pixel in its circle is the one that was there before the fan turned. Which of its two
    /// colors that has goes by where it is now, not by where it was.
    /// </summary>
    private void Turn(int[] pixels, Size size, Rotor rotor, Point origin, List<Rectangle> touched)
    {
        var by = ShakeOf(rotor.Part);
        float radius = rotor.Radius, x = origin.X + rotor.Middle.X + by.X, y = origin.Y + rotor.Middle.Y + by.Y;
        var area = Rectangle.Intersect(Rectangle.FromLTRB((int)MathF.Floor(x - radius - 1), (int)MathF.Floor(y - radius - 1), (int)MathF.Ceiling(x + radius + 1), (int)MathF.Ceiling(y + radius + 1)), new Rectangle(Point.Empty, size));
        if (area.IsEmpty || radius < 1 || rotor.Square.Width < 2 || rotor.Square.Height < 2)
            return;
        touched.Add(area);
        var over = Over(area, origin);
        var (sin, cos) = Math.SinCos(rotor.Turned * 2 * Math.PI);
        // Where the fan's middle is in its piece of the picture, and where that changes its color, here.
        float middleX = rotor.Middle.X - rotor.Square.X, middleY = rotor.Middle.Y - rotor.Square.Y, edge = origin.Y + by.Y + rotor.Edge;
        var (wide, high) = (rotor.Square.Width, rotor.Square.Height);
        for (int py = area.Top; py < area.Bottom; py++)
        {
            float colored = Math.Clamp(py + 1 - edge, 0, 1);
            for (int px = area.Left; px < area.Right; px++)
            {
                float dx = px + 0.5f - x, dy = py + 0.5f - y, far = MathF.Sqrt(dx * dx + dy * dy);
                if (far >= radius + 0.5f || IsUnder(over, px, py))
                    continue;
                // Turned back, between four pixels of the piece.
                float fromX = Math.Clamp((float)(cos * dx + sin * dy) + middleX - 0.5f, 0, wide - 1.001f), fromY = Math.Clamp((float)(cos * dy - sin * dx) + middleY - 0.5f, 0, high - 1.001f);
                int left = (int)fromX, top = (int)fromY, at = top * wide + left, right = (int)((fromX - left) * 256), down = (int)((fromY - top) * 256);
                int Mixed(int[] from)
                {
                    int a = from[at], b = from[at + 1], c = from[at + wide], d = from[at + wide + 1];
                    int C(int shift) => (((a >>> shift & 255) * (256 - right) + (b >>> shift & 255) * right) * (256 - down) + ((c >>> shift & 255) * (256 - right) + (d >>> shift & 255) * right) * down + 32768 >> 16) << shift;
                    return C(24) | C(16) | C(8) | C(0);
                }
                int above = colored >= 1 ? Mixed(rotor.Full) : colored <= 0 ? Mixed(rotor.Idle) : Between(Mixed(rotor.Idle), Mixed(rotor.Full), (int)(colored * 256));
                // Its rim is soft, so no edge is seen where it meets what stands still.
                int seen = (int)(Math.Clamp(radius + 0.5f - far, 0, 1) * 256);
                if (seen < 256)
                    above = Between(0, above, seen);
                if (above >>> 24 != 0)
                    pixels[py * size.Width + px] = Onto(pixels[py * size.Width + px], above);
            }
        }
    }

    private static int Between(int a, int b, int share)
    {
        int C(int shift) => ((a >>> shift & 255) * (256 - share) + (b >>> shift & 255) * share >> 8) << shift;
        return C(24) | C(16) | C(8) | C(0);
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
