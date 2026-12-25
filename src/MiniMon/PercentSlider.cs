using System.Globalization;

namespace MiniMon;

/// <summary>
/// A slider with its name before it and its value after it, in percent or pixels. Drag it, click
/// anywhere on it, or turn the mouse wheel over it. A <see cref="Precise"/> one also has a − and a +
/// at its ends for one step at a time, and its value is in a box to type in.
/// </summary>
internal sealed class PercentSlider : Control
{
    private readonly float _scale;
    private string _caption;
    private int _maximum;
    private int _value;
    private bool _dragging;
    private int _grabbed; // how far from the middle of the knob it was taken hold of
    private int _lastX;

    // Of a precise one only.
    private TextBox? _box;
    private bool _filling; // the box is filled in here, not by the user
    private System.Windows.Forms.Timer? _repeat;
    private int _held, _over; // the button held down and the one the mouse is over: -1, 1 or 0 for none

    /// <summary>A value that's easy to hit with the mouse, if there is one.</summary>
    public int? Standard { get; init; }

    /// <summary>The lowest value; below 0, the bar is filled from 0 to either side.</summary>
    public int Minimum { get; private set; }

    /// <summary>As far to one side of 0 as to the other.</summary>
    public int Reach
    {
        init => (Minimum, _maximum) = (-value, value);
    }

    /// <summary>Another reach and value together; doesn't raise <see cref="Changed"/>.</summary>
    public void Show(int value, int reach)
    {
        if (reach != _maximum)
        {
            (Minimum, _maximum) = (-reach, reach);
            Invalidate();
        }
        Value = value;
    }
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

    /// <summary>With a − and a + for one step at a time, and a box for the exact number.</summary>
    public bool Precise
    {
        get => _box is not null;
        init
        {
            if (!value)
                return;
            _box = new TextBox
            {
                Text = "0", MaxLength = 5, TextAlign = HorizontalAlignment.Right, BorderStyle = BorderStyle.FixedSingle,
                BackColor = Color.FromArgb(0x2E, 0x2E, 0x31), ForeColor = Palette.Dark.Normal, AccessibleName = _caption,
            };
            _box.KeyPress += (_, e) => e.Handled = !char.IsControl(e.KeyChar) && !char.IsAsciiDigit(e.KeyChar) && e.KeyChar != '-';
            _box.KeyDown += (_, e) =>
            {
                if (e.KeyCode is Keys.Up or Keys.Down)
                    SetByUser(_value + (e.KeyCode == Keys.Up ? 1 : -1));
                else if (e.KeyCode == Keys.Enter)
                    ShowInBox();
                else
                    return;
                _box.SelectAll();
                e.Handled = e.SuppressKeyPress = true;
            };
            _box.TextChanged += (_, _) =>
            {
                if (_filling || !int.TryParse(_box.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int typed))
                    return; // half a number, such as "-"
                _filling = true; // what's being typed stays as it is
                SetByUser(typed);
                _filling = false;
            };
            _box.Leave += (_, _) => ShowInBox(); // if it was too high, or no number
            Controls.Add(_box);
            _repeat = new System.Windows.Forms.Timer();
            _repeat.Tick += (_, _) =>
            {
                _repeat.Interval = 50;
                if (_held != 0 && _over == _held)
                    SetByUser(_value + _held);
            };
        }
    }

    private void ShowInBox()
    {
        if (_box is null || _filling)
            return;
        _filling = true;
        _box.Text = _value.ToString(CultureInfo.InvariantCulture);
        _filling = false;
    }

    public string Caption
    {
        get => _caption;
        set
        {
            if (value == _caption)
                return;
            _caption = value;
            if (_box is not null)
                _box.AccessibleName = value;
            Invalidate();
        }
    }

    /// <summary>Percent or pixels. Setting it doesn't raise <see cref="Changed"/>.</summary>
    public int Value
    {
        get => _value;
        set
        {
            value = Math.Clamp(value, Minimum, _maximum);
            if (value == _value)
                return;
            _value = value;
            ShowInBox();
            Invalidate();
        }
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    // A precise one, from the left: name, −, track, +, box, unit.
    private int BoxLeft => Width - S(64);
    private Rectangle ButtonAt(int side) => new(side < 0 ? S(86) : BoxLeft - S(24), (Height - S(18)) / 2, S(18), S(18));
    private int TrackLeft => Precise ? ButtonAt(-1).Right + S(9) : S(96);
    private int TrackRight => Precise ? ButtonAt(1).Left - S(9) : Width - S(50);
    private float XOf(int value) => TrackLeft + (TrackRight - TrackLeft) * (value - Minimum) / (float)(_maximum - Minimum);

    private int ButtonUnder(Point at) => !Precise ? 0 : ButtonAt(-1).Contains(at) ? -1 : ButtonAt(1).Contains(at) ? 1 : 0;

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_box is not null)
            _box.SetBounds(BoxLeft, (Height - _box.Height) / 2, S(42), _box.Height);
    }

    private void SetByUser(int value)
    {
        int before = _value;
        Value = value;
        if (_value != before)
            Changed?.Invoke(_value);
    }

    private void FollowMouse(int x) =>
        SetByUser((int)Math.Round(Minimum + (x - _grabbed - TrackLeft) * (double)(_maximum - Minimum) / Math.Max(1, TrackRight - TrackLeft)) is var value && Standard is int s && Math.Abs(value - s) <= 4 ? s : value);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        Capture = true;
        if (ButtonUnder(e.Location) is not 0 and var side)
        {
            _held = _over = side;
            SetByUser(_value + side);
            _repeat!.Interval = 400;
            _repeat.Start();
            Invalidate();
            return;
        }
        if (Precise && (e.X < TrackLeft - S(6) || e.X > TrackRight + S(6)))
            return; // the name, or beside a button that was missed: not to an end of the track
        _dragging = true;
        _lastX = e.X;
        // Taking hold of the knob doesn't move it: a pixel here can be many steps.
        _grabbed = Precise && Math.Abs(e.X - XOf(_value)) <= S(7) ? (int)Math.Round(e.X - XOf(_value)) : 0;
        if (!Precise || Math.Abs(e.X - XOf(_value)) > S(7))
            FollowMouse(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            if (e.X != _lastX)
                FollowMouse(_lastX = e.X);
        }
        else if (ButtonUnder(e.Location) is var over && over != _over)
        {
            _over = over;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_over == 0)
            return;
        _over = 0;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        LetGo();
        Capture = false;
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
            LetGo();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible)
            LetGo();
    }

    private void LetGo()
    {
        _dragging = false;
        if (_held == 0)
            return;
        _held = 0;
        _repeat?.Stop();
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        SetByUser(_value + Math.Sign(e.Delta) * 5);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _repeat?.Dispose();
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        float y = Height / 2f, x = XOf(_value), zero = XOf(Math.Max(0, Minimum));
        float thin = Math.Max(2f, S(3)), knob = S(12);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using (var rest = new SolidBrush(Color.FromArgb(0x55, 0x55, 0x5A)))
            g.FillRectangle(rest, TrackLeft, y - thin / 2, TrackRight - TrackLeft, thin);
        using (var done = new SolidBrush(Palette.Dark.Gpu))
            g.FillRectangle(done, Math.Min(zero, x), y - thin / 2, Math.Abs(x - zero), thin);
        using (var brush = new SolidBrush(Palette.Dark.Normal))
            g.FillEllipse(brush, x - knob / 2, y - knob / 2, knob, knob);
        const TextFormatFlags Flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        TextRenderer.DrawText(g, _caption, Font, new Rectangle(S(12), 0, (Precise ? ButtonAt(-1).Left : TrackLeft) - S(12), Height), Palette.Dark.Normal, Flags | TextFormatFlags.Left);
        if (!Precise)
        {
            TextRenderer.DrawText(g, $"{_value}{Unit}", Font, new Rectangle(TrackRight, 0, Width - TrackRight - S(10), Height), Palette.Dark.Normal, Flags | TextFormatFlags.Right);
            return;
        }
        TextRenderer.DrawText(g, Unit.Trim(), Font, new Rectangle(BoxLeft + S(46), 0, S(18), Height), Palette.Dark.Normal, Flags | TextFormatFlags.Left);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
        foreach (int side in new[] { -1, 1 })
        {
            var button = ButtonAt(side);
            int light = _held == side && _over == side ? 0x6A : _over == side ? 0x55 : 0x3A;
            using (var fill = new SolidBrush(Color.FromArgb(light, light, light + 5)))
                g.FillRectangle(fill, button);
            // Drawn, not written: right in the middle in any font.
            int arm = S(4), line = Math.Max(1, S(1)), midX = button.X + button.Width / 2, midY = button.Y + button.Height / 2;
            using var sign = new SolidBrush(_value == (side < 0 ? Minimum : _maximum) ? Color.FromArgb(0x77, 0x77, 0x7C) : Palette.Dark.Normal);
            g.FillRectangle(sign, midX - arm, midY - line / 2, 2 * arm + line, line);
            if (side > 0)
                g.FillRectangle(sign, midX - line / 2, midY - arm, line, 2 * arm + line);
        }
    }
}
