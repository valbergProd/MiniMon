using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// The process list button: a long, flat triangle just below MiniMon's readout, pointing down to
/// open the list and up to close it. It's a window of its own with nothing but the triangle drawn
/// (per-pixel alpha, smooth edges), so it can sit just outside MiniMon's window without taking room
/// in it, and stays in the same spot when the list opens below the readout. It belongs to the window
/// (stays above it, hides and closes with it), brightens under the mouse and never takes the focus.
/// </summary>
internal sealed class ProcessTab : Form
{
    private const int WsExToolWindow = 0x80, WsExLayered = 0x80000, WsExNoActivate = 0x8000000;

    private readonly float _scale;
    private bool _open;
    private bool _hot;
    private bool _minimal = true;

    /// <summary>The arrow was clicked.</summary>
    public event Action? Toggle;

    public ProcessTab(float scale)
    {
        _scale = scale;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        MinimumSize = Size.Empty;
        Size = TabSize;
        Cursor = Cursors.Hand;
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    /// <summary>The clickable area: a little larger than the triangle, so it's easy to hit.</summary>
    public Size TabSize => new(S(72), S(9));

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExToolWindow | WsExLayered | WsExNoActivate;
            return cp;
        }
    }

    /// <summary>Whether the list is open (the triangle points up) and which design to draw in.</summary>
    public void SetState(bool open, bool minimal)
    {
        if (open == _open && minimal == _minimal)
            return;
        _open = open;
        _minimal = minimal;
        Render();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Render();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Render();
    }

    // Windows gives a window a minimum height of about a caption bar; the arrow is lower than that.
    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        const int WM_GETMINMAXINFO = 0x0024;
        if (m.Msg == WM_GETMINMAXINFO)
        {
            // MINMAXINFO.ptMinTrackSize (x, y) at offset 24: allow any size.
            Marshal.WriteInt32(m.LParam, 24, 1);
            Marshal.WriteInt32(m.LParam, 28, 1);
        }
    }

    /// <summary>
    /// Draws the triangle onto an otherwise see-through window. The background is alpha 1 rather
    /// than 0: invisible, but it still catches the mouse, so the whole area is clickable.
    /// </summary>
    private void Render()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0)
            return;
        using var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.FromArgb(1, 0, 0, 0));
            Color color = _minimal
                ? (_hot ? Color.FromArgb(0xA0, 0xA0, 0xA8) : Color.FromArgb(0x5E, 0x5E, 0x66))
                : (_hot ? Color.FromArgb(0x30, 0x30, 0x30) : Color.FromArgb(0x80, 0x80, 0x80));
            int w = S(64), h = Math.Max(3, S(5));
            var r = new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h);
            float mid = r.Left + r.Width / 2f;
            PointF[] triangle = _open
                ? new[] { new PointF(r.Left, r.Bottom), new PointF(r.Right, r.Bottom), new PointF(mid, r.Top) }
                : new[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(mid, r.Bottom) };
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(color);
            g.FillPolygon(brush, triangle);
        }

        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr memory = CreateCompatibleDC(screen);
        IntPtr hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
        IntPtr old = SelectObject(memory, hBitmap);
        try
        {
            var size = new SizeStruct { Cx = Width, Cy = Height };
            var source = new PointStruct();
            var blend = new BlendFunction { BlendOp = 0 /* AC_SRC_OVER */, SourceConstantAlpha = 255, AlphaFormat = 1 /* AC_SRC_ALPHA */ };
            UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, memory, ref source, 0, ref blend, 2 /* ULW_ALPHA */);
        }
        finally
        {
            SelectObject(memory, old);
            DeleteObject(hBitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hot = true;
        Render();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = false;
        Render();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location))
            Toggle?.Invoke();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SizeStruct { public int Cx, Cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BlendFunction { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screenDc, IntPtr position, ref SizeStruct size,
        IntPtr sourceDc, ref PointStruct sourcePoint, int colorKey, ref BlendFunction blend, int flags);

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
}
