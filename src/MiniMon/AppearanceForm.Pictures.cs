namespace MiniMon;

/// <summary>What's about the pictures of the hardware: which are shown, how each looks, and how it's turned in 3D.</summary>
internal sealed partial class AppearanceForm
{
    private const string PicturesHeading = "Hardware pictures", PicturesRow = "Which ones", ImageRow = "HW image", ModelRow = "3D model";

    // Which ones.
    private readonly List<(CheckBox Box, GridItem Picture)> _pictures = new();
    private CheckBox _pictureFlow = null!, _boardLive = null!;

    // How one of them looks, or all.
    private readonly Button[] _pickFor = new Button[3];
    private int _pickingFor; // as those: the picture, its outline, its glow
    private readonly CheckBox[] _outlineByLoad = new CheckBox[2], _glowByLoad = new CheckBox[2]; // on both pages
    private CheckBox _showImage = null!, _pictureFill = null!, _pictureReleased = null!, _spinByLoad = null!, _modelFill = null!;
    private NumericUpDown _pictureSize = null!, _pictureStrength = null!, _pictureOutline = null!, _pictureGlow = null!, _glowStrength = null!;
    private ComboBox _pictureColor = null!, _pictureShape = null!, _modelColor = null!;
    private Label _forAll = null!, _imageNote = null!, _modelNote = null!;
    private Button _sameImage = null!, _sameModel = null!, _randomize = null!, _straighten = null!, _pickModelColor = null!;
    private ModelView _model = null!;
    private PercentSlider _turn = null!, _tilt = null!, _roll = null!, _speed = null!;

    private Row? ImageRowSelected => _list.SelectedItem is Row { IsImage: true } row ? row : null;

    private PictureLook SelectedLook => ImageRowSelected?.Picture is PicturePart part ? _look.PictureOf(part) : _look.Pictures;

    private void ChangePicture(Func<PictureLook, PictureLook> change)
    {
        if (ImageRowSelected?.Picture is PicturePart part)
            _look.SetPicture(part, change(_look.PictureOf(part)));
        else
            _look.ChangePictures(change);
    }

    /// <summary>Whether a part's module is released: then that's where its picture would be.</summary>
    private bool IsApart(PicturePart part) => Modules.With(part) is ModuleId module && _look.IsReleased(module);

    private bool ShowsImage(PicturePart part) => IsApart(part) ? _look.PictureOf(part).Released : _look.Grid.On && _look.Grid.BoxOf(PictureSet.ItemOf(part)) is not null;

    /// <summary>In the window, and in its module once that's released.</summary>
    private void ShowImage(PicturePart part, bool on)
    {
        if (!IsApart(part) || _look.Grid.On)
        {
            _look.Grid.SetPicture(PictureSet.ItemOf(part), on);
            _look.Grid.MakeRoomFor(Extras.All.Select(e => e.Box).Where(_host.IsShown)); // it may be a new setup
        }
        if (Modules.With(part) is not null && (on || IsApart(part)))
            _look.SetPicture(part, _look.PictureOf(part) with { Released = on });
    }

    private static PicturePart? PictureOf(Part? part) => part switch
    {
        Part.Gpu => PicturePart.Gpu, Part.Ram => PicturePart.Ram, Part.Cpu => PicturePart.Cpu, Part.Board => PicturePart.Board,
        >= Part.Drive1 and < Part.Board => PicturePart.Drive1 + (part.Value - Part.Drive1), _ => null,
    };

    // ---- making the pages ------------------------------------------------------------------

    private void MakePicturePages(int x, int w)
    {
        void Second(string text, int row) => Put(new Label { Text = text, TextAlign = ContentAlignment.MiddleLeft }, x + S(174), row, S(68), S(24));

        _making = Page.Pictures;
        int y = S(40);
        Put(new Label { Text = "Pictures of your hardware. How they look is under HW image: for all of them right below, and for each one under its part of the PC.", ForeColor = Text2 }, x, y, w, S(50));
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
        _pictureFlow = Put(Check("Rearrange them when I resize the window"), x, y += S(36), w, S(22));
        _pictureFlow.CheckedChanged += (_, _) => Change(() => _look.Grid.Flow = _pictureFlow.Checked);
        _saveTip.SetToolTip(_pictureFlow, "As many side by side as gives the largest pictures and text: all on one line in a wide window,\nbelow each other in a narrow one. In a small one, the names go first, then all but the main value of each part.\nUnchecked, they stay where Frame setup has them.");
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
        arrange.Click += (_, _) => _host.ArrangeBoard();
        _boardLive.CheckedChanged += (_, _) => arrange.Enabled = _boardLive.Checked;
        arrange.Enabled = false;
        _saveTip.SetToolTip(arrange, "Move each part to where it sits on your motherboard,\nchoose what's shown on it, and name your fans.");
        choose.Click += (_, _) => _host.ChoosePictures();
        _saveTip.SetToolTip(choose, ChooseTip);
        Put(new Label { Text = "Low, medium and high have the colors and limits under Automatic colors. To move a picture to another box, use Frame setup → Edit boxes.", ForeColor = Text2 }, x, y + S(38), w, S(54));

        _making = Page.Image;
        foreach (var (i, text, left, wide) in new[] { (0, "Image", 128, 54), (1, "Outline", 184, 62), (2, "Glow", 248, 52) })
        {
            _pickFor[i] = Put(new Button { Text = text }, x + S(left), S(8), S(wide), S(25));
            _pickFor[i].Click += (_, _) =>
            {
                _pickingFor = i;
                ShowSelected();
            };
        }
        y = S(300);
        _showImage = Put(Check("Show HW image"), x, y, w, S(22));
        _showImage.CheckedChanged += (_, _) => Change(() => ShowImage(ImageRowSelected!.Picture!.Value, _showImage.Checked));
        _forAll = Put(new Label { Text = "For all of them. Which are shown: see Which ones.", ForeColor = Text2, TextAlign = ContentAlignment.MiddleLeft }, x, y, w, S(22));
        Caption("Size", y += S(27), "%");
        _pictureSize = Put(Number(PictureLook.MinSize, PictureLook.MaxSize), x + S(100), y, S(56), S(24));
        _pictureSize.Increment = 10;
        _pictureSize.ValueChanged += (_, _) => Change(() => ChangePicture(p => p with { Size = (int)_pictureSize.Value }));
        Caption("Coloring", y += S(29));
        // It's on both pages: what's in 3D gets its color in the same way.
        ComboBox Coloring(int wide)
        {
            var coloring = Put(Combo(), x + S(100), y, wide, S(24));
            coloring.Items.AddRange(new object[] { "Automatic: by temperature", "Automatic: by load", "None: as they are", "Static: one color" }); // as PictureColor
            coloring.SelectedIndexChanged += (_, _) => Change(() => ChangePicture(p => p with { Color = (PictureColor)coloring.SelectedIndex, Tint = p.Tint ?? (coloring.SelectedIndex == (int)PictureColor.Fixed ? _look.PaletteFor(_host.Minimal).Cool : null) }));
            return coloring;
        }
        CheckBox Filling(string text, int left)
        {
            var filling = Put(Check(text), x + left, y + S(1), w - left, S(22));
            filling.CheckedChanged += (_, _) => Change(() => ChangePicture(p => p.Shape == PictureShape.Flat || IsLiveBoard ? p with { Fill = filling.Checked } : p with { FillModel = filling.Checked }));
            return filling;
        }
        // One that's off is turned on by that, as by a color.
        void AroundByLoad(int page)
        {
            var (outline, glow) = (Put(Check("Outline color by load"), x, y, S(150), S(22)), Put(Check("Glow color by load"), x + S(154), y, w - S(154), S(22)));
            outline.CheckedChanged += (_, _) => Change(() => ChangePicture(p => p with { OutlineByLoad = outline.Checked, Outline = outline.Checked && p.Outline == 0 ? 2 : p.Outline }));
            glow.CheckedChanged += (_, _) => Change(() => ChangePicture(p => p with { GlowByLoad = glow.Checked, Glow = glow.Checked && p.Glow == 0 ? 14 : p.Glow }));
            const string tip = "Low, medium and high as under Automatic colors, by the load of the part;\nmemory by how much is in use, a drive by its activity, the motherboard by the processor or graphics card.\nUnchecked, it has the color of the picture, or the one you've picked for it.";
            _saveTip.SetToolTip(outline, tip);
            _saveTip.SetToolTip(glow, tip);
            (_outlineByLoad[page], _glowByLoad[page]) = (outline, glow);
        }
        _pictureColor = Coloring(w - S(100));
        Caption("Strength, %", y += S(29));
        _pictureStrength = Put(Number(PictureLook.MinStrength, 100), x + S(100), y, S(56), S(24));
        _pictureStrength.Increment = 5;
        _pictureStrength.ValueChanged += (_, _) => Change(() => ChangePicture(p => p with { Strength = (int)_pictureStrength.Value }));
        _pictureFill = Filling("Only up to the load", S(168));
        _saveTip.SetToolTip(_pictureFill, "In color only up to the load, like a gauge, and gray above it");
        Caption("Outline", y += S(29), "px");
        _pictureOutline = Put(Number(0, PictureLook.MaxOutline), x + S(100), y, S(56), S(24));
        _pictureOutline.ValueChanged += (_, _) => Change(() => ChangePicture(p => p with { Outline = (int)_pictureOutline.Value }));
        Caption("Glow", y += S(29));
        _pictureGlow = Put(Number(0, PictureLook.MaxGlow), x + S(100), y, S(56), S(24));
        _pictureGlow.Increment = 2;
        _pictureGlow.ValueChanged += (_, _) => Change(() => ChangePicture(p => p with { Glow = (int)_pictureGlow.Value }));
        _saveTip.SetToolTip(_pictureGlow, "How far it shines, in pixels; 0 for no glow. With an outline, it begins outside that.");
        Second("Strength, %", y);
        _glowStrength = Put(Number(1, 100), x + S(244), y, S(56), S(24));
        _glowStrength.Increment = 5;
        _glowStrength.ValueChanged += (_, _) => Change(() => ChangePicture(p => p with { GlowStrength = (int)_glowStrength.Value }));
        y += S(27);
        AroundByLoad(0);
        _pictureReleased = Put(Check("Goes along when it's released"), x, y += S(27), w, S(22));
        _pictureReleased.CheckedChanged += (_, _) => Change(() => ChangePicture(p => p with { Released = _pictureReleased.Checked }));
        _saveTip.SetToolTip(_pictureReleased, "A part that's released into a window of its own has its picture there.");
        var pick = Put(new Button { Text = "Choose the picture…" }, x, y += S(27), S(146), S(27));
        pick.Click += (_, _) => _host.ChoosePictures();
        _saveTip.SetToolTip(pick, ChooseTip);
        _sameImage = Put(new Button { Text = "Same as all pictures" }, x + S(154), y, S(146), S(27));
        _sameImage.Click += (_, _) => Change(BeSame);
        _imageNote = Put(new Label { ForeColor = Text2 }, x, y + S(31), w, S(18));

        _making = Page.Model;
        y = S(38);
        _model = Put(new ModelView((g, area) => _host.PaintPicture(g, area, PreviewedPart)) { BackColor = Back }, x, y, w, S(206));
        _model.Turned += TurnByMouse;
        Caption("Shown as", y += S(212));
        _pictureShape = Put(Combo(), x + S(100), y, w - S(100), S(24));
        _pictureShape.Items.AddRange(new object[] { "Flat picture", "3D model", "The picture in 3D" }); // as PictureShape
        _pictureShape.SelectedIndexChanged += (_, _) => Change(() => ChangePicture(p => p with { Shape = (PictureShape)_pictureShape.SelectedIndex }));
        _saveTip.SetToolTip(_pictureShape, "3D model: made by MiniMon from what it knows of your hardware.\nThe picture in 3D: the photo you've chosen, as thick as the real thing.");
        Caption("Coloring", y += S(29));
        _modelColor = Coloring(w - S(100));
        _pickModelColor = Put(new Button { Text = "Color…" }, x + w - S(66), y - S(1), S(66), S(26));
        _pickModelColor.Click += (_, _) =>
        {
            _pickingFor = 0;
            _list.SelectedIndex--; // HW image, right above this one, has the color picker
        };
        _saveTip.SetToolTip(_pickModelColor, "Pick the color: that's under HW image.");
        y += S(27);
        _modelFill = Filling("In color only up to the load, like a gauge", 0);
        y += S(24);
        AroundByLoad(1);
        PercentSlider Slider(string caption, int reach, int? standard, string unit, string tip, Func<PictureLook, int, PictureLook> change)
        {
            var slider = Put(new PercentSlider(_scale, _font, caption, reach) { BackColor = Back, Reach = reach, Standard = standard, Unit = unit, Precise = true }, x - S(8), y, w + S(8), S(28));
            slider.Changed += value =>
            {
                Slide(() => ChangePicture(p => change(p, value)));
                ShowModel();
            };
            _saveTip.SetToolTip(slider, tip);
            y += S(28);
            return slider;
        }
        y += S(23);
        _turn = Slider("Turn", 180, 0, "°", "To the left or right, about its own upright axis. You can also drag the model.", (p, v) => p with { Turn = v });
        _tilt = Slider("Tilt", 90, 0, "°", "Seen from above or below.", (p, v) => p with { Tilt = v });
        _roll = Slider("Roll", 180, 0, "°", "To its side.", (p, v) => p with { Roll = v });
        _speed = Slider("Spin, rpm", PictureLook.MaxSpeed, null, "", "How fast it spins, in turns a minute; 0 for not at all, below 0 the other way around.\nWith Randomize it's how fast it is on the whole. With Faster with load, it's the speed at 100%.", (p, v) => p.ByLoad ? p with { LoadSpeed = v } : p with { Speed = v });
        _spinByLoad = Put(Check("Faster with load"), x, y += S(3), w, S(22));
        _spinByLoad.CheckedChanged += (_, _) => Change(() => ChangePicture(p => p with { ByLoad = _spinByLoad.Checked }));
        _randomize = Put(new Button { Text = "Randomize" }, x, y += S(29), S(96), S(27));
        _randomize.Click += (_, _) => Change(() => ChangePicture(p => p with { Random = !p.Random }));
        _saveTip.SetToolTip(_randomize, "It spins in any direction and at any speed, and changes both at random times.\nClick again to stop that.");
        _straighten = Put(new Button { Text = "Reset" }, x + S(102), y, S(60), S(27));
        _straighten.Click += (_, _) => Change(() => ChangePicture(p => p with { Turn = PictureLook.Default.Turn, Tilt = PictureLook.Default.Tilt, Roll = 0, Speed = PictureLook.Default.Speed, Random = false, ByLoad = false, LoadSpeed = PictureLook.Default.LoadSpeed }));
        _saveTip.SetToolTip(_straighten, "Back to how it was turned and spun to begin with");
        _sameModel = Put(new Button { Text = "Same as all pictures" }, x + S(168), y, S(132), S(27));
        _sameModel.Click += (_, _) => Change(BeSame);
        _modelNote = Put(new Label { ForeColor = Text2 }, x, y + S(32), w, S(34));
        _making = Page.None;
        Disposed += (_, _) => _host.Previewed = null;
    }

    private const string ChooseTip = "MiniMon gets photos of your hardware from the internet.\nPick others, use your own, or turn that off.";

    private void BeSame()
    {
        if (ImageRowSelected?.Picture is PicturePart part)
            _look.SetPicture(part, null);
    }

    // ---- showing what's selected -----------------------------------------------------------

    private void ShowImagePage(Row row)
    {
        var look = SelectedLook;
        var part = row.Picture;
        bool own = part is PicturePart its && _look.HasOwnPicture(its);
        string of = part is null ? "All" : row.Heading;
        _title.Text = $"{of} {(part is null ? "pictures" : "image")}{(row.Name == ModelRow ? " in 3D" : "")}";
        _title.Width = S(row.Name == ModelRow ? 300 : 124);
        _sameImage.Visible &= part is not null; // on its own page only
        _sameModel.Visible &= part is not null;
        _sameImage.Enabled = _sameModel.Enabled = own;

        // The color of what's picked.
        for (int i = 0; i < _pickFor.Length; i++)
            _pickFor[i].BackColor = i == _pickingFor ? Accent : Field;
        var picked = _pickingFor switch { 0 => look.Color == PictureColor.Fixed ? look.Tint : null, 1 => look.OutlineByLoad ? null : look.OutlineColor, _ => look.GlowByLoad ? null : look.GlowColor };
        if (row.Name == ImageRow)
        {
            _picker.Color = picked ?? _look.PaletteFor(_host.Minimal).Cool;
            _hex.Text = picked is Color color ? Look.ToHex(color) : "";
            _default.Text = "Use automatic color";
            _default.Visible = picked is not null;
        }
        _showImage.Visible &= part is not null;
        _forAll.Visible &= part is null;
        if (part is PicturePart one)
            _showImage.Checked = ShowsImage(one);
        bool live = IsLiveBoard, solid = look.Shape != PictureShape.Flat && !live;
        (_pictureSize.Value, _pictureStrength.Value) = (look.Size, look.Strength);
        _pictureFill.Checked = _modelFill.Checked = solid ? look.FillModel : look.Fill;
        _pictureFill.Enabled = _modelFill.Enabled = look.Color != PictureColor.None;
        _pictureColor.SelectedIndex = _modelColor.SelectedIndex = (int)look.Color;
        _modelColor.Width = look.Color == PictureColor.Fixed ? _pickModelColor.Left - _modelColor.Left - S(6) : _pictureColor.Width;
        _pickModelColor.Visible &= look.Color == PictureColor.Fixed;
        _pictureStrength.Enabled = look.Color != PictureColor.None;
        (_pictureOutline.Value, _pictureGlow.Value, _glowStrength.Value) = (look.Outline, look.Glow, look.GlowStrength);
        _glowStrength.Enabled = look.Glow > 0;
        foreach (var box in _outlineByLoad)
            (box.Checked, box.Enabled) = (look.OutlineByLoad, !live);
        foreach (var box in _glowByLoad)
            (box.Checked, box.Enabled) = (look.GlowByLoad, !live);
        _pictureReleased.Checked = look.Released;
        _pictureReleased.Visible &= part is null || Modules.With(part.Value) is not null;
        _pictureReleased.Text = part is null ? "Go along with released GPU, RAM and CPU" : "Goes along when it's released";
        _imageNote.Text = live ? "Live, it only takes the size and coloring."
            : part is null ? "A change here is made to all of them." : own ? "It has a look of its own." : "As all pictures, until you change something.";

        _pictureShape.SelectedIndex = (int)look.Shape;
        (_turn.Value, _tilt.Value, _roll.Value, _speed.Value) = (look.Turn, look.Tilt, look.Roll, look.TopSpeed);
        _speed.Caption = look.ByLoad ? "Max rpm" : "Spin, rpm";
        _spinByLoad.Checked = look.ByLoad;
        _spinByLoad.Text = part switch
        {
            null => "Faster with load, each by its own",
            PicturePart.Gpu => "Faster with GPU load",
            PicturePart.Cpu => "Faster with CPU load",
            PicturePart.Ram => "Faster the more memory is in use",
            PicturePart.Board => "Faster with CPU or GPU load",
            _ => "Faster with the drive's activity",
        };
        foreach (var control in new Control[] { _turn, _tilt, _roll, _speed, _spinByLoad, _randomize, _straighten })
            control.Enabled = solid;
        _randomize.BackColor = look.Random && solid ? Accent : Field;
        _randomize.Text = look.Random ? "Randomize: on" : "Randomize";
        _modelNote.Text = live ? "The live motherboard is always flat."
            : !solid ? "Choose 3D model, or The picture in 3D, to turn it and to let it spin."
            : !_host.Animated ? "Animation effects are off in Windows, so it stands still. Drag it to turn it."
            : look.ByLoad ? look.Random ? "Random directions, slow when it's idle and fastest at 100%. Drag it to push it around." : "Slow when it's idle, and at the max at 100%. Drag it to turn it."
            : look.Random ? "Random directions and speeds, changing at random times. Drag it to push it around." : "Drag it to turn it. A window that's covered or minimized doesn't use anything for it.";
        _model.CanTurn = solid;
        ShowModel();
    }

    /// <summary>The motherboard is selected, and it's the live one: that draws itself, flat.</summary>
    private bool IsLiveBoard => ImageRowSelected?.Picture == PicturePart.Board && _look.Board.Live;

    /// <summary>For all of them it's the graphics card's.</summary>
    private PicturePart PreviewedPart => ImageRowSelected?.Picture ?? PicturePart.Gpu;

    private void ShowModel() => _model.Invalidate();

    /// <summary>It has turned a little.</summary>
    public void ModelMoved()
    {
        if (_model.Visible)
            _model.Invalidate();
    }

    private double _turnedRight, _turnedDown; // what's less than a degree is kept for the next time

    private void TurnByMouse(double right, double down)
    {
        var look = SelectedLook;
        if (look.Random && _host.Animated)
        {
            _host.TurnModel(PreviewedPart, right, down);
            ShowModel();
            return;
        }
        (_turnedRight, _turnedDown) = (_turnedRight + right, _turnedDown + down);
        var (x, y) = ((int)_turnedRight, (int)_turnedDown);
        if (x == 0 && y == 0)
            return;
        (_turnedRight, _turnedDown) = (_turnedRight - x, _turnedDown - y);
        static int Around(int degrees) => degrees > 180 ? degrees - 360 : degrees < -180 ? degrees + 360 : degrees;
        Slide(() => ChangePicture(p => p with { Turn = Around(p.Turn + x), Tilt = Math.Clamp(p.Tilt + y, -90, 90) }));
        look = SelectedLook;
        (_turn.Value, _tilt.Value) = (look.Turn, look.Tilt);
        ShowModel();
    }

    /// <summary>The picker's color: for the picture itself, its outline or its glow. Null for an automatic one.</summary>
    private void SetPictureColor(Color? color, bool fromHex)
    {
        ChangePicture(p => _pickingFor switch
        {
            0 => p with { Tint = color, Color = color is not null ? PictureColor.Fixed : PictureColor.Temperature },
            // A color for something that's off turns it on.
            1 => p with { OutlineByLoad = p.OutlineByLoad && color is null, OutlineColor = color, Outline = color is not null && p.Outline == 0 ? 2 : p.Outline },
            _ => p with { GlowByLoad = p.GlowByLoad && color is null, GlowColor = color, Glow = color is not null && p.Glow == 0 ? 14 : p.Glow },
        });
        _host.ShowLook();
        ShowSaveState();
        if (!fromHex)
        {
            FillIn();
            return;
        }
        _picker.Color = color!.Value;
        bool updating = _updating;
        _updating = true; // what's being typed stays as it is
        string typed = _hex.Text;
        int at = _hex.SelectionStart;
        ShowImagePage(ImageRowSelected!);
        (_hex.Text, _hex.SelectionStart) = (typed, at);
        _updating = updating;
    }

    /// <summary>Shows a model, and can be dragged to turn it.</summary>
    private sealed class ModelView : Control
    {
        private readonly Action<Graphics, Rectangle> _paint;
        private Point? _from;
        private bool _canTurn;

        /// <summary>In degrees, to the right and down.</summary>
        public event Action<double, double>? Turned;

        public ModelView(Action<Graphics, Rectangle> paint)
        {
            _paint = paint;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
        }

        public bool CanTurn
        {
            set => Cursor = (_canTurn = value) ? Cursors.SizeAll : Cursors.Default;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            _paint(e.Graphics, ClientRectangle);
            using var edge = new Pen(Line);
            e.Graphics.DrawRectangle(edge, 0, 0, Width - 1, Height - 1);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left && _canTurn)
                _from = e.Location;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_from is not Point from || e.Location == from)
                return;
            _from = e.Location;
            double degree = 180.0 / Math.Max(1, Width); // half a turn from one side to the other
            Turned?.Invoke((e.X - from.X) * degree, (e.Y - from.Y) * degree);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            _from = null;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
                _from = null;
        }
    }
}
