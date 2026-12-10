using System.Drawing.Drawing2D;

namespace MiniMon;

/// <summary>
/// Picks a color: a square of shades of one hue, a bar of hues below it, and a row of ready-made
/// colors. Dragging in either reports every color on the way, so the result can be watched live.
/// </summary>
internal sealed class ColorPicker : Control
{
    private static readonly Color[] Swatches = new[]
    {
        "#FFFFFF", "#B0B0B0", "#606060", "#000000", "#FF6B6B", "#FF9A3C", "#E8C15A", "#6BD36B", "#4FC8B8", "#7AA8FF", "#D08CE0", "#FF6FB5",
    }.Select(h => Look.ParseColor(h)!.Value).ToArray();

    private enum Part { None, Shades, Hues }

    private readonly float _scale;
    private float _hue, _saturation, _value = 1; // 0–360, 0–1, 0–1
    private Part _dragging;

    /// <summary>The user picked a color (also while dragging).</summary>
    public event Action<Color>? Picked;

    public ColorPicker(float scale)
    {
        _scale = scale;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    /// <summary>The color shown. Setting it doesn't raise <see cref="Picked"/>.</summary>
    public Color Color
    {
        get => FromHsv(_hue, _saturation, _value);
        set
        {
            if (value.ToArgb() == Color.ToArgb())
                return;
            float max = Math.Max(value.R, Math.Max(value.G, value.B)), min = Math.Min(value.R, Math.Min(value.G, value.B));
            if (max > min)
                _hue = value.GetHue(); // grays have none: keep the one shown
            _saturation = max == 0 ? 0 : (max - min) / max;
            _value = max / 255;
            Invalidate();
        }
    }

    private static Color FromHsv(float hue, float saturation, float value)
    {
        float Channel(float n)
        {
            float k = (n + hue / 60) % 6;
            return value - value * saturation * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1));
        }
        return Color.FromArgb((int)Math.Round(Channel(5) * 255), (int)Math.Round(Channel(3) * 255), (int)Math.Round(Channel(1) * 255));
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    private Rectangle SwatchRow => new(0, Height - S(20), Width, S(20));
    private Rectangle Hues => new(0, SwatchRow.Top - S(10) - S(16), Width, S(16));
    private Rectangle Shades => new(0, 0, Width, Hues.Top - S(8));

    private Rectangle Swatch(int i)
    {
        var row = SwatchRow;
        int step = row.Width / Swatches.Length;
        return new Rectangle(row.Left + i * step, row.Top, step - S(3), row.Height);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        for (int i = 0; i < Swatches.Length; i++)
        {
            if (!Swatch(i).Contains(e.Location))
                continue;
            Color = Swatches[i];
            Picked?.Invoke(Color);
            return;
        }
        _dragging = Shades.Contains(e.Location) ? Part.Shades : Hues.Contains(e.Location) ? Part.Hues : Part.None;
        if (_dragging == Part.None)
            return;
        Capture = true;
        Follow(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging != Part.None)
            Follow(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragging == Part.None)
            return;
        _dragging = Part.None;
        Capture = false;
    }

    private void Follow(Point p)
    {
        if (_dragging == Part.Hues)
        {
            _hue = Math.Clamp((p.X - Hues.Left) / (float)Math.Max(1, Hues.Width - 1), 0, 0.9999f) * 360;
            // A hue can't be seen on black, white or gray: make it a color.
            if (_saturation < 0.05f)
                _saturation = 1;
            if (_value < 0.05f)
                _value = 1;
        }
        else
        {
            _saturation = Math.Clamp((p.X - Shades.Left) / (float)Math.Max(1, Shades.Width - 1), 0, 1);
            _value = 1 - Math.Clamp((p.Y - Shades.Top) / (float)Math.Max(1, Shades.Height - 1), 0, 1);
        }
        Invalidate();
        Picked?.Invoke(Color);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);

        var shades = Shades;
        // One pixel larger than what's filled: gradients repeat at their very edge.
        var box = Rectangle.Inflate(shades, 1, 1);
        using (var across = new LinearGradientBrush(box, Color.White, FromHsv(_hue, 1, 1), LinearGradientMode.Horizontal))
            g.FillRectangle(across, shades);
        using (var down = new LinearGradientBrush(box, Color.Transparent, Color.Black, LinearGradientMode.Vertical))
            g.FillRectangle(down, shades);

        var hues = Hues;
        using (var rainbow = new LinearGradientBrush(Rectangle.Inflate(hues, 1, 1), Color.Red, Color.Red, LinearGradientMode.Horizontal))
        {
            rainbow.InterpolationColors = new ColorBlend
            {
                Colors = Enumerable.Range(0, 7).Select(i => FromHsv(i * 60 % 360, 1, 1)).ToArray(),
                Positions = Enumerable.Range(0, 7).Select(i => i / 6f).ToArray(),
            };
            g.FillRectangle(rainbow, hues);
        }

        for (int i = 0; i < Swatches.Length; i++)
        {
            using var fill = new SolidBrush(Swatches[i]);
            g.FillRectangle(fill, Swatch(i));
            using var edge = new Pen(Color.FromArgb(0x55, 0x55, 0x5A));
            var r = Swatch(i);
            g.DrawRectangle(edge, r.X, r.Y, r.Width - 1, r.Height - 1);
        }

        // Where the color is.
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float x = shades.Left + _saturation * (shades.Width - 1), y = shades.Top + (1 - _value) * (shades.Height - 1), ring = S(6);
        using (var dark = new Pen(Color.Black, S(3)))
            g.DrawEllipse(dark, x - ring, y - ring, 2 * ring, 2 * ring);
        using (var light = new Pen(Color.White, Math.Max(1.5f, S(1))))
            g.DrawEllipse(light, x - ring, y - ring, 2 * ring, 2 * ring);
        float hx = hues.Left + _hue / 360 * (hues.Width - 1);
        using (var dark = new Pen(Color.Black, S(4)))
            g.DrawLine(dark, hx, hues.Top, hx, hues.Bottom);
        using (var light = new Pen(Color.White, S(2)))
            g.DrawLine(light, hx, hues.Top, hx, hues.Bottom);
    }
}
