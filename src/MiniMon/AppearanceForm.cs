using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// Settings → Appearance: pick something in the list to the left, and change its color and whatever
/// else it has to the right. Every change shows in MiniMon at once, but
/// is only kept with Save; closing the panel without saving asks.
/// </summary>
internal sealed class AppearanceForm : Form
{
    private static readonly Color Back = Color.FromArgb(0x20, 0x20, 0x22), Field = Color.FromArgb(0x2E, 0x2E, 0x31),
        Line = Color.FromArgb(0x45, 0x45, 0x48), Text1 = Color.FromArgb(0xE6, 0xE6, 0xE6), Text2 = Color.FromArgb(0x96, 0x96, 0x9A),
        Accent = Color.FromArgb(0x2F, 0x6F, 0xD6);

    // What can be colored, under headings.
    private static readonly (string Heading, (LookColor? What, string Name)[] Items)[] Groups =
    {
        ("All text", new (LookColor?, string)[] { (null, "Font"), (LookColor.Outline, "Outline") }),
        ("Automatic colors", new (LookColor?, string)[] { (LookColor.Low, "Low"), (LookColor.Medium, "Medium"), (LookColor.High, "High") }),
        ("Window", new (LookColor?, string)[] { (LookColor.Background, "Background"), (LookColor.Border, "Frame"), (LookColor.GridLine, "Frame setup"), (LookColor.GraphCool, "Graphs"), (LookColor.Arrow, "Arrow"), (LookColor.Gear, "Gear") }),
        ("GPU", new (LookColor?, string)[] { (LookColor.GpuLabel, "Name"), (LookColor.GpuTemp, "Temperature"), (LookColor.GpuLoad, "Load"), (LookColor.GpuMemory, "VRAM used"), (LookColor.GpuFree, "VRAM free") }),
        ("RAM", new (LookColor?, string)[] { (LookColor.RamLabel, "Name"), (LookColor.RamTemp, "Temperature"), (LookColor.RamMemory, "Used"), (LookColor.RamFree, "Free") }),
        ("CPU", new (LookColor?, string)[] { (LookColor.CpuLabel, "Name"), (LookColor.CpuTemp, "Temperature"), (LookColor.CpuLoad, "Load") }),
        ("Other values", new (LookColor?, string)[] { (LookColor.TopTemp, "Top temperatures"), (LookColor.Fps, "FPS") }),
        ("Status message", new (LookColor?, string)[] { (LookColor.StatusOptimal, "Optimal"), (LookColor.StatusMedium, "Medium load"), (LookColor.StatusHeavy, "Heavy load"), (LookColor.StatusWarning, "Warning") }),
    };

    /// <param name="Name">Empty for a heading.</param>
    /// <param name="What">Null for something without a color (the font).</param>
    private sealed record Row(string Heading, string Name, LookColor? What)
    {
        public bool IsHeading => Name.Length == 0;
    }

    /// <summary>The settings below the color, of which only those for what's selected are shown.</summary>
    private enum Page { None, Text, Font, Background, Outline, Frame, Grid, Graphs, Arrow, Gear, Limits }

    private readonly List<(Control Control, Page Page)> _pages = new();
    private Page _making; // the page that controls being made belong to

    private readonly Look _look;
    private readonly Func<bool> _minimal;
    private readonly Action<bool> _setMinimal;
    private readonly float _scale;
    private readonly Font _font, _bold;

    private readonly ListBox _list;
    private readonly Label _title, _hint;
    private readonly ColorPicker _picker;
    private readonly TextBox _hex, _message;
    private readonly Button _default;
    private readonly ComboBox _theme, _fontName;
    private readonly CheckBox _boldText, _shadow, _rounded, _minimalBox, _classicBox;
    private readonly Button _save;
    private readonly Func<(int Background, int Text)> _transparency;
    private readonly PercentSlider _backgroundSlider, _textSlider;
    private readonly Func<string> _capture;
    private readonly Action<string> _apply;
    private string _saved;
    private bool _hasSaved;
    private const string Same = "As all text";
    private readonly Button _pickText, _pickOutline;
    private readonly ComboBox _ownFont, _ownBold, _ownOutline, _profile;
    private readonly NumericUpDown _ownSize, _textSize;
    private bool _pickingOutline; // the color being picked is the text's outline's
    private readonly Func<LookColor, bool, string?> _hardwareName;
    private readonly Func<GridItem, bool> _isShown;
    private readonly CheckBox _hardware, _shortName, _ownItalic;
    private readonly TextBox _ownName;
    private readonly ComboBox _gridSetup, _gridAlign;
    private readonly NumericUpDown _gridLine, _gridCorner, _gridPadding, _gridGap, _gridFill;
    private readonly Button _editBoxes;
    private FrameSetupForm? _boxes;
    private readonly ComboBox _graphs, _graphStyle, _graphTime;
    private readonly NumericUpDown _graphWidth, _graphLine, _graphOpacity;
    private readonly CheckBox _graphGradient, _graphFit;
    private readonly Button _graphReadings;
    private readonly ComboBox _arrow, _gear;
    private readonly NumericUpDown _gearSize, _arrowWidth, _arrowHeight, _outline, _border, _warmFrom, _hotAbove;
    private bool _updating; // the controls are being filled in: not a change by the user

    /// <summary>The look changed and should be shown.</summary>
    public event Action? Changed;

    /// <summary>The look and the design, as they are now, should be kept.</summary>
    public event Action? Saved;

    /// <param name="minimal">Whether the design is Minimal (else Classic).</param>
    /// <param name="setMinimal">Switches the design, without keeping it.</param>
    /// <param name="capture">How MiniMon looks now (a profile).</param>
    /// <param name="apply">Makes it look like that again, without keeping it.</param>
    public AppearanceForm(Look look, Func<bool> minimal, Action<bool> setMinimal, Func<string> capture, Action<string> apply,
        Func<(int Background, int Text)> transparency, Action<int, int> setTransparency,
        Func<LookColor, bool, string?> hardwareName, Func<GridItem, bool> isShown, float scale)
    {
        _look = look;
        _minimal = minimal;
        _setMinimal = setMinimal;
        _transparency = transparency;
        _hardwareName = hardwareName;
        _isShown = isShown;
        _capture = capture;
        _apply = apply;
        _saved = capture();
        _scale = scale;
        _font = new Font("Segoe UI", 12f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _bold = new Font("Segoe UI", 12f * scale, FontStyle.Bold, GraphicsUnit.Pixel);

        Text = "MiniMon appearance";
        AutoScaleMode = AutoScaleMode.None;
        Font = _font;
        BackColor = Back;
        ForeColor = Text1;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        KeyPreview = true;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(S(560), S(700));

        // ---- left: what to color
        _list = new DarkList
        {
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = S(18),
            BorderStyle = BorderStyle.None,
            BackColor = Field,
            ForeColor = Text1,
            IntegralHeight = false,
            Bounds = new Rectangle(S(12), S(12), S(220), S(676)),
        };
        foreach (var (heading, items) in Groups)
        {
            _list.Items.Add(new Row(heading, "", null));
            foreach (var (what, name) in items)
                _list.Items.Add(new Row(heading, name, what));
        }
        _list.DrawItem += DrawRow;
        _list.SelectedIndexChanged += (_, _) =>
        {
            // A heading isn't something to color: on to what's below it.
            if (_list.SelectedItem is Row { IsHeading: true })
                _list.SelectedIndex++;
            else
                ShowSelected();
        };
        Controls.Add(_list);

        // ---- right: its color
        int x = S(248), w = S(300);
        _title = Put(new Label { Font = _bold, AutoEllipsis = true }, x, S(12), S(170), S(20)); // the buttons for what to color are beside it
        _picker = Put(new ColorPicker(scale) { BackColor = Back }, x, S(38), w, S(300));
        _picker.Picked += color => SetSelected(color);
        _hex = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = 7 }, x, S(348), S(84), S(24));
        _hex.TextChanged += (_, _) =>
        {
            if (!_updating && Look.ParseColor(_hex.Text) is Color typed && _hex.Text.Trim('#', ' ').Length == 6)
                SetSelected(typed, fromHex: true);
        };
        _default = Put(new Button(), x + S(94), S(346), w - S(94), S(27));
        _default.Click += (_, _) => SetSelected(null);
        _hint = Put(new Label { ForeColor = Text2 }, x, S(380), w, S(36));

        _message = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = 60 }, x, S(384), w, S(24));
        _message.TextChanged += (_, _) =>
        {
            if (_updating || !Look.IsStatus(Selected))
                return;
            _look.SetMessage(Selected, _message.Text);
            Changed?.Invoke();
            ShowSaveState();
        };
        _message.Leave += (_, _) => ShowSelected(); // an emptied message has its standard text back

        // ---- right, below: whatever else the selected thing has
        _making = Page.Font; // has no color: its settings take that place
        int y = S(40);
        Caption("Font", y);
        _fontName = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _fontName.Items.AddRange(FontFamily.Families.Select(f => (object)f.Name).ToArray());
        _fontName.SelectedIndexChanged += (_, _) => Change(() => _look.Text = _look.Text with { Font = (string)_fontName.SelectedItem! });
        Caption("Size", y += S(34), "%");
        _textSize = Put(Number(TextLook.MinSize, TextLook.MaxSize), x + S(100), y, S(56), S(24));
        _textSize.Increment = 5;
        _textSize.ValueChanged += (_, _) => Change(() => _look.TextSize = (int)_textSize.Value);
        _boldText = Put(Check("Bold"), x + S(100), y += S(34), S(96), S(22));
        _boldText.CheckedChanged += (_, _) => Change(() => _look.Text = _look.Text with { Bold = _boldText.Checked });
        _shadow = Put(Check("Shadow"), x + S(200), y, S(96), S(22));
        _shadow.CheckedChanged += (_, _) => Change(() => _look.Shadow = _shadow.Checked);

        // See-through (the minimal design only): not through Change, which would fill in all the
        // controls again on every step of a drag.
        _textSlider = Put(new PercentSlider(scale, _font, "Transparency", AppSettings.MaxTextTransparency) { BackColor = Back }, x - S(8), y + S(34), w + S(8), S(28));
        _textSlider.Changed += percent =>
        {
            setTransparency(_transparency().Background, percent);
            ShowSaveState();
        };
        _making = Page.Background;
        _backgroundSlider = Put(new PercentSlider(scale, _font, "Transparency", AppSettings.MaxTransparency) { BackColor = Back }, x - S(8), S(390), w + S(8), S(28));
        _backgroundSlider.Changed += percent =>
        {
            setTransparency(percent, _transparency().Text);
            ShowSaveState();
        };

        // ---- one text's own
        _making = Page.Text;
        _pickText = Put(new Button { Text = "Text" }, x + S(176), S(8), S(60), S(25));
        _pickOutline = Put(new Button { Text = "Outline" }, x + S(238), S(8), S(62), S(25));
        _pickText.Click += (_, _) => PickFor(outline: false);
        _pickOutline.Click += (_, _) => PickFor(outline: true);
        // A name: the hardware's own (shown for names only, see ShowSelected).
        _hardware = Put(Check("Show hardware name"), x, S(376), S(150), S(22));
        _hardware.CheckedChanged += (_, _) => ChangeName(n => n with { Hardware = _hardware.Checked });
        _shortName = Put(Check("Shorten"), x + S(160), S(376), S(120), S(22));
        _shortName.CheckedChanged += (_, _) => ChangeName(n => n with { Short = _shortName.Checked });
        _ownName = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = NameLook.MaxLength }, x, S(400), w, S(24));
        _ownName.TextChanged += (_, _) =>
        {
            if (_updating || !Look.IsName(Selected))
                return;
            _look.SetName(Selected, _look.NameOf(Selected) with { Own = _ownName.Text.Trim() });
            Changed?.Invoke();
            ShowSaveState();
        };
        y = S(430);
        Caption("Font", y);
        _ownFont = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _ownFont.Items.Add(Same);
        _ownFont.Items.AddRange(FontFamily.Families.Select(f => (object)f.Name).ToArray());
        _ownFont.SelectedIndexChanged += (_, _) => ChangeText(t => t with { Font = _ownFont.SelectedIndex > 0 ? (string)_ownFont.SelectedItem! : null });
        Caption("Weight", y += S(32));
        _ownBold = Put(Combo(), x + S(100), y, S(130), S(24));
        _ownBold.Items.AddRange(new object[] { Same, "Regular", "Bold" });
        _ownBold.SelectedIndexChanged += (_, _) => ChangeText(t => t with { Bold = _ownBold.SelectedIndex switch { 1 => false, 2 => true, _ => null } });
        _ownItalic = Put(Check("Italic"), x + S(240), y, S(60), S(24));
        _ownItalic.CheckedChanged += (_, _) => ChangeText(t => t with { Italic = _ownItalic.Checked == Look.IsItalic(Selected) ? null : _ownItalic.Checked });
        Caption("Size", y += S(32), "%");
        _ownSize = Put(Number(TextLook.MinSize, TextLook.MaxSize), x + S(100), y, S(56), S(24));
        _ownSize.Increment = 5;
        _ownSize.ValueChanged += (_, _) => ChangeText(t => t with { Size = (int)_ownSize.Value });
        Caption("Outline", y += S(32));
        _ownOutline = Put(Combo(), x + S(100), y, S(130), S(24));
        _ownOutline.Items.AddRange(Enumerable.Range(1, Look.MaxOutline).Select(n => (object)$"{n} px").Prepend("None").Prepend(Same).ToArray());
        _ownOutline.SelectedIndexChanged += (_, _) => ChangeText(t => t with { OutlineWidth = _ownOutline.SelectedIndex > 0 ? _ownOutline.SelectedIndex - 1 : null });

        y = S(424);
        _making = Page.Outline;
        Caption("Thickness", y, "px");
        _outline = Put(Number(0, Look.MaxOutline), x + S(100), y, S(56), S(24));
        _outline.ValueChanged += (_, _) => Change(() => _look.OutlineWidth = (int)_outline.Value);

        _making = Page.Frame;
        Caption("Thickness", y, "px");
        _border = Put(Number(0, Look.MaxBorder), x + S(100), y, S(56), S(24));
        _border.ValueChanged += (_, _) => Change(() => _look.BorderWidth = (int)_border.Value);
        _rounded = Put(Check("Rounded corners"), x, y + S(34), S(200), S(22));
        _rounded.CheckedChanged += (_, _) => Change(() => _look.Rounded = _rounded.Checked);

        _making = Page.Grid;
        y = S(382);
        void Second(string text, int row) => Put(new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft }, x + S(174), row, S(66), S(24));
        Caption("Setup", y);
        _gridSetup = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _gridSetup.Items.AddRange(FrameSetup.Presets.Select(p => (object)p.Name).Prepend("None").Append("My own").ToArray());
        _gridSetup.SelectedIndexChanged += (_, _) => PickSetup();
        Caption("Lines, px", y += S(32));
        _gridLine = Put(Number(0, FrameSetup.MaxLine), x + S(100), y, S(56), S(24));
        _gridLine.ValueChanged += (_, _) => Change(() => _look.Grid.Line = (int)_gridLine.Value);
        Second("Corners", y);
        _gridCorner = Put(Number(0, FrameSetup.MaxCorner), x + S(244), y, S(56), S(24));
        _gridCorner.ValueChanged += (_, _) => Change(() => _look.Grid.Corner = (int)_gridCorner.Value);
        Caption("Padding", y += S(32));
        _gridPadding = Put(Number(0, FrameSetup.MaxPadding), x + S(100), y, S(56), S(24));
        _gridPadding.ValueChanged += (_, _) => Change(() => _look.Grid.Padding = (int)_gridPadding.Value);
        Second("Gap", y);
        _gridGap = Put(Number(0, FrameSetup.MaxGap), x + S(244), y, S(56), S(24));
        _gridGap.ValueChanged += (_, _) => Change(() => _look.Grid.Gap = (int)_gridGap.Value);
        Caption("Text", y += S(32));
        _gridAlign = Put(Combo(), x + S(100), y, S(64), S(24));
        _gridAlign.Items.AddRange(new object[] { "Left", "Center", "Right" }); // as GridAlign
        _gridAlign.SelectedIndexChanged += (_, _) => Change(() => _look.Grid.Align = (GridAlign)_gridAlign.SelectedIndex);
        Second("Fill, %", y);
        _gridFill = Put(Number(0, 100), x + S(244), y, S(56), S(24));
        _gridFill.Increment = 5;
        _gridFill.ValueChanged += (_, _) => Change(() => _look.Grid.Fill = (int)_gridFill.Value);
        _editBoxes = Put(new Button { Text = "Edit boxes…" }, x + S(100), y + S(36), w - S(100), S(27));
        _editBoxes.Click += (_, _) => EditBoxes();

        _making = Page.Graphs;
        y = S(378);
        void ChangeGraphs(Func<GraphLook, GraphLook> change) => Change(() => _look.Graphs = change(_look.Graphs));
        Caption("Graphs", y);
        _graphs = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _graphs.Items.AddRange(new object[] { "Off", "Beside the number", "Behind the number" }); // as GraphPlace
        _graphs.SelectedIndexChanged += (_, _) => ChangeGraphs(l => l with { Place = (GraphPlace)_graphs.SelectedIndex });
        Caption("Style", y += S(29));
        _graphStyle = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _graphStyle.Items.AddRange(new object[] { "Smooth line", "Step (retro)", "Bars", "Filled area" }); // as GraphStyle
        _graphStyle.SelectedIndexChanged += (_, _) => ChangeGraphs(l => l with { Style = (GraphStyle)_graphStyle.SelectedIndex });
        Caption("Time", y += S(29));
        _graphTime = Put(Combo(), x + S(100), y, S(70), S(24));
        _graphTime.Items.AddRange(GraphLook.Periods.Select(p => (object)p.Name).ToArray());
        _graphTime.SelectedIndexChanged += (_, _) => ChangeGraphs(l => l with { Seconds = GraphLook.Periods[_graphTime.SelectedIndex].Seconds });
        Second("Width", y);
        _graphWidth = Put(Number(GraphLook.MinWidth, GraphLook.MaxWidth), x + S(244), y, S(56), S(24));
        _graphWidth.Increment = 4;
        _graphWidth.ValueChanged += (_, _) => ChangeGraphs(l => l with { Width = (int)_graphWidth.Value });
        Caption("Line, px", y += S(29));
        _graphLine = Put(Number(1, GraphLook.MaxLine), x + S(100), y, S(56), S(24));
        _graphLine.ValueChanged += (_, _) => ChangeGraphs(l => l with { Line = (int)_graphLine.Value });
        Second("Opacity, %", y);
        _graphOpacity = Put(Number(5, 100), x + S(244), y, S(56), S(24));
        _graphOpacity.Increment = 5;
        _graphOpacity.ValueChanged += (_, _) => ChangeGraphs(l => l with { Opacity = (int)_graphOpacity.Value });
        _graphGradient = Put(Check("Color by value"), x, y += S(30), S(130), S(22));
        _graphGradient.CheckedChanged += (_, _) => ChangeGraphs(l => l with { Gradient = _graphGradient.Checked });
        _graphFit = Put(Check("Zoom in on changes"), x + S(150), y, S(150), S(22));
        _graphFit.CheckedChanged += (_, _) => ChangeGraphs(l => l with { Fit = _graphFit.Checked });
        _graphReadings = Put(new Button { Text = "Choose readings…" }, x + S(100), y + S(28), w - S(100), S(27));
        _graphReadings.Click += (_, _) => ChooseGraphs();
        y = S(424);

        _making = Page.Arrow;
        Caption("Type", y);
        _arrow = Put(Combo(), x + S(100), y, S(150), S(24));
        _arrow.Items.AddRange(new object[] { "Triangle", "Hollow triangle", "Chevron", "Double chevron", "Tab", "Line", "Dots", "Dot" }); // as ArrowType
        _arrow.SelectedIndexChanged += (_, _) => Change(() => _look.Arrow = _look.Arrow with { Type = (ArrowType)_arrow.SelectedIndex });
        Caption("Width", y + S(34), "px");
        _arrowWidth = Put(Number(ArrowShape.MinWidth, ArrowShape.MaxWidth), x + S(100), y + S(34), S(56), S(24));
        _arrowWidth.ValueChanged += (_, _) => Change(() => _look.Arrow = _look.Arrow with { Width = (int)_arrowWidth.Value });
        Caption("Height", y + S(68), "px");
        _arrowHeight = Put(Number(ArrowShape.MinHeight, ArrowShape.MaxHeight), x + S(100), y + S(68), S(56), S(24));
        _arrowHeight.ValueChanged += (_, _) => Change(() => _look.Arrow = _look.Arrow with { Height = (int)_arrowHeight.Value });

        _making = Page.Gear;
        Caption("Type", y);
        _gear = Put(Combo(), x + S(100), y, S(150), S(24));
        _gear.Items.AddRange(new object[] { "Gear", "Solid gear", "Menu lines", "Dots", "Vertical dots", "Sliders", "Ring", "Dot" }); // as GearType
        _gear.SelectedIndexChanged += (_, _) => Change(() => _look.Gear = _look.Gear with { Type = (GearType)_gear.SelectedIndex });
        Caption("Size", y + S(34), "px");
        _gearSize = Put(Number(GearShape.MinSize, GearShape.MaxSize), x + S(100), y + S(34), S(56), S(24));
        _gearSize.ValueChanged += (_, _) => Change(() => _look.Gear = _look.Gear with { Size = (int)_gearSize.Value });

        _making = Page.Limits;
        Caption("Medium from", y, "°C or %");
        _warmFrom = Put(Number(0, 100), x + S(100), y, S(56), S(24));
        _warmFrom.ValueChanged += (_, _) => Change(() =>
        {
            _look.WarmFrom = (int)_warmFrom.Value;
            _look.HotAbove = Math.Max(_look.HotAbove, _look.WarmFrom);
        });
        Caption("High above", y + S(34), "°C or %");
        _hotAbove = Put(Number(0, 100), x + S(100), y + S(34), S(56), S(24));
        _hotAbove.ValueChanged += (_, _) => Change(() =>
        {
            _look.HotAbove = (int)_hotAbove.Value;
            _look.WarmFrom = Math.Min(_look.WarmFrom, _look.HotAbove);
        });
        _making = Page.None;

        y = S(590);
        _profile = Put(Combo(), x, y, S(138), S(24));
        _profile.SelectedIndexChanged += (_, _) => SwitchProfile();
        var saveProfile = Put(new Button { Text = "Save profile" }, x + S(144), y - S(1), S(90), S(27));
        saveProfile.Click += (_, _) => SaveProfile();
        var deleteProfile = Put(new Button { Text = "Delete" }, x + S(240), y - S(1), S(60), S(27));
        deleteProfile.Click += (_, _) => DeleteProfile();

        // The design: two boxes of which one is always checked.
        y = S(628);
        _minimalBox = Put(Check("Minimal"), x, y, S(76), S(22));
        _classicBox = Put(Check("Classic"), x + S(80), y, S(70), S(22));
        var import = Put(new Button { Text = "Import…" }, x + S(158), y - S(3), S(68), S(27));
        import.Click += (_, _) => ImportProfile();
        var export = Put(new Button { Text = "Export…" }, x + S(232), y - S(3), S(68), S(27));
        export.Click += (_, _) => ExportProfile();
        foreach (var box in new[] { _minimalBox, _classicBox })
        {
            box.AutoCheck = false;
            box.Click += (_, _) => Change(() => _setMinimal(box == _minimalBox));
        }

        y = S(660);
        _theme = Put(Combo(), x, y, S(100), S(24));
        _theme.Items.Add("Theme…");
        _theme.Items.AddRange(Look.Themes.Select(t => (object)t.Name).ToArray());
        _theme.SelectedIndexChanged += (_, _) =>
        {
            if (_theme.SelectedIndex > 0)
                Change(() => Look.Themes[_theme.SelectedIndex - 1].Apply(_look));
        };
        var reset = Put(new Button { Text = "Reset all" }, x + S(106), y - S(1), S(70), S(27));
        reset.Click += (_, _) => Change(() =>
        {
            _look.Reset();
            setTransparency(0, 0);
        });
        _save = Put(new Button { Text = "Save" }, x + S(182), y - S(1), S(56), S(27));
        _save.Click += (_, _) => Save();
        var close = Put(new Button { Text = "Close" }, x + S(244), y - S(1), S(56), S(27));
        close.Click += (_, _) => Close();

        foreach (Control c in Controls)
        {
            if (c is Button b)
            {
                b.FlatStyle = FlatStyle.Flat;
                b.FlatAppearance.BorderColor = Line;
                b.BackColor = Field;
            }
        }

        FillProfiles(null);
        FillIn();
        _list.SelectedIndex = 1;
        ShowSaveState();
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    // ---- making controls -------------------------------------------------------------------

    private T Put<T>(T control, int x, int y, int width, int height) where T : Control
    {
        control.Bounds = new Rectangle(x, y, width, height);
        Controls.Add(control);
        if (_making != Page.None)
            _pages.Add((control, _making));
        return control;
    }

    private void Caption(string text, int y, string? unit = null)
    {
        Put(new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft }, S(248), y, S(84), S(24));
        if (unit is not null)
            Put(new Label { Text = unit, ForeColor = Text2, TextAlign = ContentAlignment.MiddleLeft }, S(248) + S(160), y, S(60), S(24));
    }

    private ComboBox Combo() => new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Field, ForeColor = Text1, MaxDropDownItems = 16 };

    private static CheckBox Check(string text) => new() { Text = text, AutoSize = false };

    private static NumericUpDown Number(int min, int max) => new() { Minimum = min, Maximum = max, BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle };

    /// <summary>The list, with the dark scroll bar Windows' own dark windows have.</summary>
    private sealed class DarkList : ListBox
    {
        public DarkList() => DoubleBuffered = true;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            _ = SetWindowTheme(Handle, "DarkMode_Explorer", null);
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1;
        _ = DwmSetWindowAttribute(Handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
    }

    // ---- the list --------------------------------------------------------------------------

    private LookColor Selected => (_list.SelectedItem as Row)?.What ?? LookColor.GpuTemp;

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0)
            return;
        var row = (Row)_list.Items[e.Index];
        var g = e.Graphics;
        bool selected = (e.State & DrawItemState.Selected) != 0 && !row.IsHeading;
        using (var back = new SolidBrush(selected ? Color.FromArgb(0x42, 0x42, 0x47) : Field))
            g.FillRectangle(back, e.Bounds);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        var area = Rectangle.FromLTRB(e.Bounds.Left + S(row.IsHeading ? 8 : 20), e.Bounds.Top, e.Bounds.Right - S(60), e.Bounds.Bottom);
        TextRenderer.DrawText(g, row.IsHeading ? row.Heading : row.Name, row.IsHeading ? _bold : _font, area, row.IsHeading ? Text2 : Text1, flags | TextFormatFlags.Left);
        if (row.What is not LookColor what)
            return;

        var swatch = new Rectangle(e.Bounds.Right - S(50), e.Bounds.Top + S(2), S(34), e.Bounds.Height - S(4));
        if (_look.InEffect(what, _minimal()) is Color color)
        {
            using var fill = new SolidBrush(color);
            g.FillRectangle(fill, swatch);
        }
        else
        {
            TextRenderer.DrawText(g, "auto", _font, new Rectangle(swatch.X, e.Bounds.Top - 1, swatch.Width, e.Bounds.Height), Text2, flags | TextFormatFlags.HorizontalCenter);
        }
        // The user's own colors stand out.
        using var edge = new Pen(_look[what] is null ? Line : Text1);
        g.DrawRectangle(edge, swatch.X, swatch.Y, swatch.Width - 1, swatch.Height - 1);
    }

    private void ShowSelected()
    {
        if (_list.SelectedItem is not Row row)
            return;
        var what = Selected;
        bool colored = row.What is not null;
        var page = !colored ? Page.Font : what switch
        {
            _ when Look.IsText(what) => Page.Text,
            LookColor.Outline => Page.Outline,
            LookColor.Background => Page.Background,
            LookColor.Border => Page.Frame,
            LookColor.GridLine => Page.Grid,
            LookColor.GraphCool => Page.Graphs,
            LookColor.Arrow => Page.Arrow,
            LookColor.Gear => Page.Gear,
            LookColor.Low or LookColor.Medium or LookColor.High => Page.Limits,
            _ => Page.None,
        };
        foreach (var (control, on) in _pages)
            control.Visible = on == page && (control is not PercentSlider || _minimal());
        _picker.Visible = _hex.Visible = colored;
        bool reading = Look.IsReading(what), text = colored && Look.IsText(what);
        bool grid = colored && what == LookColor.GridLine, name = colored && Look.IsName(what);
        bool graphs = colored && what == LookColor.GraphCool;
        _pickingOutline &= text || grid || graphs;
        _pickText.Visible = _pickOutline.Visible = text || grid || graphs;
        _pickText.Text = grid ? "Lines" : graphs ? "Cool" : "Text";
        _pickOutline.Text = grid ? "Fill" : graphs ? "Hot" : "Outline";
        _pickText.BackColor = _pickingOutline ? Field : Accent;
        _pickOutline.BackColor = _pickingOutline ? Accent : Field;
        _hardware.Visible = _shortName.Visible = _ownName.Visible = name;
        var picked = colored && _pickingOutline ? SecondColor(what) : what;
        bool ownOutline = text && _pickingOutline;
        var own = _look.TextOf(what);
        var shown = ownOutline ? _look.OutlineOf(what, _minimal()).Color : _look.InEffect(picked, _minimal());
        _updating = true;
        _message.Visible = colored && Look.IsStatus(what);
        if (_message.Visible)
            _message.Text = _look.Messages[what - LookColor.StatusOptimal];
        _title.Text = Look.IsStatus(what) ? $"Status: {row.Name.ToLowerInvariant()}" : row.Heading is "GPU" or "RAM" or "CPU" ? $"{row.Heading} {row.Name.ToLowerInvariant().Replace("vram", "VRAM")}" : row.Heading == "All text" ? $"Text {row.Name.ToLowerInvariant()}" : row.Name;
        _picker.Color = shown ?? _look.PaletteFor(_minimal()).Cool;
        _hex.Text = shown is Color color ? Look.ToHex(color) : "";
        if (text)
        {
            _ownFont.SelectedIndex = own.Font is null ? 0 : Math.Max(0, _ownFont.Items.IndexOf(own.Font));
            _ownBold.SelectedIndex = own.Bold switch { false => 1, true => 2, _ => 0 };
            _ownItalic.Checked = own.Italic ?? Look.IsItalic(what);
            _ownSize.Value = own.Size;
            _ownOutline.SelectedIndex = own.OutlineWidth + 1 ?? 0;
        }
        if (name)
        {
            var n = _look.NameOf(what);
            _hardware.Checked = n.Hardware;
            _shortName.Checked = n.Short;
            _shortName.Enabled = _ownName.Enabled = n.Hardware;
            if (_ownName.Text.Trim() != n.Own)
                _ownName.Text = n.Own;
            _ownName.PlaceholderText = $"Own name instead of {_hardwareName(what, n.Short) ?? row.Heading}";
        }
        _default.Text = ownOutline ? "Same as all text" : reading ? "Automatic (by value)" : "Use default color";
        _default.Visible = colored && (ownOutline ? own.OutlineColor : _look[picked]) is not null;
        _hint.Text = ownOutline ? "The outline of this text only." : reading ? "Automatic: low, medium or high, depending on the value."
            : what is LookColor.Low or LookColor.Medium or LookColor.High ? "Used by every value that's set to automatic."
            : what == LookColor.Outline ? "Picking a color turns the outline on."
            : what == LookColor.Arrow ? "The arrow that opens the process list."
            : what == LookColor.Gear ? "The Settings button, in the Minimal design."
            : what == LookColor.Border ? "Picking a color turns the frame on." : "";
        _hint.Visible = _hint.Text.Length > 0 && colored && !_message.Visible && !grid && !graphs && !name;
        _updating = false;
        _list.Invalidate();
    }

    private void SetSelected(Color? color, bool fromHex = false)
    {
        var what = Selected;
        bool grid = what == LookColor.GridLine;
        if (_pickingOutline && Look.IsText(what))
        {
            var own = _look.TextOf(what) with { OutlineColor = color };
            if (color is not null && _look.OutlineOf(what, _minimal()).Width == 0)
                own = own with { OutlineWidth = 1 };
            _look.SetText(what, own);
        }
        else
        {
            _look[_pickingOutline ? SecondColor(what) : what] = color;
        }
        // A color for something that's off turns it on.
        if (color is not null && what == LookColor.Outline && _look.OutlineWidth == 0)
            _look.OutlineWidth = 1;
        if (color is not null && grid && !_pickingOutline && _look.Grid.Line == 0)
            _look.Grid.Line = 1;
        if (color is not null && what == LookColor.Border && _look.BorderWidth == 0)
            _look.BorderWidth = 1;
        Changed?.Invoke();
        ShowSaveState();
        if (fromHex)
        {
            _picker.Color = color!.Value;
            _default.Visible = true;
            _list.Invalidate();
        }
        else
        {
            FillIn();
        }
    }

    /// <summary>Whether the picker colors the text or its outline.</summary>
    private void PickFor(bool outline)
    {
        _pickingOutline = outline;
        ShowSelected();
    }

    /// <summary>Changes something about the selected text only.</summary>
    private void ChangeText(Func<TextLook, TextLook> change) => Change(() => _look.SetText(Selected, change(_look.TextOf(Selected))));

    private void ChangeName(Func<NameLook, NameLook> change) => Change(() => _look.SetName(Selected, change(_look.NameOf(Selected))));

    /// <summary>The other color of something with two, which the second button at the top picks.</summary>
    private static LookColor SecondColor(LookColor what) => what switch
    {
        LookColor.GridLine => LookColor.GridFill,
        LookColor.GraphCool => LookColor.GraphHot,
        _ => what,
    };

    /// <summary>A menu of the values that can have a graph. It stays open, to change several in a row.</summary>
    private void ChooseGraphs()
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        foreach (var (reading, text) in new[]
        {
            (Reading.GpuTemp, "GPU temperature"), (Reading.GpuLoad, "GPU load"), (Reading.GpuMemory, "VRAM used"), (Reading.GpuFree, "VRAM free (shows used)"),
            (Reading.RamTemp, "RAM temperature"), (Reading.RamMemory, "RAM used"), (Reading.RamFree, "RAM free (shows used)"),
            (Reading.CpuTemp, "CPU temperature"), (Reading.CpuLoad, "CPU load"),
        })
        {
            var item = new ToolStripMenuItem(text) { Checked = (_look.Graphs.Readings & reading) != 0 };
            item.Click += (_, _) =>
            {
                Change(() => _look.Graphs = _look.Graphs with { Readings = _look.Graphs.Readings ^ reading });
                item.Checked = (_look.Graphs.Readings & reading) != 0;
            };
            menu.Items.Add(item);
        }
        menu.Closing += (_, e) => e.Cancel = e.CloseReason == ToolStripDropDownCloseReason.ItemClicked;
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(_graphReadings, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
    }

    // ---- frame setup -----------------------------------------------------------------------

    private void PickSetup()
    {
        if (_updating)
            return;
        int preset = _gridSetup.SelectedIndex - 1;
        bool mine = preset == FrameSetup.Presets.Length;
        Change(() =>
        {
            if (preset < 0)
                _look.Grid.On = false;
            else if (!mine)
                _look.Grid.Use(FrameSetup.Presets[preset].Boxes);
            else if (_look.Grid.IsEmpty)
                _look.Grid.Use(FrameSetup.Presets[0].Boxes);
            else
                _look.Grid.On = true;
        });
        if (mine)
            EditBoxes();
    }

    private void EditBoxes()
    {
        if (_boxes is not null)
        {
            _boxes.Activate();
            return;
        }
        _boxes = new FrameSetupForm(_look.Grid, _isShown, _scale) { Icon = Icon, TopMost = TopMost };
        _boxes.Changed += () => Change(() => { });
        _boxes.FormClosed += (_, _) => _boxes = null;
        _boxes.Show(this);
    }

    // ---- profiles --------------------------------------------------------------------------

    private void SwitchProfile()
    {
        if (_updating || _profile.SelectedIndex <= 0)
            return;
        try { _apply(Profiles.Load((string)_profile.SelectedItem!)); }
        catch (IOException) { FillProfiles(null); } // deleted meanwhile
        ShowSaveState();
    }

    private void SaveProfile()
    {
        string current = _profile.SelectedIndex > 0 ? (string)_profile.SelectedItem! : "";
        if (NameDialog.Ask(this, current, _scale) is not string name)
            return;
        if (Profiles.Exists(name) && MessageBox.Show(this, $"Replace the profile \"{name}\"?", "MiniMon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        try
        {
            Profiles.Save(name, _capture());
            FillProfiles(name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn("Couldn't save the profile: " + e.Message);
        }
    }

    private const string FileTypes = "JSON file (*.json)|*.json|Config file (*.ini)|*.ini";

    /// <summary>Writes MiniMon's look as it is now to a file, to share or to keep.</summary>
    private void ExportProfile()
    {
        string name = _profile.SelectedIndex > 0 ? (string)_profile.SelectedItem! : "MiniMon";
        using var dialog = new SaveFileDialog { Title = "Export profile", Filter = FileTypes, FileName = name, RestoreDirectory = true };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            bool config = Path.GetExtension(dialog.FileName).Equals(".ini", StringComparison.OrdinalIgnoreCase);
            File.WriteAllText(dialog.FileName, config ? _capture().ReplaceLineEndings() : Profiles.ToJson(Path.GetFileNameWithoutExtension(dialog.FileName), _capture()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warn("Couldn't export the profile: " + e.Message);
        }
    }

    private void ImportProfile()
    {
        using var dialog = new OpenFileDialog { Title = "Import profiles", Filter = "Profiles (*.json;*.ini)|*.json;*.ini|All files|*.*", Multiselect = true, RestoreDirectory = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            Import(dialog.FileNames);
    }

    /// <summary>Adds the files to the profiles, under their names, and switches to the last one.</summary>
    private void Import(params string[] files)
    {
        string? last = null;
        foreach (var file in files)
        {
            try
            {
                if (new FileInfo(file).Length > 1_000_000)
                    throw new FormatException("The file is too large to be a profile.");
                string profile = Profiles.FromFile(File.ReadAllText(file));
                string name = Profiles.CleanName(Path.GetFileNameWithoutExtension(file)), free = name;
                for (int n = 2; Profiles.Exists(free); n++)
                    free = $"{name} ({n})";
                Profiles.Save(free, profile);
                last = free;
            }
            catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
            {
                Warn($"Couldn't import {Path.GetFileName(file)}: {e.Message}");
            }
        }
        if (last is null)
            return;
        FillProfiles(last);
        SwitchProfile();
    }

    private void Warn(string message) => MessageBox.Show(this, message, "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private void DeleteProfile()
    {
        if (_profile.SelectedIndex <= 0)
            return;
        string name = (string)_profile.SelectedItem!;
        if (MessageBox.Show(this, $"Delete the profile \"{name}\"?", "MiniMon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        try { Profiles.Delete(name); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* it stays in the list */ }
        FillProfiles(null);
    }

    private void FillProfiles(string? selected)
    {
        bool before = _updating;
        _updating = true;
        _profile.Items.Clear();
        _profile.Items.Add("Profile…");
        _profile.Items.AddRange(Profiles.Names().Cast<object>().ToArray());
        _profile.SelectedIndex = selected is null ? 0 : Math.Max(0, _profile.Items.IndexOf(selected));
        _updating = before;
    }

    // ---- saving ----------------------------------------------------------------------------

    private bool HasChanges => _capture() != _saved;

    private void Save()
    {
        _saved = _capture();
        _hasSaved = true;
        Saved?.Invoke();
        ShowSaveState();
    }

    /// <summary>Back to what was saved last.</summary>
    private void Discard()
    {
        _apply(_saved);
        Saved?.Invoke(); // the settings file may have been written meanwhile, for something else
    }

    /// <summary>The Save button lights up while there's something to save.</summary>
    private void ShowSaveState()
    {
        bool changes = HasChanges;
        _save.BackColor = changes ? Accent : Field;
        _save.Text = !changes && _hasSaved ? "Saved" : "Save";
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Closed by the user, or with MiniMon itself; not when Windows shuts down.
        if (e.CloseReason is CloseReason.UserClosing or CloseReason.FormOwnerClosing && !e.Cancel && HasChanges)
        {
            switch (MessageBox.Show(this, "Save the changes to MiniMon's appearance?", "MiniMon", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question))
            {
                case DialogResult.Yes: Save(); break;
                case DialogResult.No: Discard(); break;
                default: e.Cancel = true; break;
            }
        }
        base.OnFormClosing(e);
    }

    /// <summary>A choice by the user: do it and show it.</summary>
    private void Change(Action change)
    {
        if (_updating)
            return;
        change();
        Changed?.Invoke();
        FillIn();
        ShowSaveState();
    }

    /// <summary>Shows the look in all the controls (also after the design was switched).</summary>
    public void FillIn()
    {
        _updating = true;
        _fontName.SelectedItem = _look.Text.Font;
        _textSize.Value = _look.TextSize;
        _boldText.Checked = _look.Text.Bold;
        _shadow.Checked = _look.Shadow;
        _arrow.SelectedIndex = (int)_look.Arrow.Type;
        _arrowWidth.Value = _look.Arrow.Width;
        _arrowHeight.Value = _look.Arrow.Height;
        _gear.SelectedIndex = (int)_look.Gear.Type;
        _gearSize.Value = _look.Gear.Size;
        _outline.Value = _look.OutlineWidth;
        _border.Value = _look.BorderWidth;
        _rounded.Checked = _look.Rounded;
        var grid = _look.Grid;
        _gridSetup.SelectedIndex = !grid.On ? 0 : grid.Preset is >= 0 and var preset ? preset + 1 : FrameSetup.Presets.Length + 1;
        _gridLine.Value = grid.Line;
        _gridCorner.Value = grid.Corner;
        _gridPadding.Value = grid.Padding;
        _gridGap.Value = grid.Gap;
        _gridFill.Value = grid.Fill;
        _gridAlign.SelectedIndex = (int)grid.Align;
        _editBoxes.Enabled = grid.On;
        var graphs = _look.Graphs;
        _graphs.SelectedIndex = (int)graphs.Place;
        _graphStyle.SelectedIndex = (int)graphs.Style;
        _graphTime.SelectedIndex = Array.FindIndex(GraphLook.Periods, p => p.Seconds == graphs.Seconds);
        _graphWidth.Value = graphs.Width;
        _graphLine.Value = graphs.Line;
        _graphOpacity.Value = graphs.Opacity;
        _graphGradient.Checked = graphs.Gradient;
        _graphFit.Checked = graphs.Fit;
        if (grid.On)
            _boxes?.FillIn();
        else
            _boxes?.Close();
        (_backgroundSlider.Value, _textSlider.Value) = _transparency();
        _minimalBox.Checked = _minimal();
        _classicBox.Checked = !_minimal();
        _warmFrom.Value = _look.WarmFrom;
        _hotAbove.Value = _look.HotAbove;
        _theme.SelectedIndex = 0;
        _updating = false;
        ShowSelected();
    }

    /// <summary>Asks for a profile's name.</summary>
    private sealed class NameDialog : Form
    {
        private NameDialog(string name, float scale)
        {
            int S(int px) => (int)Math.Round(px * scale);
            Text = "Save profile";
            AutoScaleMode = AutoScaleMode.None;
            Font = new Font("Segoe UI", 12f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            BackColor = Back;
            ForeColor = Text1;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            TopMost = true;
            ClientSize = new Size(S(280), S(104));
            Controls.Add(new Label { Text = "Name of the profile", Bounds = new Rectangle(S(14), S(12), S(250), S(18)) });
            Box = new TextBox { Text = name, MaxLength = 40, BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, Bounds = new Rectangle(S(14), S(34), S(252), S(24)) };
            Controls.Add(Box);
            Button Make(string text, int x, DialogResult result)
            {
                var b = new Button { Text = text, DialogResult = result, FlatStyle = FlatStyle.Flat, BackColor = Field, Bounds = new Rectangle(S(x), S(68), S(76), S(27)) };
                b.FlatAppearance.BorderColor = Line;
                Controls.Add(b);
                return b;
            }
            AcceptButton = Make("Save", 108, DialogResult.OK);
            CancelButton = Make("Cancel", 190, DialogResult.Cancel);
        }

        private TextBox Box { get; }

        public static string? Ask(Form owner, string name, float scale)
        {
            using var dialog = new NameDialog(name, scale);
            return dialog.ShowDialog(owner) == DialogResult.OK && Profiles.CleanName(dialog.Box.Text) is { Length: > 0 } chosen ? chosen : null;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape)
            Close();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _font.Dispose();
            _bold.Dispose();
        }
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string app, string? idList);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
