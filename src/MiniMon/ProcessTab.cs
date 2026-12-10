using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// The process list button: a long, flat triangle just below MiniMon's readout, pointing down to
/// open the list and up to close it (or, near the bottom of the screen, above it and the other way). It's a window of its own with nothing but the triangle drawn
/// (per-pixel alpha, smooth edges), so it can sit just outside MiniMon's window without taking room
/// in it, and stays in the same spot when the list opens below the readout. It belongs to the window
/// (stays above it, hides and closes with it), brightens under the mouse and never takes the focus.
/// </summary>
internal sealed class ProcessTab : Form
{
    private const int WsExToolWindow = 0x80, WsExLayered = 0x80000, WsExNoActivate = 0x8000000;

    private readonly float _scale;
    private bool _up;
    private bool _hot;
    private bool _minimal = true;
    private Color? _color; // the user's own
    private ArrowShape _shape = ArrowShape.Default;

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

    /// <summary>The clickable area: a little larger than the arrow, so it's easy to hit.</summary>
    public Size TabSize => new(S(_shape.Width + 8), S(_shape.Height + 4));

    /// <summary>The arrow's type and size. The window must be given its new <see cref="TabSize"/>.</summary>
    public void SetShape(ArrowShape shape)
    {
        if (shape == _shape)
            return;
        _shape = shape;
        Render();
    }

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

    /// <summary>Whether the arrow points up instead of down, and which design to draw in.</summary>
    public void SetState(bool up, bool minimal)
    {
        if (up == _up && minimal == _minimal)
            return;
        _up = up;
        _minimal = minimal;
        Render();
    }

    /// <summary>The user's color for the arrow, or null for the design's.</summary>
    public void SetColor(Color? color)
    {
        if (color == _color)
            return;
        _color = color;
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
    /// Draws the triangle onto an otherwise see-through window. The background is barely there rather
    /// than alpha 0: invisible, but it still catches the mouse, so
    /// the whole area is clickable.
    /// </summary>
    private void Render()
    {
        if (!IsHandleCreated || Width <= 0 || Height <= 0)
            return;
        using var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.FromArgb(1, 0, 0, 0));
            Color color = _color is Color own ? (_hot ? Look.Mix(own, Look.IsLight(own) ? Color.Black : Color.White, 0.35) : own) : _minimal
                ? (_hot ? Color.FromArgb(0xA0, 0xA0, 0xA8) : Color.FromArgb(0x5E, 0x5E, 0x66))
                : (_hot ? Color.FromArgb(0x30, 0x30, 0x30) : Color.FromArgb(0x80, 0x80, 0x80));
            int w = S(_shape.Width), h = S(_shape.Height);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            DrawArrow(g, new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h), color);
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

    /// <summary>Draws the chosen type of arrow: pointing down or up.</summary>
    private void DrawArrow(Graphics g, RectangleF r, Color color)
    {
        if (_up)
        {
            // Upside down.
            g.TranslateTransform(0, 2 * r.Top + r.Height);
            g.ScaleTransform(1, -1);
        }
        using var brush = new SolidBrush(color);
        float mid = r.Left + r.Width / 2;

        void Fill(params PointF[] points) => g.FillPolygon(brush, points);

        // Lines lie inside the area, half their thickness from its edges.
        void Stroke(float thickness, float top, float bottom, bool closed)
        {
            using var pen = new Pen(color, thickness) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            float half = thickness / 2;
            var points = new[] { new PointF(r.Left + half, top + half), new PointF(mid, bottom - half), new PointF(r.Right - half, top + half) };
            if (closed)
                g.DrawPolygon(pen, points);
            else
                g.DrawLines(pen, points);
        }

        void Pill(RectangleF box)
        {
            float d = Math.Min(box.Width, box.Height);
            using var path = new GraphicsPath();
            path.AddArc(box.Left, box.Top, d, box.Height, 90, 180);
            path.AddArc(box.Right - d, box.Top, d, box.Height, 270, 180);
            path.CloseFigure();
            g.FillPath(brush, path);
        }

        switch (_shape.Type)
        {
            case ArrowType.Hollow:
                Stroke(Math.Max(1, _scale * Math.Min(2, _shape.Height / 5f)), r.Top, r.Bottom, closed: true);
                break;
            case ArrowType.Chevron:
                Stroke(Math.Max(1.5f, r.Height * 0.3f), r.Top, r.Bottom, closed: false);
                break;
            case ArrowType.DoubleChevron:
                float thick = Math.Max(1.2f, r.Height * 0.2f);
                Stroke(thick, r.Top, r.Top + r.Height * 0.6f, closed: false);
                Stroke(thick, r.Top + r.Height * 0.4f, r.Bottom, closed: false);
                break;
            case ArrowType.Tab:
                float slant = Math.Min(r.Height, r.Width / 3);
                Fill(new(r.Left, r.Top), new(r.Right, r.Top), new(r.Right - slant, r.Bottom), new(r.Left + slant, r.Bottom));
                break;
            case ArrowType.Line:
                Pill(r);
                break;
            case ArrowType.Dot:
                float round = Math.Min(r.Height, r.Width);
                g.FillEllipse(brush, mid - round / 2, r.Top + (r.Height - round) / 2, round, round);
                break;
            case ArrowType.Dots:
                float dot = Math.Min(r.Height, r.Width / 4);
                foreach (float x in new[] { r.Left, mid - dot / 2, r.Right - dot })
                    g.FillEllipse(brush, x, r.Top + (r.Height - dot) / 2, dot, dot);
                break;
            default:
                Fill(new(r.Left, r.Top), new(r.Right, r.Top), new(mid, r.Bottom));
                break;
        }
        g.ResetTransform();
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
