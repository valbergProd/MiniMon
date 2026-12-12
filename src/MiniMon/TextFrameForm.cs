namespace MiniMon;

/// <summary>
/// The frame around one text (see <see cref="TextFrame"/>), beside Appearance, for the text that's selected
/// there; or a module's frame. What the window's frame has, apart from that.
/// </summary>
internal sealed class TextFrameForm : DarkForm
{
    private readonly ColorPicker _picker;
    private readonly TextBox _hex;
    private readonly Button _windowColor;
    private readonly NumericUpDown _width;
    private readonly CheckBox _rounded;
    private readonly NumericUpDown[] _edges = new NumericUpDown[4]; // left, top, right, bottom
    private readonly CheckBox? _alone; // a module's: framed on its own, not with those it's snapped to
    private LookColor _what;
    private TextFrame _frame;
    private Color _standard; // the color it has if it has none of its own
    private bool _updating;

    /// <summary>The user changed the frame of a text.</summary>
    public event Action<LookColor, TextFrame>? Changed;

    /// <summary>A module's: the user changed whether it's framed on its own.</summary>
    public event Action<bool>? AloneChanged;

    /// <param name="module">For a module, which can be framed with those it's snapped to, or on its own.</param>
    public TextFrameForm(float scale, bool module = false) : base("Frame", 300, module ? 484 : 452, scale)
    {
        _picker = Put(new ColorPicker(scale) { BackColor = Back }, 12, 12, 276, 196);
        _picker.Picked += color => Set(_frame with { Color = color, Width = Math.Max(1, _frame.Width) }); // a color turns it on
        _hex = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = 7 }, 12, 218, 84, 24);
        _hex.TextChanged += (_, _) =>
        {
            if (!_updating && Look.ParseColor(_hex.Text) is Color typed && _hex.Text.Trim('#', ' ').Length == 6)
                Set(_frame with { Color = typed, Width = Math.Max(1, _frame.Width) });
        };
        _windowColor = Press("Standard color", 104, 216, 184, () => Set(_frame with { Color = null }));

        Say("Thickness", 12, 254, 90);
        _width = Number(0, Look.MaxBorder, 110, 254, 56);
        _width.ValueChanged += (_, _) => Set(_frame with { Width = (int)_width.Value });
        Say("px; 0 is none", 172, 254, 116, dim: true);
        _rounded = Check("Rounded corners", 12, 286, 200);
        _rounded.CheckedChanged += (_, _) => Set(_frame with { Rounded = _rounded.Checked });

        Say("Pixels to add on each side; below 0 takes off.", 12, 318, 276, 20, dim: true);
        foreach (var (i, text, column, row) in new[] { (0, "Left", 0, 0), (2, "Right", 1, 0), (1, "Top", 0, 1), (3, "Bottom", 1, 1) })
        {
            int top = 342 + row * 30, left = column == 0 ? 12 : 156;
            Say(text, left, top, 60);
            _edges[i] = Number(Edges.Min, Edges.Max, left + 76, top, 56);
            _edges[i].ValueChanged += (_, _) => Set(_frame with { Edges = new Edges((int)_edges[0].Value, (int)_edges[1].Value, (int)_edges[2].Value, (int)_edges[3].Value) });
        }

        int bottom = 414;
        if (module)
        {
            _alone = Check("Its own frame, not the group's", 12, 412, 276);
            _alone.CheckedChanged += (_, _) =>
            {
                if (!_updating)
                    AloneChanged?.Invoke(_alone.Checked);
            };
            var tip = new ToolTip { AutoPopDelay = 20_000 };
            tip.SetToolTip(_alone, "Modules that are snapped together share one frame around them.\nCheck this for a frame around this one only.");
            Disposed += (_, _) => tip.Dispose();
            bottom = 446;
        }
        Press("No frame", 12, bottom, 100, () => Set(default));
        Press("Close", 208, bottom, 80, Close);
    }

    /// <summary>Shows the frame of a text: the one that's selected in Appearance.</summary>
    /// <param name="alone">A module's: whether it's framed on its own.</param>
    public void Show(LookColor what, string title, TextFrame frame, Color standard, bool alone = false)
    {
        (_what, _frame, _standard) = (what, frame, standard);
        Text = title;
        _updating = true;
        if (_alone is not null)
            _alone.Checked = alone;
        var color = frame.Color ?? standard;
        _picker.Color = color;
        if (Look.ParseColor(_hex.Text) != color)
            _hex.Text = Look.ToHex(color); // not while it's being typed
        _windowColor.Enabled = frame.Color is not null;
        _width.Value = frame.Width;
        _rounded.Checked = frame.Rounded;
        (_edges[0].Value, _edges[1].Value, _edges[2].Value, _edges[3].Value) = (frame.Edges.Left, frame.Edges.Top, frame.Edges.Right, frame.Edges.Bottom);
        _updating = false;
    }

    private void Set(TextFrame frame)
    {
        if (_updating || frame == _frame)
            return;
        _frame = frame;
        Changed?.Invoke(_what, frame); // Appearance shows it all again, through Show
    }
}
