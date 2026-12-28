using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// Shows a window with a see-through background: the background and each layer on it have their own
/// opacity. Windows' own window opacity can only fade everything together, so every pixel is worked
/// out here. A layer is drawn twice, on black and on white: where the two differ, what's below shows
/// through, and by how much gives the layer's own edges (text smoothing included).
/// </summary>
internal sealed class LayeredSurface : IDisposable
{
    private Size _size;
    private Bitmap? _onBlack, _onWhite;
    private int[] _black = Array.Empty<int>(), _white = Array.Empty<int>();
    private float[] _a = Array.Empty<float>(), _r = Array.Empty<float>(), _g = Array.Empty<float>(), _b = Array.Empty<float>();
    private IntPtr _dc, _dib, _previous, _bits;

    /// <summary>Draws what moves over the finished picture (premultiplied pixels, row by row), and says where: see <see cref="Move"/>.</summary>
    public Action<int[], Size, List<Rectangle>>? Moving { get; set; }

    private int[] _shown = Array.Empty<int>(); // the finished picture with that on it
    private readonly List<Rectangle> _touched = new(), _before = new(); // where that is now, and where it was
    private IntPtr _update; // what Windows is told each time, in memory of its own

    /// <summary>Which pixels a layer has drawn something in, row by row; the others show what's behind the window.</summary>
    public bool[] Drawn { get; private set; } = Array.Empty<bool>();

    /// <param name="area">Where the background is in the window; outside it there's only what the layers draw.</param>
    /// <param name="cornerRadius">Rounds the background's corners; 0 leaves them square.</param>
    /// <param name="layers">From the bottom up. Each is drawn twice, and mustn't clear the background.</param>
    public void Show(IntPtr window, Size size, Rectangle area, Color background, double backgroundOpacity, int cornerRadius, params (double Opacity, Action<Graphics> Paint)[] layers)
    {
        if (size.Width <= 0 || size.Height <= 0)
            return;
        if (size != _size)
            Allocate(size);

        // Premultiplied, as Windows wants it. The background is never quite gone: a pixel with alpha 0
        // lets the mouse through, and the window must stay draggable.
        const float least = 1.01f / 255;
        float full = Math.Max((float)backgroundOpacity, least);
        void Fill(float opacity, int start, int count)
        {
            Array.Fill(_a, 255 * opacity, start, count);
            Array.Fill(_r, background.R * opacity, start, count);
            Array.Fill(_g, background.G * opacity, start, count);
            Array.Fill(_b, background.B * opacity, start, count);
        }
        Fill(least, 0, _a.Length);
        area.Intersect(new Rectangle(Point.Empty, size));
        for (int y = area.Top; y < area.Bottom; y++)
            Fill(full, y * size.Width + area.Left, area.Width);
        int radius = Math.Min(cornerRadius, Math.Min(area.Width, area.Height) / 2);
        for (int y = 0; y < radius; y++)
        {
            for (int x = 0; x < radius; x++)
            {
                double dx = radius - x - 0.5, dy = radius - y - 0.5;
                float inside = (float)Math.Clamp(radius - Math.Sqrt(dx * dx + dy * dy) + 0.5, 0, 1);
                if (inside >= 1)
                    continue;
                float opacity = least + (full - least) * inside;
                foreach (int row in new[] { area.Top + y, area.Bottom - 1 - y })
                {
                    Fill(opacity, row * size.Width + area.Left + x, 1);
                    Fill(opacity, row * size.Width + area.Right - 1 - x, 1);
                }
            }
        }

        Array.Clear(Drawn);
        foreach (var (opacity, paint) in layers)
        {
            float o = (float)opacity;
            Draw(_onBlack!, Color.Black, paint, _black);
            Draw(_onWhite!, Color.White, paint, _white);
            for (int i = 0; i < _black.Length; i++)
            {
                int k = _black[i], w = _white[i];
                int kr = (k >> 16) & 0xFF, kg = (k >> 8) & 0xFF, kb = k & 0xFF;
                int see = ((w >> 16) & 0xFF) - kr + ((w >> 8) & 0xFF) - kg + (w & 0xFF) - kb; // 765: nothing drawn here
                if (see >= 765)
                    continue;
                float covers = (1 - Math.Max(see, 0) / 765f) * o, through = 1 - covers;
                Drawn[i] |= covers > 0.02f;
                _a[i] = 255 * covers + _a[i] * through;
                _r[i] = kr * o + _r[i] * through;
                _g[i] = kg * o + _g[i] * through;
                _b[i] = kb * o + _b[i] * through;
            }
        }
        for (int i = 0; i < _black.Length; i++)
            _black[i] = Pack(_a[i], _r[i], _g[i], _b[i]);

        _touched.Clear();
        if (Moving is not null)
        {
            if (_shown.Length != _black.Length)
                _shown = new int[_black.Length];
            Array.Copy(_black, _shown, _black.Length);
            Moving(_shown, size, _touched);
        }
        Marshal.Copy(Moving is null ? _black : _shown, 0, _bits, _black.Length);
        var screen = GetDC(IntPtr.Zero);
        var newSize = new Native(size.Width, size.Height);
        var origin = new Native(0, 0);
        var blend = new Blend { SourceConstantAlpha = 255, AlphaFormat = 1 /* AC_SRC_ALPHA */ };
        UpdateLayeredWindow(window, screen, IntPtr.Zero, ref newSize, _dc, ref origin, 0, ref blend, 2 /* ULW_ALPHA */);
        ReleaseDC(IntPtr.Zero, screen);
    }

    /// <summary>
    /// Another step of what moves, over the picture as it was shown last. It's done many times a second, so only where that was and is now
    /// is drawn and handed to Windows, and nothing else of the window is.
    /// </summary>
    public void Move(IntPtr window)
    {
        if (Moving is null || _size.IsEmpty || _shown.Length != _black.Length)
            return;
        (int width, var whole) = (_size.Width, new Rectangle(Point.Empty, _size));
        _before.Clear();
        _before.AddRange(_touched);
        foreach (var r in _before)
            for (int y = r.Top; y < r.Bottom; y++)
                Array.Copy(_black, y * width + r.Left, _shown, y * width + r.Left, r.Width);
        _touched.Clear();
        Moving(_shown, _size, _touched);
        var all = Rectangle.Empty;
        foreach (var r in _before.Concat(_touched))
        {
            all = all.IsEmpty ? r : Rectangle.Union(all, r);
            for (int y = r.Top; y < r.Bottom; y++)
                Marshal.Copy(_shown, y * width + r.Left, _bits + (y * width + r.Left) * 4, r.Width);
        }
        all.Intersect(whole);
        if (all.IsEmpty)
            return;

        if (_update == IntPtr.Zero)
            _update = Marshal.AllocHGlobal(64);
        IntPtr size = _update, origin = _update + 8, blend = _update + 16, dirty = _update + 24;
        Marshal.StructureToPtr(new Native(_size.Width, _size.Height), size, false);
        Marshal.StructureToPtr(new Native(0, 0), origin, false);
        Marshal.StructureToPtr(new Blend { SourceConstantAlpha = 255, AlphaFormat = 1 /* AC_SRC_ALPHA */ }, blend, false);
        Marshal.Copy(new[] { all.Left, all.Top, all.Right, all.Bottom }, 0, dirty, 4);
        var update = new Update { Length = Marshal.SizeOf<Update>(), Size = size, SourceDc = _dc, SourcePoint = origin, Blend = blend, Flags = 2 /* ULW_ALPHA */, Dirty = dirty };
        UpdateLayeredWindowIndirect(window, ref update);
    }

    private static int Pack(double a, double r, double g, double b)
    {
        int alpha = Math.Clamp((int)(a + 0.5), 0, 255);
        // A color can't be stronger than its alpha.
        int Part(double v) => Math.Clamp((int)(v + 0.5), 0, alpha);
        return alpha << 24 | Part(r) << 16 | Part(g) << 8 | Part(b);
    }

    private static void Draw(Bitmap bitmap, Color clear, Action<Graphics> paint, int[] pixels)
    {
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(clear);
            // ClearType adjusts text to what's behind it, so it would differ between black and white
            // and leave dark specks around the letters.
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            paint(g);
        }
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        bitmap.UnlockBits(data);
    }

    private void Allocate(Size size)
    {
        Free();
        _size = size;
        _onBlack = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
        _onWhite = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
        _black = new int[size.Width * size.Height];
        _white = new int[size.Width * size.Height];
        Drawn = new bool[_black.Length];
        _a = new float[_black.Length];
        _r = new float[_black.Length];
        _g = new float[_black.Length];
        _b = new float[_black.Length];
        _dc = CreateCompatibleDC(IntPtr.Zero);
        var header = new BitmapInfoHeader { Size = 40, Width = size.Width, Height = -size.Height /* top row first */, Planes = 1, BitCount = 32 };
        _dib = CreateDIBSection(_dc, ref header, 0, out _bits, IntPtr.Zero, 0);
        _previous = SelectObject(_dc, _dib);
    }

    private void Free()
    {
        _onBlack?.Dispose();
        _onWhite?.Dispose();
        _onBlack = _onWhite = null;
        _touched.Clear();
        _shown = Array.Empty<int>();
        if (_update != IntPtr.Zero)
            Marshal.FreeHGlobal(_update);
        _update = IntPtr.Zero;
        if (_dc != IntPtr.Zero)
        {
            SelectObject(_dc, _previous);
            DeleteObject(_dib);
            DeleteDC(_dc);
            _dc = _dib = IntPtr.Zero;
        }
        _size = Size.Empty;
    }

    public void Dispose() => Free();

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Native(int X, int Y);

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Blend { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Update
    {
        public int Length;
        public IntPtr ScreenDc, Position, Size, SourceDc, SourcePoint;
        public int ColorKey;
        public IntPtr Blend;
        public int Flags;
        public IntPtr Dirty;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screenDc, IntPtr position, ref Native size,
        IntPtr sourceDc, ref Native sourcePoint, int colorKey, ref Blend blend, int flags);

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindowIndirect(IntPtr window, ref Update update);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfoHeader info, uint usage, out IntPtr bits, IntPtr section, uint offset);
}
