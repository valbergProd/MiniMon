using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// Draws a model, at one size: MiniMon's own way to draw in 3D, on the processor, as the models are small and simple. Each point is drawn
/// as several, and those are mixed, so the edges are smooth. What it needs for that is kept, as it's done many times a second.
/// </summary>
internal sealed class ModelCanvas : IDisposable
{
    private int _width, _height, _fine;
    private int[] _colors = [], _plain = [], _tinted = [], _canvas = [];
    private float[] _near = [];
    private readonly DistanceField _around = new();
    private (Quaternion, float, Model3D, float)? _drawn;
    private object? _finished;
    private Bitmap? _bitmap;
    private int _top, _bottom; // the rows it's in

    /// <summary>The finished picture: premultiplied pixels, with <see cref="Reach"/> more on each side than the area it's for.</summary>
    public int[] Pixels => _canvas;
    public int Reach { get; private set; }
    public Size Size => new(_width + 2 * Reach, _height + 2 * Reach);

    public void Dispose() => _bitmap?.Dispose();

    // ---- in 3D -----------------------------------------------------------------------------

    private static readonly Vector3 Light = Vector3.Normalize(new(-0.5f, 0.75f, 0.85f)), Shine = Vector3.Normalize(Light + Vector3.UnitZ), Other = Vector3.Normalize(new(0.85f, 0.15f, 0.6f));

    /// <summary>A corner on the screen. What's between the corners goes evenly with <see cref="Near"/>, which is one divided by how far away it is.</summary>
    private struct Point3
    {
        public float X, Y, Near, U, V, Light, Shine;
    }

    /// <summary>Draws the model: plain, with its own colors and the light on it.</summary>
    /// <param name="wheels">How far its wheels have turned, in radians.</param>
    /// <param name="zoom">Pixels to one of the model's.</param>
    private void Render(Model3D model, Quaternion pose, float wheels, Size size, float zoom)
    {
        // Small ones as finely as that's worth it.
        int fine = (size.Width * size.Height) switch { <= 34_000 => 3, <= 420_000 => 2, _ => 1 };
        if ((size.Width, size.Height, fine) != (_width, _height, _fine))
        {
            (_width, _height, _fine) = (size.Width, size.Height, fine);
            _colors = new int[_width * _height * fine * fine];
            _near = new float[_colors.Length];
            _plain = new int[_width * _height];
            _tinted = new int[_plain.Length];
        }
        else
        {
            Array.Clear(_colors);
            Array.Clear(_near);
        }

        // The rows of the matrix: how far to the right, up and towards the viewer something is once it's turned.
        Vector3 right = Vector3.Transform(Vector3.UnitX, Quaternion.Conjugate(pose)), up = Vector3.Transform(Vector3.UnitY, Quaternion.Conjugate(pose)), ahead = Vector3.Transform(Vector3.UnitZ, Quaternion.Conjugate(pose));
        float away = Model3D.Distance * model.Radius, scale = zoom * fine, middleX = _width * fine / 2f, middleY = _height * fine / 2f;
        var (sin, cos) = MathF.SinCos(wheels);
        Vector3 Turned(Vector3 v) => new(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos, v.Z);
        Span<Point3> points = stackalloc Point3[3];
        foreach (ref readonly var f in model.Facets.AsSpan())
        {
            var (a, b, c, normal) = (f.A, f.B, f.C, f.Normal);
            if (f.Wheel >= 0)
            {
                var hub = model.Wheels[f.Wheel];
                Corner With(Corner k) => k with { At = Turned(k.At - hub) + hub, Normal = Turned(k.Normal) };
                (a, b, c, normal) = (With(a), With(b), With(c), Turned(normal));
            }
            // Seen from behind?
            var eye = ahead * away;
            if (Vector3.Dot(normal, eye - a.At) <= 0)
                continue;
            for (int i = 0; i < 3; i++)
            {
                ref readonly var k = ref (i == 0 ? ref a : ref i == 1 ? ref b : ref c);
                ref var p = ref points[i];
                float near = away / (away - Vector3.Dot(ahead, k.At));
                p.X = middleX + Vector3.Dot(right, k.At) * near * scale;
                p.Y = middleY - Vector3.Dot(up, k.At) * near * scale;
                p.Near = near;
                p.U = k.U * near;
                p.V = k.V * near;
                var n = new Vector3(Vector3.Dot(right, k.Normal), Vector3.Dot(up, k.Normal), Vector3.Dot(ahead, k.Normal));
                p.Light = 0.36f + 0.09f * n.Y + 0.66f * Math.Max(0, Vector3.Dot(n, Light)) + 0.36f * Math.Max(0, Vector3.Dot(n, Other));
                float shine = f.Gloss > 0 ? Math.Max(0, Vector3.Dot(n, Shine)) : 0;
                shine *= shine;
                shine *= shine;
                shine *= shine;
                p.Shine = shine * shine * shine * f.Gloss * 120; // to the 24th
            }
            Fill(in points[0], in points[1], in points[2], f.Color, f.Skin);
        }
        Mix();
    }

    private void Fill(in Point3 a, in Point3 b, in Point3 c, int color, Skin? skin)
    {
        int width = _width * _fine, height = _height * _fine;
        float abX = b.X - a.X, abY = b.Y - a.Y, acX = c.X - a.X, acY = c.Y - a.Y, twice = abX * acY - abY * acX;
        if (Math.Abs(twice) < 1e-4f)
            return;
        float one = 1 / twice;
        // How much something changes from one pixel to the next, to the right and down.
        (float X, float Y) Slope(float fa, float fb, float fc) => (((fb - fa) * acY - (fc - fa) * abY) * one, ((fc - fa) * abX - (fb - fa) * acX) * one);
        var near = Slope(a.Near, b.Near, c.Near);
        var light = Slope(a.Light, b.Light, c.Light);
        var shine = Slope(a.Shine, b.Shine, c.Shine);
        (float X, float Y) u = default, v = default;
        int[] texels = [];
        int across = 0, down = 0;
        if (skin is not null)
        {
            u = Slope(a.U, b.U, c.U);
            v = Slope(a.V, b.V, c.V);
            // The size of the skin that has about a point for each pixel.
            var full = skin.Sizes[0];
            float uv = Math.Abs((b.U / b.Near - a.U / a.Near) * (c.V / c.Near - a.V / a.Near) - (b.V / b.Near - a.V / a.Near) * (c.U / c.Near - a.U / a.Near)) * full.Width * full.Height;
            int level = Math.Clamp((int)MathF.Round(0.5f * MathF.Log2(Math.Max(uv / Math.Abs(twice), 1e-6f)) - 0.1f), 0, skin.Sizes.Length - 1);
            (texels, across, down) = (skin.Sizes[level].Data, skin.Sizes[level].Width, skin.Sizes[level].Height);
        }
        int cr = color >> 16 & 255, cg = color >> 8 & 255, cb = color & 255;
        float topmost = Math.Min(a.Y, Math.Min(b.Y, c.Y)), lowest = Math.Max(a.Y, Math.Max(b.Y, c.Y));
        int first = Math.Max(0, (int)MathF.Ceiling(topmost - 0.5f)), last = Math.Min(height - 1, (int)MathF.Ceiling(lowest - 0.5f) - 1);
        var (colors, nears) = (_colors, _near);
        for (int y = first; y <= last; y++)
        {
            float at = y + 0.5f, from = float.MaxValue, to = float.MinValue;
            void Cross(in Point3 p, in Point3 q)
            {
                if (p.Y <= at == q.Y <= at)
                    return;
                float x = p.X + (at - p.Y) * (q.X - p.X) / (q.Y - p.Y);
                (from, to) = (Math.Min(from, x), Math.Max(to, x));
            }
            Cross(in a, in b);
            Cross(in b, in c);
            Cross(in c, in a);
            if (from > to)
                continue;
            int start = Math.Max(0, (int)MathF.Ceiling(from - 0.5f)), end = Math.Min(width - 1, (int)MathF.Ceiling(to - 0.5f) - 1);
            float dx = start + 0.5f - a.X, dy = at - a.Y;
            float n = a.Near + near.X * dx + near.Y * dy, l = a.Light + light.X * dx + light.Y * dy, s = a.Shine + shine.X * dx + shine.Y * dy;
            float tu = a.U + u.X * dx + u.Y * dy, tv = a.V + v.X * dx + v.Y * dy;
            for (int i = y * width + start, stop = y * width + end; i <= stop; i++, n += near.X, l += light.X, s += shine.X, tu += u.X, tv += v.X)
            {
                if (n <= nears[i])
                    continue;
                if (skin is not null)
                {
                    float back = 1 / n;
                    int tx = Math.Clamp((int)(tu * back * across), 0, across - 1), ty = Math.Clamp((int)(tv * back * down), 0, down - 1);
                    int t = texels[ty * across + tx];
                    if (t >>> 24 < 128)
                        continue;
                    (cr, cg, cb) = (t >> 16 & 255, t >> 8 & 255, t & 255);
                }
                nears[i] = n;
                int bright = (int)(l * 256), more = (int)s;
                colors[i] = unchecked((int)0xFF000000) | Math.Clamp((cr * bright >> 8) + more, 0, 255) << 16 | Math.Clamp((cg * bright >> 8) + more, 0, 255) << 8 | Math.Clamp((cb * bright >> 8) + more, 0, 255);
            }
        }
    }

    /// <summary>The picture from the finer one.</summary>
    private void Mix()
    {
        int fine = _fine, wide = _width * fine, all = fine * fine;
        (_top, _bottom) = (_height, 0);
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                int r = 0, g = 0, b = 0, count = 0;
                for (int j = 0, row = y * fine * wide + x * fine; j < fine; j++, row += wide)
                {
                    for (int i = 0; i < fine; i++)
                    {
                        int v = _colors[row + i];
                        if (v == 0)
                            continue;
                        count++;
                        r += v >> 16 & 255;
                        g += v >> 8 & 255;
                        b += v & 255;
                    }
                }
                if (count == 0)
                {
                    _plain[y * _width + x] = 0;
                    continue;
                }
                _plain[y * _width + x] = count * 255 / all << 24 | r / count << 16 | g / count << 8 | b / count;
                (_top, _bottom) = (Math.Min(_top, y), y + 1);
            }
        }
    }

    /// <summary>A model from the front, in its own colors.</summary>
    public static Pixels Still(Model3D model, Size size)
    {
        using var canvas = new ModelCanvas();
        canvas.Render(model, ModelSpin.Pose(-28, 14, 0), 0, size, model.ZoomIn(size, PictureLook.Default));
        return new Pixels(size.Width, size.Height, canvas._plain);
    }

    // ---- and all that goes with it ---------------------------------------------------------

    /// <summary>Draws it as it is now: turned like this, in its color, with its outline and glow. If nothing has changed, it's still there.</summary>
    /// <returns>Whether it was drawn again.</returns>
    public bool Draw(Model3D model, Quaternion pose, float wheels, PictureNow now)
    {
        var look = now.Look;
        float zoom = model.ZoomIn(now.Area.Size, look);
        bool another = (_width, _height) != (now.Area.Width, now.Area.Height) || _drawn != (pose, wheels, model, zoom);
        if (another)
        {
            Render(model, pose, wheels, now.Area.Size, zoom);
            _drawn = (pose, wheels, model, zoom);
        }
        var color = Tint.ColorOf(now.Level, look, now.WarmFrom, now.HotAbove, now.Palette);
        var around = Tint.AroundOf(now.Level, look, now.WarmFrom, now.HotAbove, now.Palette);
        int reach = (Surround.ReachOf(look, now.Scale) + 1) / 2 * 2; // even, see DistanceField
        object wanted = (color, look.Strength, look.FillModel ? now.Level.Load : null, reach, now.Scale, look.Outline, look.OutlineColor ?? around, look.Glow, look.GlowStrength, look.GlowColor ?? around, look.Moves);
        if (!another && wanted.Equals(_finished))
            return false;
        _finished = wanted;

        // Up to the load: of how high it is now.
        double level = look.FillModel && now.Level.Load is int full && _bottom > _top ? 1 - (_top + (_bottom - _top) * (1 - Math.Clamp(full, 0, 100) / 100.0)) / _height : 1;
        Tint.Into(_tinted, new Pixels(_width, _height, _plain), model.Tones, color, look.Strength / 100.0, level);
        Reach = reach;
        var size = Size;
        if (_canvas.Length != size.Width * size.Height)
            _canvas = new int[size.Width * size.Height];
        if (reach == 0)
        {
            for (int i = 0; i < _canvas.Length; i++)
                _canvas[i] = Surround.Multiplied(_tinted[i]);
            return true;
        }
        if (look.Moves && reach >= 14)
            _around.MeasureQuickly(_plain, _width, _height, reach);
        else
            _around.Measure(_plain, _width, _height, reach);
        Surround.Paint(_around.Values, _canvas, _canvas.Length, Surround.WidthOf(look, now.Scale), look.OutlineColor ?? around, look.Glow * now.Scale, look.GlowStrength, look.GlowColor ?? around);
        for (int y = _top; y < _bottom; y++)
            for (int x = 0, i = y * _width, to = (y + reach) * size.Width + reach; x < _width; x++, i++, to++)
                if (_tinted[i] != 0)
                    _canvas[to] = Surround.Over(Surround.Multiplied(_tinted[i]), _canvas[to]);
        return true;
    }

    /// <summary>The same as a bitmap, to draw it where not everything is pixels.</summary>
    /// <param name="again">Whether it was drawn again since the last time.</param>
    public Bitmap Bitmap(bool again)
    {
        var size = Size;
        if (_bitmap?.Size != size)
        {
            _bitmap?.Dispose();
            _bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            again = true;
        }
        if (again || _stale)
        {
            var bits = _bitmap.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(_canvas, 0, bits.Scan0, size.Width * size.Height);
            _bitmap.UnlockBits(bits);
            _stale = false;
        }
        return _bitmap;
    }

    private bool _stale;

    /// <summary>Straight over a finished picture's premultiplied pixels.</summary>
    /// <param name="at">Where its upper left corner goes.</param>
    public Rectangle Over(int[] pixels, Size size, Point at)
    {
        _stale = true; // the bitmap, if there's one
        var its = new Rectangle(at, Size);
        its = Rectangle.FromLTRB(its.Left, its.Top + _top, its.Right, its.Top + _bottom + 2 * Reach); // only the rows it's in
        its.Intersect(new Rectangle(Point.Empty, size));
        for (int y = its.Top; y < its.Bottom; y++)
        {
            for (int x = its.Left, from = (y - at.Y) * Size.Width + its.Left - at.X, to = y * size.Width + its.Left; x < its.Right; x++, from++, to++)
                if (_canvas[from] != 0)
                    pixels[to] = Surround.Over(_canvas[from], pixels[to]);
        }
        return its;
    }
}
