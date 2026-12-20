namespace MiniMon;

/// <summary>
/// A slider with its name before it and its value in percent after it. Drag it, click anywhere on
/// it, or turn the mouse wheel over it.
/// </summary>
internal sealed class PercentSlider : Control
{
    private readonly float _scale;
    private string _caption;
    private readonly int _maximum;
    private int _value;
    private bool _dragging;

    /// <summary>A value that's easy to hit with the mouse, if there is one.</summary>
    public int? Standard { get; init; }

    /// <summary>The lowest value; below 0, the bar is filled from 0 to either side.</summary>
    public int Minimum { get; init; }
    public string Unit { get; init; } = "%";

    /// <summary>The user changes the value (while dragging, too).</summary>
    public event Action<int>? Changed;

    public PercentSlider(float scale, Font font, string caption, int maximum)
    {
        _scale = scale;
        _caption = caption;
        _maximum = maximum;
        Font = font;
        Size = new Size(S(270), S(28));
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable, false);
    }

    public string Caption
    {
        get => _caption;
        set
        {
            if (value == _caption)
                return;
            _caption = value;
            Invalidate();
        }
    }

    /// <summary>Percent. Setting it doesn't raise <see cref="Changed"/>.</summary>
    public int Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, Minimum, _maximum);
            if (value == _value)
                return;
            _value = value;
            Invalidate();
        }
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    private int TrackLeft => S(96);
    private int TrackRight => Width - S(50);

    private void SetByUser(int value)
    {
        int before = _value;
        Value = value;
        if (_value != before)
            Changed?.Invoke(_value);
    }

    private void FollowMouse(int x) =>
        SetByUser((int)Math.Round(Minimum + (x - TrackLeft) * (double)(_maximum - Minimum) / Math.Max(1, TrackRight - TrackLeft)) is var value && Standard is int s && Math.Abs(value - s) <= 4 ? s : value);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        _dragging = true;
        Capture = true;
        FollowMouse(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
            FollowMouse(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging)
            return;
        _dragging = false;
        Capture = false;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        SetByUser(_value + Math.Sign(e.Delta) * 5);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        float y = Height / 2f, x = At(_value), zero = At(Math.Max(0, Minimum));
        float At(int value) => TrackLeft + (TrackRight - TrackLeft) * (value - Minimum) / (float)(_maximum - Minimum);
        float thin = Math.Max(2f, S(3)), knob = S(12);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var rest = new SolidBrush(Color.FromArgb(0x55, 0x55, 0x5A)))
            g.FillRectangle(rest, TrackLeft, y - thin / 2, TrackRight - TrackLeft, thin);
        using (var done = new SolidBrush(Palette.Dark.Gpu))
            g.FillRectangle(done, Math.Min(zero, x), y - thin / 2, Math.Abs(x - zero), thin);
        using (var brush = new SolidBrush(Palette.Dark.Normal))
            g.FillEllipse(brush, x - knob / 2, y - knob / 2, knob, knob);
        TextRenderer.DrawText(g, _caption, Font, new Rectangle(S(12), 0, TrackLeft - S(12), Height), Palette.Dark.Normal,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, $"{_value}{Unit}", Font, new Rectangle(TrackRight, 0, Width - TrackRight - S(10), Height), Palette.Dark.Normal,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }
}
