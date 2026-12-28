using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>What the Appearance panel changes: MiniMon's look, and what's around it.</summary>
internal interface IAppearanceHost
{
    /// <summary>The window's title.</summary>
    string Title { get; }

    /// <summary>The overlay it's for, which has what it shows and where it is as well; null for MiniMon itself.</summary>
    OverlaySetup? Overlay { get; }

    /// <summary>Where its profiles are.</summary>
    Profiles Profiles { get; }

    /// <summary>Colors and so on. Changes show with <see cref="ShowLook"/>.</summary>
    Look Look { get; }
    void ShowLook();

    /// <summary>What's shown now that can have a divider before it, in order, and whether it does.</summary>
    IEnumerable<(LookColor What, bool Divided)> DividerPlaces { get; }

    /// <summary>How many pixels on the screen one at the standard size is, where this part is shown.</summary>
    float ScaleOf(Part part);

    /// <summary>The Minimal design, else Classic.</summary>
    bool Minimal { get; }
    void SetDesign(bool minimal);

    /// <summary>In percent.</summary>
    (int Background, int Text) Transparency { get; }
    void SetTransparency(int background, int text);

    /// <summary>What a component is called, by its label; null if that isn't known.</summary>
    string? HardwareName(LookColor label, bool brief);

    /// <summary>Whether something is shown at all (Settings → Readings and so on).</summary>
    bool IsShown(GridItem item);

    /// <summary>Settings → Hardware pictures: which ones they are.</summary>
    void ChoosePictures();

    /// <summary>Settings → Live motherboard: what's where on it.</summary>
    void ArrangeBoard();

    /// <summary>Which of the extra values are shown.</summary>
    Reading Extra { get; set; }

    /// <summary>How MiniMon looks now, to compare with, and to go back to with <see cref="Apply"/>.</summary>
    string Capture();

    /// <summary>The same as a profile, which also has where the modules are.</summary>
    string CaptureProfile();
    void Apply(string state);

    /// <summary>The profile in use, if any.</summary>
    string? Profile { get; }
    void UseProfile(string? name);

    /// <summary>Looks like one of the profiles from now on.</summary>
    void SwitchTo(string name, string profile)
    {
        Apply(profile);
        UseProfile(name);
    }

    /// <summary>Keeps how MiniMon looks now, also in the profile in use if asked.</summary>
    void Keep(bool inProfile);
}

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
        ("All text", new (LookColor?, string)[] { (null, "Font"), (LookColor.Outline, "Outline"), (LookColor.Divider, "Dividers") }),
        ("Automatic colors", new (LookColor?, string)[] { (LookColor.Low, "Low"), (LookColor.Medium, "Medium"), (LookColor.High, "High") }),
        ("Window", new (LookColor?, string)[] { (LookColor.Background, "Background"), (LookColor.Border, "Window outline"), (LookColor.GridLine, "Frame setup"), (null, PicturesRow), (LookColor.GraphCool, "Graphs"), (LookColor.Arrow, "Arrow"), (LookColor.Gear, "Gear") }),
        ("GPU", new (LookColor?, string)[] { (LookColor.GpuLabel, "Name"), (LookColor.GpuTemp, "Temperature"), (LookColor.GpuLoad, "Load"), (LookColor.GpuMemory, "VRAM used"), (LookColor.GpuFree, "VRAM free") }),
        ("RAM", new (LookColor?, string)[] { (LookColor.RamLabel, "Name"), (LookColor.RamTemp, "Temperature"), (LookColor.RamMemory, "Used"), (LookColor.RamFree, "Free") }),
        ("CPU", new (LookColor?, string)[] { (LookColor.CpuLabel, "Name"), (LookColor.CpuTemp, "Temperature"), (LookColor.CpuLoad, "Load") }),
        ("Other values", new (LookColor?, string)[] { (LookColor.TopTemp, "Top temperatures"), (LookColor.Fps, "FPS") }),
        (Extras.Title, Extras.All.Where(e => Look.PartOf(e.What) is not (Part.Ssd or Part.Network)).Select(e => ((LookColor?)e.What, e.Name)).ToArray()),
        ("SSD", new (LookColor?, string)[] { (LookColor.SsdTemp, "Temperature") }),
        ("Network", new (LookColor?, string)[] { (LookColor.NetDown, "Download"), (LookColor.NetUp, "Upload") }),
        ("Status message", new (LookColor?, string)[] { (LookColor.StatusOptimal, "Optimal"), (LookColor.StatusMedium, "Medium load"), (LookColor.StatusHeavy, "Heavy load"), (LookColor.StatusWarning, "Warning"), (LookColor.StatusWord, "Label") }),
    };

    /// <summary>The drives in this PC, and its motherboard. Only the window has them.</summary>
    private static IEnumerable<(string Heading, (LookColor? What, string Name)[] Items)> OtherGroups => Enumerable.Range(0, Drives.All.Count).Select(i =>
    {
        (LookColor?, string) Its(LookColor first, string name) => (Drives.At(first, i), name);
        return (Drives.TitleOf(i), new[] { Its(LookColor.Drive1Label, "Name"), Its(LookColor.Drive1Temp, "Temperature"), Its(LookColor.Drive1Load, "Activity"), Its(LookColor.Drive1Used, "Used"), Its(LookColor.Drive1Free, "Free") });
    }).Concat(HardwareNames.Board is null ? [] : new[] { (BoardHeading, new (LookColor?, string)[] { (LookColor.BoardLabel, "Name") }) });

    private const string BoardHeading = "Motherboard";

    private static readonly (string Heading, (LookColor? What, string Name)[] Items) OverlayGroup = ("Overlay", new (LookColor?, string)[] { (null, ShowsRow), (null, PlaceRow) });
    private const string ShowsRow = "What it shows", PlaceRow = "Where it is", PicturesRow = "Hardware pictures";

    /// <param name="Name">Empty for a heading.</param>
    /// <param name="What">Null for something without a color (the font).</param>
    /// <param name="Of">Whose heading it is, if that isn't in its text.</param>
    private sealed record Row(string Heading, string Name, LookColor? What, Part? Of = null)
    {
        public bool IsHeading => Name.Length == 0;

        /// <summary>The heading where the extra values are chosen.</summary>
        public bool IsExtras => IsHeading && Heading == Extras.Title;
        public bool CanSelect => !IsHeading || IsExtras || Part is not null;

        /// <summary>The part of the PC a heading stands for: then it can be selected, to change everything about that.</summary>
        public Part? Part => !IsHeading ? null : Of ?? Heading switch
        {
            "GPU" => MiniMon.Part.Gpu,
            "RAM" => MiniMon.Part.Ram,
            "CPU" => MiniMon.Part.Cpu,
            "SSD" => MiniMon.Part.Ssd,
            "Network" => MiniMon.Part.Network,
            "Status message" => MiniMon.Part.Status,
            _ => null,
        };
    }

    /// <summary>The settings below the color, of which only those for what's selected are shown.</summary>
    private enum Page { None, Text, Font, Background, Outline, Dividers, Frame, Grid, Pictures, Graphs, Arrow, Gear, Limits, Shows, Place, Extras }

    private readonly List<(Control Control, Page Page)> _pages = new();
    private Page _making; // the page that controls being made belong to

    private readonly Look _look;
    private readonly IAppearanceHost _host;
    private readonly float _scale;
    private readonly Font _font, _bold;

    private readonly ListBox _list;
    private readonly Label _title, _hint;
    private readonly ColorPicker _picker;
    private readonly TextBox _hex, _message;
    private readonly Button _default;
    private readonly ComboBox _theme, _fontName;
    private readonly CheckBox _boldText, _shadow, _rounded, _minimalBox, _classicBox;
    private readonly Button _save, _saveToProfile;
    private readonly PercentSlider _backgroundSlider, _textSlider, _spacing, _moveX, _moveY, _apart;
    private string _saved;
    private bool _hasSaved;
    private const string Same = "As all text";
    private readonly Button _pickText, _pickOutline;
    private readonly ComboBox _ownFont, _ownBold, _ownOutline, _profile;
    private readonly NumericUpDown _ownSize, _textSize;
    private bool _pickingOutline; // the color being picked is the text's outline's
    private readonly CheckBox _hardware, _shortName, _ownItalic;
    private readonly CheckBox _showName;
    private readonly TextBox _ownName;
    private readonly ComboBox _gridSetup, _gridAlign;
    private readonly NumericUpDown _gridLine, _gridCorner, _gridPadding, _gridGap, _gridFill;
    private readonly Button _editBoxes;
    private readonly List<(CheckBox Box, GridItem Picture)> _pictures = new();
    private readonly NumericUpDown _pictureSize, _pictureStrength;
    private readonly ComboBox _pictureColor;
    private readonly CheckBox _pictureFill, _pictureFlow, _pictureReleased, _boardLive;
    private readonly ComboBox _divider;
    private readonly NumericUpDown _dividerWidth, _dividerHeight;
    private readonly CheckBox _dividerFollows;
    private readonly CheckedListBox _dividersAt;

    /// <summary>Something in the list of what can have a divider before it.</summary>
    private sealed record DividerPlace(LookColor What)
    {
        public override string ToString()
        {
            if (What == LookColor.StatusOptimal)
                return "Status message";
            foreach (var (heading, items) in Groups)
            {
                foreach (var (what, name) in items)
                {
                    if (what == What)
                        return Look.IsName(What) ? heading : heading is "GPU" or "RAM" or "CPU" or "SSD" && !name.StartsWith("VRAM", StringComparison.Ordinal) ? $"{heading} {name.ToLowerInvariant()}" : name;
                }
            }
            return What.ToString();
        }
    }
    private FrameSetupForm? _boxes;
    private readonly ComboBox _graphs, _graphStyle, _graphTime;
    private readonly NumericUpDown _graphWidth, _graphLine, _graphOpacity;
    private readonly CheckBox _graphGradient, _graphFit;
    private readonly Button _graphReadings;
    private readonly NumericUpDown _graphHeight, _gearX, _gearY;
    private readonly Label _formatCaption;
    private readonly ComboBox _format;
    private readonly CheckBox _adaptive, _autoColors, _auto;
    private readonly InfoIcon _releaseInfo;
    private TextFrameForm? _frameWindow; // the frame of the text that's selected, while it's open
    private const string ReleaseTip = "Released, it gets a window of its own.\n\u2022 Drag it anywhere. Next to MiniMon or another module it snaps into place.\n\u2022 Snapped together, they move as one when you drag any of them, MiniMon too.\n\u2022 Double-click it to free it from the others, then drag it on its own.\n\u2022 Drag its edges to resize it.\n\u2022 Right-click it for a frame (snapped together, they share one), or to put it back.";
    private readonly CheckBox _graphNames, _releaseGraphs, _release, _releaseGraph, _releaseAll;
    private readonly Label _ownGraphCaption;
    private readonly ComboBox _ownGraph;
    private readonly NumericUpDown[] _backgroundEdges, _frameEdges; // left, top, right, bottom
    private readonly HashSet<Control> _minimalOnly = new(); // not shown in the Classic design
    private readonly HashSet<Control> _windowOnly = new(); // not shown for the overlay: it can't be released, for one
    private readonly Button _frameButton;
    private readonly List<(CheckBox Box, Reading Flag)> _extras = new();
    private readonly CheckBox _statusLabel;
    private readonly TextBox _statusLabelText;
    private readonly Label _statusLabelMove;
    private readonly NumericUpDown _statusLabelX, _statusLabelY;
    private readonly List<(CheckBox Box, Func<OverlaySetup, bool> Get)> _shows = new(); // the overlay's
    private readonly ComboBox? _corner, _arrangement;
    private readonly NumericUpDown? _offsetX, _offsetY;
    private readonly ToolTip _saveTip = new();
    private readonly ComboBox _arrow, _gear;
    private readonly NumericUpDown _gearSize, _arrowWidth, _arrowHeight, _outline, _border, _warmFrom, _hotAbove;
    private bool _updating; // the controls are being filled in: not a change by the user

    public AppearanceForm(IAppearanceHost host, float scale)
    {
        _host = host;
        _look = host.Look;
        _saved = host.Capture();
        _scale = scale;
        _font = new Font("Segoe UI", 12f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _bold = new Font("Segoe UI", 12f * scale, FontStyle.Bold, GraphicsUnit.Pixel);

        Text = host.Title;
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
        // The drives and the motherboard after the CPU.
        int others = Array.FindIndex(Groups, g => g.Heading == "CPU") + 1;
        foreach (var (heading, items) in host.Overlay is null ? Groups.Take(others).Concat(OtherGroups).Concat(Groups.Skip(others)) : Groups.Prepend(OverlayGroup))
        {
            _list.Items.Add(new Row(heading, "", null, items[0].What is LookColor first && Drives.Has(first) ? Look.PartOf(first) : null));
            foreach (var (what, name) in items.Where(i => host.Overlay is null || i.What is not (LookColor.Arrow or LookColor.Gear) && i.Name != PicturesRow))
                _list.Items.Add(new Row(heading, name, what));
        }
        _list.DrawItem += DrawRow;
        Activated += (_, _) => FillDividerPlaces(); // values may have been turned on or off in Settings
        _list.SelectedIndexChanged += (_, _) =>
        {
            // A heading that isn't a part of the PC has nothing to change: on to what's next, the way it was going.
            int from = _lastSelected;
            _lastSelected = _list.SelectedIndex;
            if (_list.SelectedItem is Row { CanSelect: false })
                _list.SelectedIndex = _list.SelectedIndex == from - 1 && _list.SelectedIndex > 0 ? _list.SelectedIndex - 1 : _list.SelectedIndex + 1;
            else
                ShowSelected();
        };
        Controls.Add(_list);

        // ---- right: its color
        int x = S(248), w = S(300);
        _title = Put(new Label { Font = _bold, AutoEllipsis = true }, x, S(12), S(170), S(20)); // the buttons for what to color are beside it
        _picker = Put(new ColorPicker(scale) { BackColor = Back }, x, S(38), w, S(220));
        _picker.Picked += color => SetSelected(color);
        _hex = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = 7 }, x, S(268), S(84), S(24));
        _hex.TextChanged += (_, _) =>
        {
            if (!_updating && Look.ParseColor(_hex.Text) is Color typed && _hex.Text.Trim('#', ' ').Length == 6)
                SetSelected(typed, fromHex: true);
        };
        _default = Put(new Button(), x + S(94), S(266), w - S(94), S(27));
        _default.Click += (_, _) => SetSelected(null);
        _hint = Put(new Label { ForeColor = Text2 }, x, S(300), w, S(36));

        _message = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = 60 }, x, S(304), w, S(24));
        _message.TextChanged += (_, _) =>
        {
            if (_updating || !Look.IsStatus(Selected))
                return;
            _look.SetMessage(Selected, _message.Text);
            _host.ShowLook();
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
        _autoColors = Put(Check("Automatic colors for all values"), x, y + S(104), w, S(22));
        _autoColors.CheckedChanged += (_, _) => Change(() => _look.AutoColors = _autoColors.Checked);
        Put(new Label { Text = "Low, medium or high by the value (see Automatic colors). Off: each value keeps one color.", ForeColor = Text2 }, x, y + S(128), w, S(34));

        // How close the texts are to each other: not through Change either, for the same reason as below.
        _spacing = Put(new PercentSlider(scale, _font, "Spacing", Look.MaxSpacing) { BackColor = Back, Standard = 100, Precise = true }, x - S(8), y + S(34), w + S(8), S(28));
        _spacing.Changed += percent =>
        {
            _look.Spacing = percent;
            _host.ShowLook();
            ShowSaveState();
        };
        _saveTip.SetToolTip(_spacing, "How close the values are to each other. 100% is the standard.");

        // See-through (the minimal design only): not through Change, which would fill in all the
        // controls again on every step of a drag.
        _textSlider = Put(new PercentSlider(scale, _font, "Transparency", AppSettings.MaxTextTransparency) { BackColor = Back }, x - S(8), y + S(62), w + S(8), S(28));
        _minimalOnly.Add(_textSlider);
        _textSlider.Changed += percent =>
        {
            _host.SetTransparency(_host.Transparency.Background, percent);
            ShowSaveState();
        };
        _making = Page.Background;
        _backgroundSlider = Put(new PercentSlider(scale, _font, "Transparency", AppSettings.MaxTransparency) { BackColor = Back }, x - S(8), S(300), w + S(8), S(28));
        _minimalOnly.Add(_backgroundSlider);
        _backgroundEdges = EdgeNumbers(S(338), edges => _look.BackgroundEdges = edges);
        _windowOnly.Add(_adaptive = Put(Check("Adapt text and outline to what's behind the window"), x, S(432), w, S(22)));
        _adaptive.CheckedChanged += (_, _) => Change(() => _look.Adaptive = _adaptive.Checked);
        _minimalOnly.Add(_adaptive);
        var adaptInfo = Put(new Label { Text = "Lighter or darker, so it stays readable when the background is see-through.", ForeColor = Text2 }, x, S(456), w, S(34));
        _minimalOnly.Add(adaptInfo);
        _windowOnly.Add(adaptInfo);
        _backgroundSlider.Changed += percent =>
        {
            _host.SetTransparency(percent, _host.Transparency.Text);
            ShowSaveState();
        };

        // ---- one text's own
        _making = Page.Text;
        _pickText = Put(new Button { Text = "Text" }, x + S(176), S(8), S(60), S(25));
        _pickOutline = Put(new Button { Text = "Outline" }, x + S(238), S(8), S(62), S(25));
        _pickText.Click += (_, _) => PickFor(outline: false);
        _pickOutline.Click += (_, _) => PickFor(outline: true);
        // A reading: colored by its value, or one color (shown for readings only, see ShowSelected).
        _auto = Put(Check("Automatic color: low, medium or high by the value"), x, S(300), w, S(22));
        _auto.CheckedChanged += (_, _) => Change(() =>
        {
            _look.SetFixed(Selected, !_auto.Checked);
            if (_auto.Checked)
                _look[Selected] = null; // its own color would be in the way
        });
        // A name: the hardware's own (shown for names only, see ShowSelected).
        _hardware = Put(Check("Show hardware name"), x, S(298), S(150), S(22));
        _hardware.CheckedChanged += (_, _) => ChangeName(n => n with { Hardware = _hardware.Checked });
        _shortName = Put(Check("Shorten"), x + S(160), S(298), S(120), S(22));
        _shortName.CheckedChanged += (_, _) => ChangeName(n => n with { Short = _shortName.Checked });
        _ownName = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = NameLook.MaxLength }, x, S(321), w, S(24));
        _ownName.TextChanged += (_, _) =>
        {
            if (_updating || !Look.IsName(Selected))
                return;
            _look.SetName(Selected, _look.NameOf(Selected) with { Own = _ownName.Text.Trim() });
            _host.ShowLook();
            ShowSaveState();
        };
        y = S(350);
        Caption("Font", y);
        _ownFont = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _ownFont.Items.Add(Same);
        _ownFont.Items.AddRange(FontFamily.Families.Select(f => (object)f.Name).ToArray());
        _ownFont.SelectedIndexChanged += (_, _) => ChangeText(t => t with { Font = _ownFont.SelectedIndex > 0 ? (string)_ownFont.SelectedItem! : null });
        Caption("Weight", y += S(29));
        _ownBold = Put(Combo(), x + S(100), y, S(130), S(24));
        _ownBold.Items.AddRange(new object[] { Same, "Regular", "Bold" });
        _ownBold.SelectedIndexChanged += (_, _) => ChangeText(t => t with { Bold = _ownBold.SelectedIndex switch { 1 => false, 2 => true, _ => null } });
        _ownItalic = Put(Check("Italic"), x + S(240), y, S(60), S(24));
        _ownItalic.CheckedChanged += (_, _) => ChangeText(t => t with { Italic = _ownItalic.Checked == (SelectedPart is null && Look.IsItalic(Selected)) ? null : _ownItalic.Checked });
        Caption("Size", y += S(29), "%");
        _ownSize = Put(Number(TextLook.MinSize, TextLook.MaxSize), x + S(100), y, S(56), S(24));
        _ownSize.Increment = 5;
        _ownSize.ValueChanged += (_, _) => ChangeText(t => t with { Size = (int)_ownSize.Value });
        var resetText = Put(new Button { Text = "Reset" }, x + S(240), y - S(1), S(60), S(26));
        resetText.Click += (_, _) => Change(() =>
        {
            if (SelectedPart is Part part)
                _look.ResetPart(part);
            else
                _look.ResetText(Selected);
            if (MovedPart is Part moved)
                _look.SetMove(moved, Point.Empty);
        });
        _saveTip.SetToolTip(resetText, "Back to the standard look for this: color, font, frame and the rest");
        Caption("Outline", y += S(29));
        _frameButton = Put(new Button { Text = "Frame…" }, x + S(240), y - S(1), S(60), S(26));
        _frameButton.Click += (_, _) => ShowFrame();
        _ownOutline = Put(Combo(), x + S(100), y, S(130), S(24));
        _ownOutline.MaxDropDownItems = Look.MaxOutline + 2;
        _ownOutline.Items.AddRange(Enumerable.Range(1, Look.MaxOutline).Select(n => (object)$"{n} px").Prepend("None").Prepend(Same).ToArray());
        _ownOutline.SelectedIndexChanged += (_, _) => ChangeText(t => t with { OutlineWidth = _ownOutline.SelectedIndex > 0 ? _ownOutline.SelectedIndex - 1 : null });
        // A value's graph, and both as modules (see ShowSelected).
        _formatCaption = Caption("Written as", y += S(29));
        _format = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _format.SelectedIndexChanged += (_, _) => Change(() => _look.SetFormat(Selected, _format.SelectedIndex));
        _ownGraphCaption = Caption("Graph style", y += S(29));
        _ownGraph = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _ownGraph.MaxDropDownItems = GraphPainter.Names.Length + 1;
        _ownGraph.Items.Add("As all graphs");
        _ownGraph.Items.AddRange(GraphPainter.Names); // as GraphStyle
        _ownGraph.SelectedIndexChanged += (_, _) => Change(() =>
        {
            _look.SetGraphStyle(Selected, _ownGraph.SelectedIndex > 0 ? (GraphStyle)(_ownGraph.SelectedIndex - 1) : null);
            if (_ownGraph.SelectedIndex > 0) // to see it is why it was picked
                _look.ShowGraph(GraphLook.ReadingOf(Selected));
        });
        // Whether a name is shown at all: below its sliders and Release.
        _showName = Put(Check("Show the name"), x, y + S(53), w, S(22));
        _showName.CheckedChanged += (_, _) => ChangeName(n => n with { Hidden = !_showName.Checked });
        _saveTip.SetToolTip(_showName, "Unchecked, only the values are shown.");
        // The word that goes with all four status messages, where a value has its format and its graph.
        _statusLabel = Put(Check("Show"), x, y - S(29), S(98), S(24));
        _statusLabel.CheckedChanged += (_, _) => Change(() => _look.StatusLabel = _look.StatusLabel with { On = _statusLabel.Checked });
        _statusLabelText = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = StatusLabel.MaxLength }, x + S(100), y - S(29), w - S(100), S(24));
        _statusLabelText.TextChanged += (_, _) =>
        {
            if (_updating)
                return;
            _look.StatusLabel = _look.StatusLabel with { Text = _statusLabelText.Text };
            _host.ShowLook();
            ShowSaveState();
        };
        _statusLabelText.Leave += (_, _) => ShowSelected(); // emptied, it has its standard text back
        // Where the name of a part of the PC is (on its own page, too), or the status message: only that moves.
        _moveX = Put(new PercentSlider(scale, _font, "Left / right", ReachX) { BackColor = Back, Reach = ReachX, Standard = 0, Unit = "px", Precise = true }, x - S(8), y - S(31), w + S(8), S(28));
        _saveTip.SetToolTip(_moveX, MoveTip);
        _moveX.Changed += px => Slide(() => _look.SetMove(MovedPart!.Value, _look.MoveOf(MovedPart!.Value) with { X = AtStandardSize(px) }));
        _moveY = Put(new PercentSlider(scale, _font, "Up / down", ReachY) { BackColor = Back, Reach = ReachY, Standard = 0, Unit = "px", Precise = true }, x - S(8), y - S(3), w + S(8), S(28));
        _saveTip.SetToolTip(_moveY, MoveTip);
        _moveY.Changed += px => Slide(() => _look.SetMove(MovedPart!.Value, _look.MoveOf(MovedPart!.Value) with { Y = AtStandardSize(px) }));
        // The network's two values, from each other: between the other two sliders and Release (see ShowSelected).
        _apart = Put(new PercentSlider(scale, _font, "Distance", ReachX) { BackColor = Back, Reach = ReachX, Standard = 0, Unit = "px", Precise = true }, x - S(8), y + S(25), w + S(8), S(28));
        _saveTip.SetToolTip(_apart, "How far the download and the upload are from each other: 0 is the standard, below 0 is closer.\nOne step is one pixel on the screen: use − and +, or type the number.");
        _apart.Changed += px => Slide(() => _look.NetworkApart = AtStandardSize(px));
        _statusLabelMove = Put(new Label { Text = "Move it right and down, px", TextAlign = ContentAlignment.MiddleLeft }, x, y, S(176), S(24));
        _statusLabelX = Put(Number(-StatusLabel.MaxMove, StatusLabel.MaxMove), x + S(180), y, S(56), S(24));
        _statusLabelX.ValueChanged += (_, _) => Change(() => _look.StatusLabel = _look.StatusLabel with { X = (int)_statusLabelX.Value });
        _statusLabelY = Put(Number(-StatusLabel.MaxMove, StatusLabel.MaxMove), x + S(244), y, S(56), S(24));
        _statusLabelY.ValueChanged += (_, _) => Change(() => _look.StatusLabel = _look.StatusLabel with { Y = (int)_statusLabelY.Value });
        _saveTip.SetToolTip(_statusLabel, host.Overlay is null
            ? "A word that goes with the status message, the same for all four messages. Drag it where you like: it snaps to the rest."
            : "A word beside the status message, the same for all four messages. Below 0 moves it left and up.");
        _release = Put(Check("Release"), x, y += S(30), S(150), S(22));
        _release.CheckedChanged += (_, _) => Change(() => _look.Release(Modules.Of(Selected)!.Value, _release.Checked));
        _releaseInfo = Put(new InfoIcon(ReleaseTip, Back, Text2, Text1), x + S(150), y + S(4), S(14), S(14)); // right after the text, see ShowSelected
        _releaseGraph = Put(Check("Release its graph"), x + S(160), y, S(140), S(22));
        _releaseGraph.CheckedChanged += (_, _) => Change(() =>
        {
            _look.Release(Modules.GraphOf(Selected)!.Value, _releaseGraph.Checked);
            if (_releaseGraph.Checked)
                _look.ShowGraph(GraphLook.ReadingOf(Selected));
        });
        _releaseAll = Put(Check("Release all"), x, y + S(23), S(300), S(22)); // of its component
        _releaseAll.CheckedChanged += (_, _) => Change(() => _look.Release(Modules.Of(Modules.ComponentOf(Selected))!.Value, _releaseAll.Checked));

        y = S(344);
        _making = Page.Outline;
        Caption("Thickness", y, "px");
        _outline = Put(Number(0, Look.MaxOutline), x + S(100), y, S(56), S(24));
        _outline.ValueChanged += (_, _) => Change(() => _look.OutlineWidth = (int)_outline.Value);

        _making = Page.Dividers;
        Caption("Style", y);
        _divider = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _divider.MaxDropDownItems = DividerLook.Styles.Length;
        _divider.Items.AddRange(DividerLook.Styles.Select(s => (object)s.Name).ToArray());
        _divider.SelectedIndexChanged += (_, _) => Change(() =>
        {
            var style = DividerLook.Styles[_divider.SelectedIndex];
            _look.Divider = _look.Divider with { Style = style.Style, Width = style.Width };
        });
        Caption("Width", y + S(30), "px");
        _dividerWidth = Put(Number(1, DividerLook.MaxWidth), x + S(100), y + S(30), S(56), S(24));
        _dividerWidth.ValueChanged += (_, _) => Change(() => _look.Divider = _look.Divider with { Width = (int)_dividerWidth.Value });
        Caption("Height", y + S(60), "px");
        _dividerHeight = Put(Number(DividerLook.MinHeight, DividerLook.MaxHeight), x + S(100), y + S(60), S(56), S(24));
        _dividerHeight.Value = 40; // to start from, when it doesn't follow the background any more
        _dividerHeight.ValueChanged += (_, _) => Change(() => _look.Divider = _look.Divider with { Height = (int)_dividerHeight.Value });
        _dividerFollows = Put(Check("Height follows the background"), x + S(100), y + S(86), w - S(100), S(22));
        _dividerFollows.CheckedChanged += (_, _) => Change(() => _look.Divider = _look.Divider with { Height = _dividerFollows.Checked ? 0 : (int)_dividerHeight.Value });
        var resetDivider = Put(new Button { Text = "Reset" }, x + w - S(76), y + S(43), S(76), S(27));
        resetDivider.Click += (_, _) => Change(_look.ResetDividers);
        _saveTip.SetToolTip(resetDivider, "Back to the thin line, where they are to begin with");
        Put(new Label { Text = "A divider before:", TextAlign = ContentAlignment.MiddleLeft }, x, y + S(110), w, S(20));
        _dividersAt = Put(new CheckedListBox { CheckOnClick = true, BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.None, IntegralHeight = false }, x, y + S(131), w, S(88));
        _dividersAt.ItemCheck += (_, e) =>
        {
            if (_updating || _dividersAt.Items[e.Index] is not DividerPlace place)
                return;
            bool on = e.NewValue == CheckState.Checked;
            BeginInvoke(() => Change(() => _look.SetDividerBefore(place.What, on))); // the list is filled in again, which can't be done in the middle of this
        };

        _making = Page.Frame;
        Caption("Thickness", y, "px");
        _border = Put(Number(0, Look.MaxBorder), x + S(100), y, S(56), S(24));
        _border.ValueChanged += (_, _) => Change(() => _look.BorderWidth = (int)_border.Value);
        _rounded = Put(Check("Rounded corners"), x, y + S(30), S(200), S(22));
        _frameEdges = EdgeNumbers(y + S(60), edges => _look.FrameEdges = edges, "It follows the background. Pixels to add to that:");
        _rounded.CheckedChanged += (_, _) => Change(() => _look.Rounded = _rounded.Checked);

        _making = Page.Grid;
        y = S(304);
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

        _making = Page.Pictures;
        y = S(40);
        void ChangePictures(Func<PictureLook, PictureLook> change) => Change(() => _look.Pictures = change(_look.Pictures));
        Put(new Label { Text = "Pictures of your hardware. Their color shows the temperature, and how far up it goes shows the load, or how full a drive is.", ForeColor = Text2 }, x, y, w, S(50));
        Caption("Shown", y += S(56));
        // The drives' and the motherboard's below the others', as many side by side as there's room for.
        int next = x + S(100);
        foreach (var (text, picture) in new[] { ("GPU", GridItem.GpuPicture), ("RAM", GridItem.RamPicture), ("CPU", GridItem.CpuPicture) }
            .Concat(Enumerable.Range(0, Drives.All.Count).Select(i => (Drives.TitleOf(i), Drives.At(GridItem.Drive1Picture, i)))).Concat(HardwareNames.Board is null ? [] : new[] { (BoardHeading, GridItem.BoardPicture) }))
        {
            int wide = Math.Max(S(62), S(24) + TextRenderer.MeasureText(text, _font).Width);
            if (next + wide > x + w || picture == GridItem.Drive1Picture)
                (next, y) = (x + S(100), y + S(25));
            var box = Put(Check(text), next, y + S(1), wide, S(22));
            next += wide + S(4);
            box.CheckedChanged += (_, _) => Change(() =>
            {
                _look.Grid.SetPicture(picture, box.Checked);
                _look.Grid.MakeRoomFor(Extras.All.Select(e => e.Box).Where(_host.IsShown)); // it may be a new setup
            });
            _pictures.Add((box, picture));
        }
        Caption("Size", y += S(34), "%");
        _pictureSize = Put(Number(PictureLook.MinSize, PictureLook.MaxSize), x + S(100), y, S(56), S(24));
        _pictureSize.Increment = 10;
        _pictureSize.ValueChanged += (_, _) => ChangePictures(p => p with { Size = (int)_pictureSize.Value });
        Caption("Color", y += S(34));
        _pictureColor = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _pictureColor.Items.AddRange(new object[] { "By temperature", "By load", "Their own" }); // as PictureColor
        _pictureColor.SelectedIndexChanged += (_, _) => ChangePictures(p => p with { Color = (PictureColor)_pictureColor.SelectedIndex });
        Caption("Strength", y += S(34), "%");
        _pictureStrength = Put(Number(PictureLook.MinStrength, 100), x + S(100), y, S(56), S(24));
        _pictureStrength.Increment = 5;
        _pictureStrength.ValueChanged += (_, _) => ChangePictures(p => p with { Strength = (int)_pictureStrength.Value });
        _pictureFill = Put(Check("In color only up to the load, like a gauge"), x, y += S(34), w, S(22));
        _pictureFill.CheckedChanged += (_, _) => ChangePictures(p => p with { Fill = _pictureFill.Checked });
        _pictureFlow = Put(Check("Rearrange them when I resize the window"), x, y += S(26), w, S(22));
        _pictureFlow.CheckedChanged += (_, _) => Change(() => _look.Grid.Flow = _pictureFlow.Checked);
        _saveTip.SetToolTip(_pictureFlow, "As many side by side as gives the largest pictures and text: all on one line in a wide window,\nbelow each other in a narrow one. In a small one, the names go first, then all but the main value of each part.\nUnchecked, they stay where Frame setup has them.");
        _pictureReleased = Put(Check("Also in released windows of the GPU, RAM and CPU"), x, y += S(26), w, S(22));
        _pictureReleased.CheckedChanged += (_, _) => ChangePictures(p => p with { Released = _pictureReleased.Checked });
        _boardLive = Put(Check("Live motherboard: the parts on it, in their places"), x, y += S(26), w, S(22));
        _boardLive.CheckedChanged += (_, _) => Change(() =>
        {
            _look.Board = _look.Board with { Live = _boardLive.Checked };
            if (!_boardLive.Checked)
                return;
            _look.Grid.SetPicture(GridItem.BoardPicture, true); // that's where it is
            _look.Grid.MakeRoomFor(Extras.All.Select(e => e.Box).Where(_host.IsShown)); // it may be a new setup
        });
        _saveTip.SetToolTip(_boardLive, "Instead of just the motherboard's picture: each part on it in its color, with lines between them,\nthe network and the fans. The ready-made profile \"Circuit\" is a design with nothing else.");
        var choose = Put(new Button { Text = "Choose the pictures…" }, x, y += S(34), S(150), S(27));
        var arrange = Put(new Button { Text = "Move the parts…" }, x + S(158), y, S(130), S(27));
        arrange.Click += (_, _) => host.ArrangeBoard();
        _boardLive.CheckedChanged += (_, _) => arrange.Enabled = _boardLive.Checked;
        arrange.Enabled = false;
        _saveTip.SetToolTip(arrange, "Move each part to where it sits on your motherboard,\nchoose what's shown on it, and name your fans.");
        choose.Click += (_, _) => host.ChoosePictures();
        _saveTip.SetToolTip(choose, "MiniMon gets photos of your hardware from the internet.\nPick others, use your own, or turn that off.");
        Put(new Label { Text = "Low, medium and high have the colors and limits under Automatic colors. To move a picture to another box, use Frame setup → Edit boxes.", ForeColor = Text2 }, x, y + S(38), w, S(54));

        _making = Page.Graphs;
        y = S(302);
        void ChangeGraphs(Func<GraphLook, GraphLook> change) => Change(() => _look.Graphs = change(_look.Graphs));
        Caption("Graphs", y);
        _graphs = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _graphs.Items.AddRange(GraphLook.Places.Select(p => (object)p.Name).ToArray());
        _graphs.SelectedIndexChanged += (_, _) => Change(() =>
        {
            _look.Graphs = _look.Graphs with { Place = GraphLook.Places[_graphs.SelectedIndex].Place };
            ShowSomeGraph();
        });
        Caption("Style", y += S(29));
        _graphStyle = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _graphStyle.MaxDropDownItems = GraphPainter.Names.Length;
        _graphStyle.Items.AddRange(GraphPainter.Names); // as GraphStyle
        // Also when the same one is picked again: a value's own style may be in the way of it.
        void StyleAll() => Change(() => _look.SetAllGraphStyles((GraphStyle)_graphStyle.SelectedIndex));
        _graphStyle.SelectedIndexChanged += (_, _) => StyleAll();
        _graphStyle.SelectionChangeCommitted += (_, _) => StyleAll();
        _saveTip.SetToolTip(_graphStyle, "For every graph. To give one of them another style, pick it afterwards on that value's own page.");
        Caption("Time", y += S(29));
        _graphTime = Put(Combo(), x + S(100), y, S(70), S(24));
        _graphTime.Items.AddRange(GraphLook.Periods.Select(p => (object)p.Name).ToArray());
        _graphTime.SelectedIndexChanged += (_, _) => ChangeGraphs(l => l with { Seconds = GraphLook.Periods[_graphTime.SelectedIndex].Seconds });
        Second("Opacity, %", y);
        _graphOpacity = Put(Number(5, 100), x + S(244), y, S(56), S(24));
        _graphOpacity.Increment = 5;
        _graphOpacity.ValueChanged += (_, _) => ChangeGraphs(l => l with { Opacity = (int)_graphOpacity.Value });
        Caption("Line, px", y += S(29));
        _graphLine = Put(Number(1, GraphLook.MaxLine), x + S(100), y, S(56), S(24));
        _graphLine.ValueChanged += (_, _) => ChangeGraphs(l => l with { Line = (int)_graphLine.Value });
        Second("Width", y);
        _graphWidth = Put(Number(GraphLook.MinWidth, GraphLook.MaxWidth), x + S(244), y, S(56), S(24));
        _graphWidth.Increment = 4;
        _graphWidth.ValueChanged += (_, _) => ChangeGraphs(l => l with { Width = (int)_graphWidth.Value });
        Put(new Label { Text = "Height 0: what suits the place", ForeColor = Text2, TextAlign = ContentAlignment.MiddleLeft }, x, y += S(29), S(170), S(24));
        Second("Height", y);
        _graphHeight = Put(Number(0, GraphLook.MaxHeight), x + S(244), y, S(56), S(24));
        _graphHeight.Increment = 4;
        _graphHeight.ValueChanged += (_, _) => ChangeGraphs(l =>
        {
            // From "what suits the place" straight to the lowest there is, and back.
            int height = (int)_graphHeight.Value;
            return l with { Height = height >= GraphLook.MinHeight ? height : height > l.Height ? GraphLook.MinHeight : 0 };
        });
        _graphGradient = Put(Check("Color by value"), x, y += S(31), S(140), S(22));
        _graphGradient.CheckedChanged += (_, _) => ChangeGraphs(l => l with { Gradient = _graphGradient.Checked });
        _graphFit = Put(Check("Zoom in on changes"), x + S(150), y, S(150), S(22));
        _graphFit.CheckedChanged += (_, _) => ChangeGraphs(l => l with { Fit = _graphFit.Checked });
        int releaseWidth = S(20) + TextRenderer.MeasureText("Release all graphs", _font).Width;
        _releaseGraphs = Put(Check("Release all graphs"), x, y += S(25), releaseWidth, S(22));
        _windowOnly.Add(_releaseGraphs);
        _windowOnly.Add(Put(new InfoIcon(ReleaseTip, Back, Text2, Text1), x + releaseWidth + S(2), y + S(4), S(14), S(14)));
        _releaseGraphs.CheckedChanged += (_, _) => Change(() =>
        {
            if (_releaseGraphs.Checked && _look.Graphs.Place == GraphPlace.Off)
                _look.Graphs = _look.Graphs with { Place = GraphPlace.Beside };
            ShowSomeGraph();
            foreach (var id in ShownGraphs)
                _look.Release(id, _releaseGraphs.Checked);
        });
        _graphNames = Put(Check("Names when released"), x + S(150), y, S(150), S(22));
        _windowOnly.Add(_graphNames);
        _graphNames.CheckedChanged += (_, _) => ChangeGraphs(l => l with { Names = _graphNames.Checked });
        _graphReadings = Put(new Button { Text = "Choose readings…" }, x + S(100), y + S(28), w - S(100), S(27));
        _graphReadings.Click += (_, _) => ChooseGraphs();
        var resetGraphs = Put(new Button { Text = "Reset" }, x, y + S(28), S(92), S(27));
        resetGraphs.Click += (_, _) => Change(() =>
        {
            _look.ResetGraphs();
            ShowSomeGraph();
        });
        _saveTip.SetToolTip(resetGraphs, "Back to the standard graphs: style, time, size and colors (where they are stays)");
        y = S(344);

        _making = Page.Arrow;
        Caption("Type", y);
        _arrow = Put(Combo(), x + S(100), y, S(150), S(24));
        _arrow.Items.AddRange(new object[] { "Triangle", "Hollow triangle", "Chevron", "Double chevron", "Tab", "Line", "Dots", "Dot",
            "Arrow", "Triple chevron", "Rounded triangle", "Arc", "Wave", "Bracket", "Two lines", "Diamond", "Star", "Heart", "Plus and minus", "Lightning", "Cat ears" }); // as ArrowType
        _arrow.MaxDropDownItems = _arrow.Items.Count;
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
        _gear.Items.AddRange(new object[] { "None", "Gear", "Solid gear", "Menu lines", "Dots", "Vertical dots", "Sliders", "Ring", "Dot" }); // None, then as GearType
        _gear.SelectedIndexChanged += (_, _) => Change(() => _look.Gear = _look.Gear with { Type = _gear.SelectedIndex == 0 ? GearType.None : (GearType)(_gear.SelectedIndex - 1) });
        Caption("Size", y + S(34), "px");
        _gearSize = Put(Number(GearShape.MinSize, GearShape.MaxSize), x + S(100), y + S(34), S(56), S(24));
        _gearSize.ValueChanged += (_, _) => Change(() => _look.Gear = _look.Gear with { Size = (int)_gearSize.Value });
        Put(new Label { Text = "Move it, px (below 0: left and up)", ForeColor = Text2, TextAlign = ContentAlignment.MiddleLeft }, x, y + S(68), w, S(20));
        Caption("Right", y + S(92));
        _gearX = Put(Number(-Look.MaxGearMove, Look.MaxGearMove), x + S(100), y + S(92), S(56), S(24));
        _gearX.ValueChanged += (_, _) => Change(() => _look.GearMove = new Point((int)_gearX.Value, _look.GearMove.Y));
        Second("Down", y + S(92));
        _gearY = Put(Number(-Look.MaxGearMove, Look.MaxGearMove), x + S(244), y + S(92), S(56), S(24));
        _gearY.ValueChanged += (_, _) => Change(() => _look.GearMove = new Point(_look.GearMove.X, (int)_gearY.Value));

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
        if (host.Overlay is { } overlay)
        {
            _making = Page.Shows;
            void Shows(string text, int column, int row, Func<OverlaySetup, bool> get, Action<OverlaySetup, bool> set)
            {
                var box = Put(Check(text), x + column * S(130), S(40) + row * S(24), S(column == 0 ? 128 : 176), S(22));
                box.CheckedChanged += (_, _) => Change(() => overlay.Change(s => set(s, box.Checked)));
                _shows.Add((box, get));
            }
            void Value(string text, int column, int row, Reading reading) => Shows(text, column, row,
                s => (s.Readings & reading) != 0, (s, on) => s.Readings = on ? s.Readings | reading : s.Readings & ~reading);
            Shows("FPS", 0, 0, s => s.Fps, (s, on) => s.Fps = on);
            foreach (var (i, text, reading) in new[]
            {
                (1, "GPU temperature", Reading.GpuTemp), (2, "GPU load", Reading.GpuLoad), (3, "VRAM used", Reading.GpuMemory), (4, "VRAM free", Reading.GpuFree),
                (5, "RAM temperature", Reading.RamTemp), (6, "RAM used", Reading.RamMemory), (7, "RAM free", Reading.RamFree),
                (8, "CPU temperature", Reading.CpuTemp), (9, "CPU load", Reading.CpuLoad),
            })
                Value(text, 0, i, reading);
            Shows("Top temperatures", 0, 10, s => s.Peaks, (s, on) => s.Peaks = on);
            Shows("Status message", 0, 11, s => s.Status, (s, on) => s.Status = on);
            for (int i = 0; i < Extras.All.Length; i++)
                Value(Extras.All[i].Name, 1, i, Extras.All[i].Flag);

            _making = Page.Place;
            y = S(40);
            Caption("Corner", y);
            _corner = Put(Combo(), x + S(100), y, w - S(100), S(24));
            _corner.Items.AddRange(OverlaySetup.Corners.Select(c => (object)c.Name).ToArray());
            _corner.SelectedIndexChanged += (_, _) => Change(() => overlay.Corner = OverlaySetup.Corners[_corner.SelectedIndex].Corner);
            Caption("From the side", y += S(34), "px");
            _offsetX = Put(Number(0, OverlaySetup.MaxOffset), x + S(100), y, S(56), S(24));
            _offsetX.ValueChanged += (_, _) => Change(() => overlay.X = (int)_offsetX.Value);
            Caption("Up or down", y += S(34), "px");
            _offsetY = Put(Number(0, OverlaySetup.MaxOffset), x + S(100), y, S(56), S(24));
            _offsetY.ValueChanged += (_, _) => Change(() => overlay.Y = (int)_offsetY.Value);
            Caption("Arranged as", y += S(34));
            _arrangement = Put(Combo(), x + S(100), y, w - S(100), S(24));
            _arrangement.Items.AddRange(OverlaySetup.Arrangements.Select(a => (object)a.Name).ToArray());
            _arrangement.SelectedIndexChanged += (_, _) => Change(() => overlay.Arrangement = OverlaySetup.Arrangements[_arrangement.SelectedIndex].Way);
            Put(new Label { Text = "Its size is under All text → Font. For boxes of your own, see Window → Frame setup.\n\nThe overlay is on the screen while this window is open, so you can see what you change.", ForeColor = Text2 }, x, y + S(40), w, S(90));
        }
        _making = Page.Extras;
        for (int i = 0; i < Extras.All.Length; i++)
        {
            var extra = Extras.All[i];
            var box = Put(Check(extra.Name), x, S(44) + i * S(26), w, S(22));
            box.CheckedChanged += (_, _) =>
            {
                if (_updating)
                    return;
                host.Extra = box.Checked ? host.Extra | extra.Flag : host.Extra & ~extra.Flag;
                FillIn();
            };
            _extras.Add((box, extra.Flag));
        }
        Put(new Label { Text = "Check the ones to show. Each has its own color, font and graph in the list to the left. The CPU's, 1% low and frame time need MiniMon to run as administrator.", ForeColor = Text2 }, x, S(50) + Extras.All.Length * S(26), w, S(70));
        _making = Page.None;

        y = S(574);
        _profile = Put(Combo(), x, y, S(178), S(24));
        _profile.SelectedIndexChanged += (_, _) => SwitchProfile();
        _saveToProfile = Put(new Button { Text = "Save to profile" }, x + S(184), y - S(1), S(116), S(27));
        _saveToProfile.Click += (_, _) => SaveToProfile();
        y = S(605);
        var saveProfile = Put(new Button { Text = "Save as…" }, x, y - S(1), S(70), S(27));
        saveProfile.Click += (_, _) => SaveProfile();
        _saveTip.SetToolTip(saveProfile, "Saves the look as a new profile, under a name you choose");
        var deleteProfile = Put(new Button { Text = "Delete" }, x + S(77), y - S(1), S(70), S(27));
        deleteProfile.Click += (_, _) => DeleteProfile();

        // The design: two boxes of which one is always checked.
        y = S(636);
        _minimalBox = Put(Check("Minimal"), x, y, S(76), S(22));
        _classicBox = Put(Check("Classic"), x + S(80), y, S(70), S(22));
        var import = Put(new Button { Text = "Import…" }, x + S(154), S(604), S(70), S(27));
        import.Click += (_, _) => ImportProfile();
        var export = Put(new Button { Text = "Export…" }, x + S(230), S(604), S(70), S(27));
        export.Click += (_, _) => ExportProfile();
        foreach (var box in new[] { _minimalBox, _classicBox })
        {
            box.AutoCheck = false;
            box.Click += (_, _) => Change(() => _host.SetDesign(box == _minimalBox));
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
            _host.SetTransparency(host.Overlay is null ? 0 : OverlaySetup.StandardTransparency, 0);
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

        FillProfiles();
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

    private Label Caption(string text, int y, string? unit = null)
    {
        var caption = Put(new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft }, S(248), y, S(84), S(24));
        if (unit is not null)
            Put(new Label { Text = unit, ForeColor = Text2, TextAlign = ContentAlignment.MiddleLeft }, S(248) + S(160), y, S(60), S(24));
        return caption;
    }

    /// <summary>Four numbers for what to add on each side of the background or the frame: left, top, right, bottom.</summary>
    private NumericUpDown[] EdgeNumbers(int y, Action<Edges> set, string note = "Pixels to add on each side; below 0 takes off.")
    {
        int x = S(248);
        _minimalOnly.Add(Put(new Label { Text = note, ForeColor = Text2, TextAlign = ContentAlignment.MiddleLeft }, x, y, S(300), S(20)));
        var numbers = new NumericUpDown[4];
        foreach (var (i, text, column, row) in new[] { (0, "Left", 0, 0), (2, "Right", 1, 0), (1, "Top", 0, 1), (3, "Bottom", 1, 1) })
        {
            int top = y + S(24) + row * S(30);
            _minimalOnly.Add(column == 0 ? Caption(text, top) : Put(new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft }, x + S(174), top, S(66), S(24)));
            numbers[i] = Put(Number(Edges.Min, Edges.Max), x + S(column == 0 ? 100 : 244), top, S(56), S(24));
            numbers[i].ValueChanged += (_, _) => Change(() => set(new Edges((int)numbers[0].Value, (int)numbers[1].Value, (int)numbers[2].Value, (int)numbers[3].Value)));
            _minimalOnly.Add(numbers[i]);
        }
        return numbers;
    }

    private static void FillEdges(NumericUpDown[] numbers, Edges edges) =>
        (numbers[0].Value, numbers[1].Value, numbers[2].Value, numbers[3].Value) = (edges.Left, edges.Top, edges.Right, edges.Bottom);

    /// <summary>The graphs of the chosen values that are shown, as modules.</summary>
    private IEnumerable<ModuleId> ShownGraphs => Enum.GetValues<LookColor>()
        .Where(what => Modules.GraphOf(what) is not null && (_look.Graphs.Readings & GraphLook.ReadingOf(what)) != 0 && _host.IsShown(Enum.Parse<GridItem>(what.ToString())))
        .Select(what => Modules.GraphOf(what)!.Value).Distinct();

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

    private int _lastSelected;

    /// <summary>What's selected; the first of its texts if it's a whole part of the PC.</summary>
    private LookColor Selected => (_list.SelectedItem as Row)?.What ?? (SelectedPart is Part part ? Look.TextsOf(part)[0] : LookColor.GpuTemp);

    private Part? SelectedPart => (_list.SelectedItem as Row)?.Part;

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0)
            return;
        var row = (Row)_list.Items[e.Index];
        var g = e.Graphics;
        bool selected = (e.State & DrawItemState.Selected) != 0 && row.CanSelect;
        using (var back = new SolidBrush(selected ? Color.FromArgb(0x42, 0x42, 0x47) : Field))
            g.FillRectangle(back, e.Bounds);
        const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        var area = Rectangle.FromLTRB(e.Bounds.Left + S(row.IsHeading ? 8 : 20), e.Bounds.Top, e.Bounds.Right - S(60), e.Bounds.Bottom);
        TextRenderer.DrawText(g, row.IsHeading ? row.Heading : row.Name, row.IsHeading ? _bold : _font, area, !row.CanSelect ? Text2 : Text1, flags | TextFormatFlags.Left);
        if (row.What is not LookColor what)
            return;

        var swatch = new Rectangle(e.Bounds.Right - S(50), e.Bounds.Top + S(2), S(34), e.Bounds.Height - S(4));
        if (_look.InEffect(what, _host.Minimal) is Color color)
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
        var part = row.Part; // everything about one part of the PC, as if it were one text
        bool colored = row.What is not null || part is not null;
        bool window = _host.Overlay is null;
        var page = !colored ? row.IsExtras ? Page.Extras : row.Name switch { ShowsRow => Page.Shows, PlaceRow => Page.Place, PicturesRow => Page.Pictures, _ => Page.Font } : what switch
        {
            _ when Look.IsText(what) => Page.Text,
            LookColor.Outline => Page.Outline,
            LookColor.Divider => Page.Dividers,
            LookColor.Background => Page.Background,
            LookColor.Border => Page.Frame,
            LookColor.GridLine => Page.Grid,
            LookColor.GraphCool => Page.Graphs,
            LookColor.Arrow => Page.Arrow,
            LookColor.Gear => Page.Gear,
            LookColor.Low or LookColor.Medium or LookColor.High => Page.Limits,
            _ => Page.None,
        };
        FillDividerPlaces(); // the overlay may have appeared, or other values been chosen, since
        foreach (var (control, on) in _pages)
            control.Visible = on == page && (_host.Minimal || !_minimalOnly.Contains(control)) && (window || !_windowOnly.Contains(control));
        _picker.Visible = _hex.Visible = colored;
        bool reading = Look.IsReading(what) && part is null, text = colored && Look.IsText(what);
        bool grid = colored && what == LookColor.GridLine, name = colored && Look.IsName(what) && part is null;
        bool graphs = colored && what == LookColor.GraphCool;
        _pickingOutline &= text || grid || graphs;
        _pickText.Visible = _pickOutline.Visible = text || grid || graphs;
        _pickText.Text = grid ? "Lines" : graphs ? "Cool" : "Text";
        _pickOutline.Text = grid ? "Fill" : graphs ? "Hot" : "Outline";
        _pickText.BackColor = _pickingOutline ? Field : Accent;
        _pickOutline.BackColor = _pickingOutline ? Accent : Field;
        _showName.Visible = _hardware.Visible = _shortName.Visible = _ownName.Visible = name;
        _release.Visible = text && window && Modules.Of(what) is not null; // a drive's and the motherboard's stay in the window
        bool messages = part == Part.Status, framed = text && (part is null || messages);
        _frameButton.Visible = framed;
        _apart.Visible = part == Part.Network;
        _release.Top = _apart.Visible ? _apart.Bottom : _releaseGraph.Top;
        _releaseInfo.Top = _release.Top + S(4);
        bool named = name || part is Part.Gpu or Part.Ram or Part.Cpu || IsOther(part); // then it's the name that's moved
        _moveX.Visible = _moveY.Visible = named ? !_look.NameOf(what).Hidden : part is not null && !(window && Modules.Of(what) is ModuleId its && _look.IsReleased(its)); // in a window of its own it's dragged
        (_moveX.Caption, _moveY.Caption) = named && !name ? ("Name ↔", "Name ↕") : ("Left / right", "Up / down");
        if (MovedPart is Part moved)
        {
            var move = _look.MoveOf(moved);
            float scale = _host.ScaleOf(moved);
            // Text that's drawn larger can be moved as much further.
            _moveX.Show((int)Math.Round(move.X * scale), (int)Math.Round(ReachX * Math.Max(1, scale)));
            _moveY.Show((int)Math.Round(move.Y * scale), (int)Math.Round(ReachY * Math.Max(1, scale)));
            _apart.Show((int)Math.Round(_look.NetworkApart * scale), (int)Math.Round(ReachX * Math.Max(1, scale)));
        }
        var formats = text && part is null ? ValueFormat.Examples(what) : Array.Empty<string>();
        _formatCaption.Visible = _format.Visible = formats.Length > 0;
        _ownGraphCaption.Visible = _ownGraph.Visible = text && part is null && GraphLook.ReadingOf(what) != Reading.None;
        bool releasable = text && reading && window && Modules.GraphOf(what) is not null;
        _releaseGraph.Visible = _releaseAll.Visible = releasable;
        var picked = colored && _pickingOutline ? SecondColor(what) : what;
        bool ownOutline = text && _pickingOutline;
        var own = part is Part all ? _look.PartTextOf(all) : _look.TextOf(what);
        var shown = ownOutline ? own.OutlineColor ?? _look.OutlineOf(what, _host.Minimal).Color : _look.InEffect(picked, _host.Minimal);
        _updating = true;
        _message.Visible = colored && Look.IsStatus(what) && !messages;
        if (_message.Visible)
            _message.Text = _look.Messages[what - LookColor.StatusOptimal];
        bool word = colored && what == LookColor.StatusWord;
        _statusLabel.Visible = _statusLabelText.Visible = word;
        _statusLabelMove.Visible = _statusLabelX.Visible = _statusLabelY.Visible = word && !window; // an overlay can't be dragged
        var label = _look.StatusLabel;
        (_statusLabel.Checked, _statusLabelX.Value, _statusLabelY.Value) = (label.On, label.X, label.Y);
        _release.Enabled = !word || label.On;
        // What it hasn't of its own is the message's.
        string same = word ? "As the message" : Same;
        foreach (var combo in new[] { _ownFont, _ownBold, _ownOutline })
        {
            if ((string)combo.Items[0]! != same)
                combo.Items[0] = same;
        }
        _statusLabelText.Enabled = _statusLabelX.Enabled = _statusLabelY.Enabled = label.On;
        if (_statusLabelText.Text.Trim() != label.Text || !_statusLabelText.Focused)
            _statusLabelText.Text = label.Text;
        _title.Text = row.IsExtras ? Extras.Title : messages ? "All status messages" : part is not null ? $"All of {row.Heading}" : word ? "Status label" : Look.IsStatus(what) ? $"Status: {row.Name.ToLowerInvariant()}" : row.Heading is "GPU" or "RAM" or "CPU" or "SSD" || IsOther(Look.PartOf(what)) ? $"{row.Heading} {row.Name.ToLowerInvariant().Replace("vram", "VRAM")}" : row.Heading == "All text" && what != LookColor.Divider ? $"Text {row.Name.ToLowerInvariant()}" : row.Name;
        _picker.Color = shown ?? _look.PaletteFor(_host.Minimal).Cool;
        _hex.Text = shown is Color color ? Look.ToHex(color) : "";
        if (text)
        {
            _ownFont.SelectedIndex = own.Font is null ? 0 : Math.Max(0, _ownFont.Items.IndexOf(own.Font));
            _ownBold.SelectedIndex = own.Bold switch { false => 1, true => 2, _ => 0 };
            _ownItalic.Checked = own.Italic ?? (part is null && Look.IsItalic(what));
            _ownSize.Value = own.Size;
            _ownOutline.SelectedIndex = own.OutlineWidth + 1 ?? 0;
            if (!_format.Items.Cast<string>().SequenceEqual(formats))
            {
                _format.Items.Clear();
                _format.Items.AddRange(formats);
            }
            if (formats.Length > 0)
                _format.SelectedIndex = Math.Min(_look.FormatOf(what), formats.Length - 1);
            _release.Text = Modules.Of(what) == ModuleId.Extra ? "Release all extra values" : messages ? "Release the message" : name || part is not null ? $"Release all of {row.Heading}" : reading ? "Release the number" : Look.IsStatus(what) ? "Release the message" : word ? "Release the label" : "Release";
            _release.Checked = Modules.Of(what) is ModuleId module && _look.IsReleased(module);
            // The explanation right after its text.
            _release.Width = S(20) + TextRenderer.MeasureText(_release.Text, _release.Font).Width;
            _releaseInfo.Left = _release.Right + S(2);
            if (_ownGraph.Visible)
                _ownGraph.SelectedIndex = _look.OwnGraphStyle(what) is GraphStyle style ? (int)style + 1 : 0;
            if (releasable)
            {
                _releaseGraph.Checked = _look.IsReleased(Modules.GraphOf(what)!.Value);
                _releaseAll.Text = $"Release all of {row.Heading}";
                _releaseAll.Checked = _look.IsReleased(Modules.Of(Modules.ComponentOf(what))!.Value);
            }
        }
        if (name)
        {
            var n = _look.NameOf(what);
            _showName.Checked = !n.Hidden;
            _hardware.Checked = n.Hardware;
            _hardware.Enabled = !n.Hidden;
            _shortName.Checked = n.Short;
            _shortName.Enabled = _ownName.Enabled = n.Hardware && !n.Hidden;
            if (_ownName.Text.Trim() != n.Own)
                _ownName.Text = n.Own;
            _ownName.PlaceholderText = $"Own name instead of {_host.HardwareName(what, n.Short) ?? row.Heading}";
        }
        _auto.Visible = colored && reading && !ownOutline && _look.AutoColors; // else a note instead, see _hint
        // The frame window shows the frame of what's selected, if that's a text.
        if (_frameWindow is not null)
        {
            if (framed)
                _frameWindow.Show(what, FrameTitle(what), _look.FrameOf(what), FrameColor);
            else
                _frameWindow.Close();
        }
        _releaseInfo.Visible = _release.Visible;
        if (_auto.Visible)
            ShowAuto(what);
        _default.Text = ownOutline ? (word ? "Same as the message" : "Same as all text") : word ? "Same as the message" : "Use default color";
        _default.Visible = colored && (ownOutline ? own.OutlineColor : part is Part whole ? Look.TextsOf(whole).Select(t => _look[t]).FirstOrDefault(c => c is not null) : _look[picked]) is not null && !_auto.Visible;
        _hint.Text = messages ? "For all four messages. What one of them has of its own comes first." : IsOther(Look.PartOf(what)) && !IsAnywhere(what) ? $"{(Drives.Has(what) ? "This drive" : "The motherboard")} isn't shown now. To show it, check it under Hardware pictures."
            : part is not null ? $"For everything about {(part == Part.Network ? "the network" : IsOther(part) ? "this drive" : $"the {row.Heading}")}{(IsOther(part) ? "" : ", also its extra values")}. What a text has of its own comes first."
            : ownOutline ? "The outline of this text only." : reading ? "Automatic colors are off for all values: see All text → Font."
            : what is LookColor.Low or LookColor.Medium or LookColor.High ? "Used by every value that's set to automatic."
            : what == LookColor.Outline ? "Picking a color turns the outline on."
            : what == LookColor.Divider ? "Between the values, when they're all on one line. Choose below where you want one."
            : what == LookColor.Arrow ? "The arrow that opens the process list."
            : what == LookColor.Gear ? "The Settings button, in the Minimal design. Without it, right-click MiniMon for the settings."
            : what == LookColor.StatusWord ? "The same color as the message, until you pick one here."
            : what == LookColor.Border ? "Picking a color turns the outline on." : "";
        _hint.Visible = _hint.Text.Length > 0 && colored && !_message.Visible && !grid && !graphs && !name && !_auto.Visible;
        _updating = false;
        _list.Invalidate();
    }

    // ---- a text's own frame ----------------------------------------------------------------

    private static Color FrameColor => Look.StandardFrame;

    private string FrameTitle(LookColor what) => $"Frame: {_title.Text}";

    /// <summary>Opens the small window with the selected text's frame, beside this one.</summary>
    private void ShowFrame()
    {
        var what = Selected;
        if (_frameWindow is null)
        {
            _frameWindow = new TextFrameForm(_scale) { Icon = Icon, TopMost = TopMost };
            _frameWindow.Changed += (text, frame) => Change(() =>
            {
                foreach (var one in SelectedPart == Part.Status ? Look.TextsOf(Part.Status) : new[] { text })
                    _look.SetFrame(one, frame);
            });
            _frameWindow.FormClosed += (_, _) => _frameWindow = null;
            var screen = Screen.FromControl(this).WorkingArea;
            int left = Right + S(8) + _frameWindow.Width <= screen.Right ? Right + S(8) : Math.Max(screen.Left, Left - S(8) - _frameWindow.Width);
            _frameWindow.StartPosition = FormStartPosition.Manual;
            _frameWindow.Location = new Point(left, Math.Clamp(Top + S(40), screen.Top, Math.Max(screen.Top, screen.Bottom - _frameWindow.Height)));
            _frameWindow.Show(what, FrameTitle(what), _look.FrameOf(what), FrameColor);
            _frameWindow.Show(this);
            return;
        }
        _frameWindow.Show(what, FrameTitle(what), _look.FrameOf(what), FrameColor);
        _frameWindow.Activate();
    }

    /// <summary>Whether a reading is colored by its value (shown while that's on for all of them).</summary>
    private void ShowAuto(LookColor what)
    {
        bool updating = _updating;
        _updating = true;
        _auto.Checked = _look.ColorsByValue(what);
        _updating = updating;
    }

    private void SetSelected(Color? color, bool fromHex = false)
    {
        var what = Selected;
        bool grid = what == LookColor.GridLine;
        if (SelectedPart is Part part)
        {
            if (_pickingOutline)
            {
                var all = _look.PartTextOf(part) with { OutlineColor = color };
                if (color is not null && (all.OutlineWidth ?? _look.OutlineWidth) == 0)
                    all = all with { OutlineWidth = 1 };
                _look.SetPartText(part, all);
            }
            else
            {
                foreach (var text in Look.TextsOf(part))
                    _look[text] = color;
            }
        }
        else if (_pickingOutline && Look.IsText(what))
        {
            var own = _look.TextOf(what) with { OutlineColor = color };
            if (color is not null && _look.OutlineOf(what, _host.Minimal).Width == 0)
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
        _host.ShowLook();
        ShowSaveState();
        if (fromHex)
        {
            _picker.Color = color!.Value;
            if (_auto.Visible)
                ShowAuto(what); // a color of its own: no longer by value
            else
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

    /// <summary>Changes something about the selected text only, or about all texts of the selected part.</summary>
    private void ChangeText(Func<TextLook, TextLook> change) => Change(() =>
    {
        if (SelectedPart is Part part)
            _look.SetPartText(part, change(_look.PartTextOf(part)));
        else
            _look.SetText(Selected, change(_look.TextOf(Selected)));
    });

    private void ChangeName(Func<NameLook, NameLook> change) => Change(() => _look.SetName(Selected, change(_look.NameOf(Selected))));

    /// <summary>The other color of something with two, which the second button at the top picks.</summary>
    private static LookColor SecondColor(LookColor what) => what switch
    {
        LookColor.GridLine => LookColor.GridFill,
        LookColor.GraphCool => LookColor.GraphHot,
        _ => what,
    };

    /// <summary>What the sliders move: what goes with the whole part that's selected, or the name that is.</summary>
    private static bool IsOther(Part? part) => part is >= Part.Drive1 and <= Part.Board;

    /// <summary>Whether anything of that drive's, or the motherboard's, has a box. Else it isn't shown.</summary>
    private bool IsAnywhere(LookColor what) => _look.Grid.On && Enum.GetValues<GridItem>().Any(i => FrameSetup.IsOther(i) && Drives.Has(i) == Drives.Has(what) && (!Drives.Has(i) || Drives.Of(i) == Drives.Of(what)) && _look.Grid.BoxOf(i) is not null);

    private Part? MovedPart => SelectedPart ?? (Look.IsName(Selected) ? Look.MovedWith(Selected) : null);

    private const int ReachX = 300, ReachY = 100; // of the sliders, px

    /// <summary>The sliders count pixels on the screen; a look keeps them for the standard size, so everything stays in place at any size.</summary>
    private float AtStandardSize(int pixels) => pixels / _host.ScaleOf(MovedPart!.Value);

    private const string MoveTip = "Moves only this text. Everything else, also the values that belong to a name, stays where it is.\nOne step is one pixel on the screen: use − and +, or type the number.";

    /// <summary>Graphs that are turned on are seen: if none of the values that are shown was chosen to have one, the usual ones do.</summary>
    private void ShowSomeGraph()
    {
        if (_look.Graphs.Place == GraphPlace.Off || HasGraph(_look.Graphs.Readings))
            return;
        var readings = _look.Graphs.Readings | GraphLook.Default.Readings;
        _look.Graphs = _look.Graphs with { Readings = HasGraph(readings) ? readings : readings | Reading.All };
    }

    /// <summary>Whether any of these values is shown.</summary>
    private bool HasGraph(Reading readings) => Enum.GetValues<LookColor>()
        .Any(what => (readings & GraphLook.ReadingOf(what)) != 0 && Enum.TryParse<GridItem>(what.ToString(), out var item) && _host.IsShown(item));

    /// <summary>A menu of the values that can have a graph. It stays open, to change several in a row.</summary>
    private void ChooseGraphs()
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        foreach (var (reading, text) in new[]
        {
            (Reading.GpuTemp, "GPU temperature"), (Reading.GpuLoad, "GPU load"), (Reading.GpuMemory, "VRAM used"), (Reading.GpuFree, "VRAM free (shows used)"),
            (Reading.RamTemp, "RAM temperature"), (Reading.RamMemory, "RAM used"), (Reading.RamFree, "RAM free (shows used)"),
            (Reading.CpuTemp, "CPU temperature"), (Reading.CpuLoad, "CPU load"), (Reading.Fps, "FPS"),
        }.Concat(Extras.All.Select(e => (e.Flag, e.Name))))
        {
            if (reading is Reading.RamTemp or Reading.CpuTemp or Reading.Fps or Reading.GpuHotSpot)
                menu.Items.Add(new ToolStripSeparator());
            var item = new ToolStripMenuItem(text) { Checked = (_look.Graphs.Readings & reading) != 0 };
            item.Click += (_, _) =>
            {
                Change(() =>
                {
                    _look.Graphs = _look.Graphs with { Readings = _look.Graphs.Readings ^ reading };
                    if ((_look.Graphs.Readings & reading) != 0 && _look.Graphs.Place == GraphPlace.Off)
                        _look.Graphs = _look.Graphs with { Place = GraphPlace.Beside };
                });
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
            _look.Grid.MakeRoomFor(Extras.All.Select(e => e.Box).Where(_host.IsShown));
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
        _boxes = new FrameSetupForm(_look.Grid, _host.IsShown, _host.Overlay is null, _scale) { Icon = Icon, TopMost = TopMost };
        _boxes.Changed += () => Change(() => { });
        _boxes.FormClosed += (_, _) => _boxes = null;
        _boxes.Show(this);
    }

    // ---- profiles --------------------------------------------------------------------------

    private string? SelectedProfile => _profile.SelectedIndex > 0 ? (string)_profile.SelectedItem! : null;

    private void SwitchProfile()
    {
        if (_updating || SelectedProfile is var name && name == _host.Profile)
            return;
        if (name is null) // no longer saved to one; nothing changes
        {
            _host.UseProfile(null);
            ShowSaveState();
            return;
        }
        if (HasChanges)
        {
            string unsaved = _host.Profile is string current ? $"the profile \"{current}\"" : "MiniMon's appearance";
            switch (MessageBox.Show(this, $"Save the changes to {unsaved} first?", "MiniMon", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question))
            {
                case DialogResult.Yes: Save(); break;
                case DialogResult.No: _host.Apply(_saved); break; // a look that isn't a profile yet becomes one, without them
                case DialogResult.Cancel: FillProfiles(); return;
            }
        }
        Use(name);
    }

    /// <summary>Makes MiniMon look like a profile from now on.</summary>
    private void Use(string name)
    {
        string profile;
        try { profile = _host.Profiles.Load(name); }
        catch (IOException) { FillProfiles(); return; } // deleted meanwhile
        _host.SwitchTo(name, profile);
        ProfileChanged();
    }

    /// <summary>Another profile is in use, and nothing in it has been changed.</summary>
    public void ProfileChanged()
    {
        _saved = _host.Capture();
        _hasSaved = false;
        FillProfiles();
        ShowSaveState();
    }

    /// <summary>Saves the look to the profile in use without asking; without one, asks for a new one's name.</summary>
    private void SaveToProfile()
    {
        if (_host.Profile is null)
            SaveProfile();
        else
            Save();
    }

    private void SaveProfile()
    {
        if (NameDialog.Ask(this, SelectedProfile ?? "", _scale) is not string name)
            return;
        if (_host.Profiles.Exists(name) && MessageBox.Show(this, $"Replace the profile \"{name}\"?", "MiniMon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        try
        {
            _host.Profiles.Save(name, _host.CaptureProfile());
            _host.UseProfile(name);
            ProfileChanged();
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
        string name = SelectedProfile ?? "MiniMon";
        using var dialog = new SaveFileDialog { Title = "Export profile", Filter = FileTypes, FileName = name, RestoreDirectory = true };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            bool config = Path.GetExtension(dialog.FileName).Equals(".ini", StringComparison.OrdinalIgnoreCase);
            File.WriteAllText(dialog.FileName, config ? _host.CaptureProfile().ReplaceLineEndings() : Profiles.ToJson(Path.GetFileNameWithoutExtension(dialog.FileName), _host.CaptureProfile()));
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
                string profile = _host.Profiles.FromFile(File.ReadAllText(file));
                string name = Profiles.CleanName(Path.GetFileNameWithoutExtension(file)), free = name;
                for (int n = 2; _host.Profiles.Exists(free); n++)
                    free = $"{name} ({n})";
                _host.Profiles.Save(free, profile);
                last = free;
            }
            catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException)
            {
                Warn($"Couldn't import {Path.GetFileName(file)}: {e.Message}");
            }
        }
        if (last is not null)
            Use(last);
    }

    private void Warn(string message) => MessageBox.Show(this, message, "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private void DeleteProfile()
    {
        if (SelectedProfile is not string name)
            return;
        if (MessageBox.Show(this, $"Delete the profile \"{name}\"?", "MiniMon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        try { _host.Profiles.Delete(name); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* it stays in the list */ }
        if (!_host.Profiles.Exists(name))
            _host.UseProfile(null);
        FillProfiles();
    }

    private void FillProfiles()
    {
        bool before = _updating;
        _updating = true;
        _profile.Items.Clear();
        _profile.Items.Add("No profile");
        _profile.Items.AddRange(_host.Profiles.Names().Cast<object>().ToArray());
        _profile.SelectedIndex = _host.Profile is string used ? Math.Max(0, _profile.Items.IndexOf(used)) : 0;
        _updating = before;
    }

    // ---- saving ----------------------------------------------------------------------------

    private bool HasChanges => _host.Capture() != _saved;

    private void Save()
    {
        _saved = _host.Capture();
        _hasSaved = true;
        _host.Keep(inProfile: true);
        ShowSaveState();
    }

    /// <summary>Back to what was saved last.</summary>
    private void Discard()
    {
        _host.Apply(_saved);
        _host.Keep(inProfile: false); // the settings file may have been written meanwhile, for something else
    }

    /// <summary>The Save button lights up while there's something to save.</summary>
    private void ShowSaveState()
    {
        bool changes = HasChanges;
        _save.BackColor = changes ? Accent : Field;
        _save.Text = !changes && _hasSaved ? "Saved" : "Save";
        _saveToProfile.Text = !changes && _hasSaved && _host.Profile is not null ? "Saved to profile" : "Save to profile";
        _saveTip.SetToolTip(_saveToProfile, _host.Profile is string used ? $"Saves the look to \"{used}\", the profile that's selected" : "No profile is selected: saves the look as a new one");
        _saveTip.SetToolTip(_save, _host.Profile is string profile ? $"Saves to the profile \"{profile}\"" : null);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Closed by the user, or with MiniMon itself; not when Windows shuts down.
        if (e.CloseReason is CloseReason.UserClosing or CloseReason.FormOwnerClosing && !e.Cancel && HasChanges)
        {
            switch (MessageBox.Show(this, $"Save the changes to {(_host.Overlay is null ? "MiniMon's appearance" : "the overlay")}?", "MiniMon", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question))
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
        _host.ShowLook();
        FillIn();
        ShowSaveState();
    }

    /// <summary>The list of what can have a divider before it: what's on the line now.</summary>
    private void FillDividerPlaces()
    {
        bool updating = _updating;
        _updating = true;
        var places = _host.DividerPlaces.DistinctBy(p => p.What).ToList();
        if (!_dividersAt.Items.Cast<DividerPlace>().Select(p => p.What).SequenceEqual(places.Select(p => p.What))) // else it stays where it's scrolled to
        {
            _dividersAt.Items.Clear();
            _dividersAt.Items.AddRange(places.Select(p => (object)new DividerPlace(p.What)).ToArray());
        }
        for (int i = 0; i < places.Count; i++)
            _dividersAt.SetItemChecked(i, places[i].Divided);
        _dividersAt.Enabled = _look.Divider.Style != DividerStyle.None;
        _updating = updating;
    }

    /// <summary>A slider being dragged: nothing else here depends on it, so the rest isn't filled in again on every step.</summary>
    private void Slide(Action change)
    {
        change();
        _host.ShowLook();
        ShowSaveState();
    }

    /// <summary>Shows the look in all the controls (also after the design was switched).</summary>
    /// <summary>The look was changed from outside, such as a module's frame: shown, and to be saved with the rest.</summary>
    public void LookChanged()
    {
        FillIn();
        ShowSaveState();
    }

    public void FillIn()
    {
        _updating = true;
        foreach (var (box, flag) in _extras)
            box.Checked = (_host.Extra & flag) != 0;
        _fontName.SelectedItem = _look.Text.Font;
        _textSize.Value = _look.TextSize;
        _spacing.Value = _look.Spacing;
        _boldText.Checked = _look.Text.Bold;
        _shadow.Checked = _look.Shadow;
        _arrow.SelectedIndex = (int)_look.Arrow.Type;
        _arrowWidth.Value = _look.Arrow.Width;
        _arrowHeight.Value = _look.Arrow.Height;
        _gear.SelectedIndex = _look.Gear.Type == GearType.None ? 0 : (int)_look.Gear.Type + 1;
        _gearSize.Value = _look.Gear.Size;
        (_gearX.Value, _gearY.Value) = (_look.GearMove.X, _look.GearMove.Y);
        _gearSize.Enabled = _gearX.Enabled = _gearY.Enabled = _look.Gear.Type != GearType.None;
        _autoColors.Checked = _look.AutoColors;
        _adaptive.Checked = _look.Adaptive;
        _outline.Value = _look.OutlineWidth;
        _border.Value = _look.BorderWidth;
        _rounded.Checked = _look.Rounded;
        var divider = _look.Divider;
        _divider.SelectedIndex = Array.FindIndex(DividerLook.Styles, s => s.Style == divider.Style);
        _dividerWidth.Value = divider.Width;
        _dividerFollows.Checked = divider.Height == 0;
        if (divider.Height > 0)
            _dividerHeight.Value = divider.Height;
        _dividerWidth.Enabled = _dividerFollows.Enabled = divider.Style != DividerStyle.None;
        _dividerHeight.Enabled = _dividerFollows.Enabled && divider.Height > 0;
        FillDividerPlaces();
        var grid = _look.Grid;
        _gridSetup.SelectedIndex = !grid.On ? 0 : grid.Preset is >= 0 and var preset ? preset + 1 : FrameSetup.Presets.Length + 1;
        _gridLine.Value = grid.Line;
        _gridCorner.Value = grid.Corner;
        _gridPadding.Value = grid.Padding;
        _gridGap.Value = grid.Gap;
        _gridFill.Value = grid.Fill;
        _gridAlign.SelectedIndex = (int)grid.Align;
        _editBoxes.Enabled = grid.On;
        foreach (var (box, picture) in _pictures)
            box.Checked = grid.On && grid.BoxOf(picture) is not null;
        var pictures = _look.Pictures;
        (_pictureSize.Value, _pictureStrength.Value) = (pictures.Size, pictures.Strength);
        _pictureColor.SelectedIndex = (int)pictures.Color;
        (_pictureFill.Checked, _pictureReleased.Checked) = (pictures.Fill, pictures.Released);
        _pictureFlow.Checked = grid.Flow;
        _boardLive.Checked = _look.Board.Live && grid.On && grid.BoxOf(GridItem.BoardPicture) is not null;
        _pictureFlow.Enabled = grid.On && _pictures.Count(p => p.Box.Checked) > 1;
        _pictureStrength.Enabled = pictures.Color != PictureColor.None;
        var graphs = _look.Graphs;
        _graphs.SelectedIndex = Array.FindIndex(GraphLook.Places, p => p.Place == graphs.Place);
        _graphReadings.Text = graphs.Place == GraphPlace.Off || HasGraph(graphs.Readings) ? "Choose readings…" : "None chosen: choose readings…";
        _graphHeight.Value = graphs.Height;
        _graphNames.Checked = graphs.Names;
        _releaseGraphs.Checked = ShownGraphs.Any() && ShownGraphs.All(_look.IsReleased);
        FillEdges(_backgroundEdges, _look.BackgroundEdges);
        FillEdges(_frameEdges, _look.FrameEdges);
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
        (_backgroundSlider.Value, _textSlider.Value) = _host.Transparency;
        if (_host.Overlay is { } overlay)
        {
            foreach (var (box, get) in _shows)
                box.Checked = get(overlay);
            _corner!.SelectedIndex = Math.Max(0, Array.FindIndex(OverlaySetup.Corners, c => c.Corner == overlay.Corner));
            (_offsetX!.Value, _offsetY!.Value) = (overlay.X, overlay.Y);
            _arrangement!.SelectedIndex = Math.Max(0, Array.FindIndex(OverlaySetup.Arrangements, a => a.Way == overlay.Arrangement));
            _arrangement.Enabled = !_look.Grid.On;
        }
        _minimalBox.Checked = _host.Minimal;
        _classicBox.Checked = !_host.Minimal;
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
            _saveTip.Dispose();
        }
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr window, string app, string? idList);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
