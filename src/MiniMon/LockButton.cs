using System.Drawing.Drawing2D;

namespace MiniMon;

/// <summary>
/// The way out of the lock on MiniMon itself: clicks go through a locked window, so this is one of its own,
/// that they don't go through. It's only there while the mouse rests over MiniMon, and never takes the focus.
/// </summary>
internal sealed class LockButton : Form
{
    private const int WsExToolWindow = 0x80, WsExNoActivate = 0x8000000;
    private const string Caption = "Unlock";

    private readonly float _scale;
    private readonly Font _font;
    private bool _hot;

    public event Action? Unlock;

    public LockButton(float scale)
    {
        _scale = scale;
        _font = new Font("Segoe UI", 12 * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        ButtonSize = new Size(S(30) + TextRenderer.MeasureText(Caption, _font, Size.Empty, TextFormatFlags.NoPadding).Width, S(24));
        Size = ButtonSize;
    }

    public Size ButtonSize { get; }

    private int S(float px) => (int)Math.Round(px * _scale);

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExToolWindow | WsExNoActivate;
            return cp;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(_hot ? Color.FromArgb(0x2F, 0x6F, 0xD8) : Color.FromArgb(0x2B, 0x2B, 0x30));
        using (var edge = new Pen(_hot ? Color.FromArgb(0x7A, 0xA8, 0xFF) : Color.FromArgb(0x70, 0x70, 0x78)))
            g.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float x = 8 * _scale, middle = Height / 2f, w = 10 * _scale, h = 8 * _scale;
        using (var brush = new SolidBrush(Color.White))
            g.FillRectangle(brush, x, middle - h / 2 + 2.5f * _scale, w, h);
        using (var pen = new Pen(Color.White, 1.6f * _scale))
        {
            float ring = 6 * _scale, left = x + (w - ring) / 2, top = middle - 7 * _scale;
            g.DrawArc(pen, left, top, ring, ring, 180, 180);
            g.DrawLine(pen, left, top + ring / 2, left, middle);
            g.DrawLine(pen, left + ring, top + ring / 2, left + ring, middle);
        }
        TextRenderer.DrawText(g, Caption, _font, new Rectangle(S(23), 0, Width - S(23), Height), Color.White, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hot = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = false;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location))
            Unlock?.Invoke();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _font.Dispose();
        base.Dispose(disposing);
    }
}
