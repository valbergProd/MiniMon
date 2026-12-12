namespace MiniMon;

/// <summary>A small (?) that explains something while the mouse is on it.</summary>
internal sealed class InfoIcon : Control
{
    // Windows' own: it comes while the mouse is on it, also when the window isn't the active one, and goes when the mouse does.
    private readonly ToolTip _tip = new() { ShowAlways = true, InitialDelay = 100, ReshowDelay = 50, AutoPopDelay = 32_767 };
    private readonly Color _color, _hotColor;
    private bool _hot;

    public InfoIcon(string text, Color back, Color color, Color hotColor)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
        (BackColor, _color, _hotColor, Explanation) = (back, color, hotColor, text);
        TabStop = false;
        Cursor = Cursors.Help;
        AccessibleName = text;
        _tip.SetToolTip(this, text);
    }

    public string Explanation { get; }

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

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        float size = Math.Min(Width, Height) - 1;
        var circle = new RectangleF((Width - size) / 2, (Height - size) / 2, size, size);
        var color = _hot ? _hotColor : _color;
        using (var pen = new Pen(color, Math.Max(1f, size / 13)))
            g.DrawEllipse(pen, circle);
        using var font = new Font("Segoe UI", size * 0.66f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var ink = new SolidBrush(color);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.DrawString("?", font, ink, new RectangleF(circle.X, circle.Y + size * 0.03f, circle.Width, circle.Height), centered);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _tip.Dispose();
        base.Dispose(disposing);
    }
}
