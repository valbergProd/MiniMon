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
    private bool _open;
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

    /// <summary>Whether the arrow points up instead of down, whether the list is open, and which design to draw in.</summary>
    public void SetState(bool up, bool open, bool minimal)
    {
        if (up == _up && open == _open && minimal == _minimal)
            return;
        _up = up;
        _open = open;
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
            case ArrowType.Arrow:
            {
                float head = Math.Min(r.Width, r.Height * 1.8f) / 2, neck = r.Top + r.Height * 0.42f, shaft = Math.Max(1, head * 0.36f);
                Fill(new(mid - shaft, r.Top), new(mid + shaft, r.Top), new(mid + shaft, neck), new(mid + head, neck), new(mid, r.Bottom), new(mid - head, neck), new(mid - shaft, neck));
                break;
            }
            case ArrowType.TripleChevron:
                for (int i = 0; i < 3; i++)
                    Stroke(Math.Max(1.1f, r.Height * 0.14f), r.Top + r.Height * 0.25f * i, r.Top + r.Height * (0.5f + 0.25f * i), closed: false);
                break;
            case ArrowType.Rounded:
            {
                float bend = Math.Min(r.Height * 0.5f, 6 * _scale), half = bend / 2;
                using var soft = new Pen(color, bend) { LineJoin = LineJoin.Round };
                var corners = new PointF[] { new(r.Left + bend, r.Top + half), new(r.Right - bend, r.Top + half), new(mid, r.Bottom - half) };
                g.DrawPolygon(soft, corners);
                g.FillPolygon(brush, corners);
                break;
            }
            case ArrowType.Arc:
            {
                float wide = Math.Max(1.5f, r.Height * 0.28f), half = wide / 2;
                using var pen = new Pen(color, wide) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                float low = r.Bottom + (r.Bottom - r.Top) / 3 - half; // a curve doesn't reach its control points
                g.DrawBezier(pen, r.Left + half, r.Top + half, r.Left + r.Width * 0.3f, low, r.Right - r.Width * 0.3f, low, r.Right - half, r.Top + half);
                break;
            }
            case ArrowType.Wave:
            {
                float wide = Math.Max(1.3f, r.Height * 0.24f), tall = (r.Height - wide) / 2;
                int swings = Math.Max(2, (int)(r.Width / (r.Height * 3)));
                using var pen = new Pen(color, wide) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                var points = Enumerable.Range(0, 41).Select(i => new PointF(r.Left + wide / 2 + (r.Width - wide) * i / 40, r.Top + r.Height / 2 + tall * (float)Math.Sin(2 * Math.PI * swings * i / 40))).ToArray();
                g.DrawLines(pen, points);
                break;
            }
            case ArrowType.Bracket:
            {
                float wide = Math.Max(1.2f, r.Height * 0.25f), half = wide / 2;
                using var pen = new Pen(color, wide) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(pen, new PointF[] { new(r.Left + half, r.Top + half), new(r.Left + half + r.Height * 0.4f, r.Bottom - half), new(r.Right - half - r.Height * 0.4f, r.Bottom - half), new(r.Right - half, r.Top + half) });
                break;
            }
            case ArrowType.TwoLines:
                Pill(new RectangleF(r.Left, r.Top, r.Width, r.Height * 0.36f));
                Pill(new RectangleF(r.Left + r.Width * 0.2f, r.Top + r.Height * 0.64f, r.Width * 0.6f, r.Height * 0.36f));
                break;
            case ArrowType.Diamond:
                Fill(new(r.Left, r.Top + r.Height / 2), new(mid, r.Top), new(r.Right, r.Top + r.Height / 2), new(mid, r.Bottom));
                break;
            case ArrowType.Star:
            {
                float radius = Math.Min(r.Height, r.Width) / 2, cy = r.Top + r.Height / 2;
                Fill(Enumerable.Range(0, 10).Select(i =>
                {
                    double angle = Math.PI / 2 + Math.PI * i / 5;
                    float reach = i % 2 == 0 ? radius : radius * 0.42f;
                    return new PointF(mid + reach * (float)Math.Cos(angle), cy + reach * (float)Math.Sin(angle));
                }).ToArray());
                break;
            }
            case ArrowType.Heart:
            {
                float size = Math.Min(r.Height, r.Width), left = mid - size / 2, top = r.Top + (r.Height - size) / 2;
                using var heart = new GraphicsPath();
                heart.AddBezier(mid, top + size, left - size * 0.35f, top + size * 0.45f, left + size * 0.15f, top - size * 0.3f, mid, top + size * 0.28f);
                heart.AddBezier(mid, top + size * 0.28f, left + size * 0.85f, top - size * 0.3f, left + size * 1.35f, top + size * 0.45f, mid, top + size);
                g.FillPath(brush, heart);
                break;
            }
            case ArrowType.PlusMinus:
            {
                float size = Math.Min(r.Height, r.Width), bar = Math.Max(1.5f, size * 0.24f), cy = r.Top + r.Height / 2;
                Pill(new RectangleF(mid - size / 2, cy - bar / 2, size, bar));
                if (!_open)
                    g.FillRectangle(brush, mid - bar / 2, cy - size / 2, bar, size);
                break;
            }
            case ArrowType.Lightning:
            {
                float wide = Math.Min(r.Width, r.Height * 0.8f), left = mid - wide / 2;
                Fill(new(left + wide * 0.35f, r.Top), new(left + wide * 0.9f, r.Top), new(left + wide * 0.62f, r.Top + r.Height * 0.4f), new(left + wide, r.Top + r.Height * 0.4f), new(left + wide * 0.3f, r.Bottom), new(left + wide * 0.45f, r.Top + r.Height * 0.55f), new(left, r.Top + r.Height * 0.55f));
                break;
            }
            case ArrowType.CatEars:
            {
                float ear = Math.Min(r.Width * 0.34f, r.Height * 1.5f);
                Fill(new(r.Left, r.Top), new(r.Left + ear, r.Top), new(r.Left + ear * 0.3f, r.Bottom));
                Fill(new(r.Right, r.Top), new(r.Right - ear, r.Top), new(r.Right - ear * 0.3f, r.Bottom));
                g.FillRectangle(brush, r.Left, r.Top, r.Width, Math.Max(1, r.Height * 0.16f));
                break;
            }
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
