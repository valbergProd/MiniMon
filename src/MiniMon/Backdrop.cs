using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// What's behind the text in a see-through window: taken from the screen where the window is, leaving
/// out the pixels the window has drawn itself (see <see cref="LayeredSurface.Drawn"/>). From that the
/// text's and the frame's colors are made lighter or darker, so they can be told apart from it.
/// </summary>
internal sealed class Backdrop
{
    private const int Cell = 8; // px: it's kept as averages over squares of this size

    private readonly int _across, _down;
    private readonly float[] _r, _g, _b; // linear light, or -1 where the window has drawn all of it
    private readonly Color _average;

    private Backdrop(int across, int down, float[] r, float[] g, float[] b)
    {
        (_across, _down, _r, _g, _b) = (across, down, r, g, b);
        _average = AverageOf(0, 0, across, down) ?? Color.FromArgb(0x1C, 0x1C, 0x1E);
    }

    /// <summary>The whole window's, on average.</summary>
    public Color Average => _average;

    /// <summary>Looks at the screen behind a window; null if that can't be seen.</summary>
    /// <param name="drawn">Which of the window's pixels it has drawn itself, row by row.</param>
    public static Backdrop? Of(Rectangle window, bool[] drawn)
    {
        int w = window.Width, h = window.Height;
        if (w <= 0 || h <= 0 || drawn.Length != w * h)
            return null;
        var pixels = new int[w * h];
        using (var bitmap = new Bitmap(w, h, PixelFormat.Format32bppRgb))
        {
            using (var g = Graphics.FromImage(bitmap))
            {
                var to = g.GetHdc();
                var screen = GetDC(IntPtr.Zero);
                bool seen = BitBlt(to, 0, 0, w, h, screen, window.X, window.Y, 0x00CC0020 /* SRCCOPY */);
                ReleaseDC(IntPtr.Zero, screen);
                g.ReleaseHdc(to);
                if (!seen)
                    return null; // the lock screen, or a UAC prompt
            }
            var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            bitmap.UnlockBits(data);
        }
        return Of(pixels, drawn, w, h);
    }

    /// <summary>The same from pixels (0xRRGGBB).</summary>
    public static Backdrop Of(int[] pixels, bool[] drawn, int w, int h)
    {
        int across = (w + Cell - 1) / Cell, down = (h + Cell - 1) / Cell;
        var (r, g, b, n) = (new float[across * down], new float[across * down], new float[across * down], new int[across * down]);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (drawn[i])
                    continue;
                int cell = y / Cell * across + x / Cell, p = pixels[i];
                r[cell] += Linear[(p >> 16) & 0xFF];
                g[cell] += Linear[(p >> 8) & 0xFF];
                b[cell] += Linear[p & 0xFF];
                n[cell]++;
            }
        }
        for (int i = 0; i < n.Length; i++)
        {
            if (n[i] == 0)
                r[i] = -1;
            else
                (r[i], g[i], b[i]) = (r[i] / n[i], g[i] / n[i], b[i] / n[i]);
        }
        return new Backdrop(across, down, r, g, b);
    }

    /// <summary>The color behind a part of the window, on average.</summary>
    public Color Behind(Rectangle area)
    {
        // With a bit around it: there's text in most of it.
        int left = Math.Max(0, (area.Left - Cell) / Cell), top = Math.Max(0, (area.Top - Cell) / Cell);
        return AverageOf(left, top, Math.Min(_across, (area.Right + Cell) / Cell + 1), Math.Min(_down, (area.Bottom + Cell) / Cell + 1)) ?? _average;
    }

    private Color? AverageOf(int left, int top, int right, int bottom)
    {
        float r = 0, g = 0, b = 0;
        int n = 0;
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                int i = y * _across + x;
                if (_r[i] < 0)
                    continue;
                (r, g, b) = (r + _r[i], g + _g[i], b + _b[i]);
                n++;
            }
        }
        static int Byte(float linear) => (int)Math.Round(255 * (linear <= 0.0031308f ? 12.92f * linear : 1.055f * MathF.Pow(linear, 1 / 2.4f) - 0.055f));
        return n == 0 ? null : Color.FromArgb(Byte(r / n), Byte(g / n), Byte(b / n));
    }

    /// <summary>Whether it's lighter or darker than another somewhere, enough for other colors.</summary>
    public bool DiffersFrom(Backdrop? other)
    {
        if (other is null || other._across != _across || other._down != _down)
            return true;
        static double Lightness(float r, float g, float b) => Math.Sqrt(0.2126 * r + 0.7152 * g + 0.0722 * b);
        for (int i = 0; i < _r.Length; i++)
        {
            if (_r[i] >= 0 && other._r[i] >= 0 && Math.Abs(Lightness(_r[i], _g[i], _b[i]) - Lightness(other._r[i], other._g[i], other._b[i])) > 0.08)
                return true;
        }
        return false;
    }

    /// <summary>
    /// A color that can be told apart from what's behind it: the same if it already can, else lighter
    /// or darker, whichever way there's more room.
    /// </summary>
    /// <param name="contrast">How far apart (see <see cref="Look.Contrast"/>): text needs 4.5, and as small as this a bit more.</param>
    public static Color Readable(Color color, Color behind, double contrast = 5.5)
    {
        if (Look.Contrast(color, behind) >= contrast)
            return color;
        // Lighter unless darker is clearly better: on a medium gray it mustn't go back and forth.
        var towards = Look.Contrast(Color.Black, behind) > 1.15 * Look.Contrast(Color.White, behind) ? Color.Black : Color.White;
        // Not all the way: a color means something, such as hot, and there's a rim around it where it can't be told apart enough.
        const double most = 0.76;
        for (double share = 0.08; share < most; share += 0.04)
        {
            var mixed = Look.Mix(color, towards, share);
            if (Look.Contrast(mixed, behind) >= contrast)
                return mixed;
        }
        return Look.Mix(color, towards, most);
    }

    /// <summary>A color that goes around text to keep it apart from what's behind: light around text that's darker than that, dark around text that's lighter.</summary>
    public static Color RimOf(Color text, Color behind) => Look.Contrast(text, Color.Black) < Look.Contrast(behind, Color.Black) ? Color.White : Color.FromArgb(0x10, 0x10, 0x12);

    // How much light a color's 0 to 255 is.
    private static readonly float[] Linear = Enumerable.Range(0, 256).Select(v => v <= 10 ? v / 255f / 12.92f : MathF.Pow((v / 255f + 0.055f) / 1.055f, 2.4f)).ToArray();

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(IntPtr to, int x, int y, int width, int height, IntPtr from, int fromX, int fromY, int operation);
}
