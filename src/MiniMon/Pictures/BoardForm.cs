using System.Drawing.Drawing2D;

namespace MiniMon;

/// <summary>
/// Motherboard settings: where each part sits on the motherboard's picture, what's on it at all, and what the fans are called. MiniMon can't
/// see that in a photo, so it starts with where things usually are. What's changed here is seen in MiniMon at once.
/// </summary>
internal sealed class BoardForm : DarkForm
{
    private const int Edge = 14, Side = 232, Below = 34;

    private readonly MainForm _main;
    private readonly Stage _stage;
    private readonly Panel _side;
    private readonly Font _bold;
    private readonly float _dpi;
    private string _filledFor = "";
    private bool _filling;
    private static readonly string[] Pages = ["Parts", "Look", "Text", "Pictures"];
    private int _page;
    private int _seeThrough = 20; // how see-through the window's background was when it last had one
    private BoardSpot? _text; // whose text is being set: none is all of them
    private PicturePart? _picture; // and whose picture

    public BoardForm(MainForm main, float scale) : base("MiniMon motherboard settings", 100, 100, scale)
    {
        (_main, _dpi) = (main, scale);
        _bold = new Font(Font, FontStyle.Bold);
        // As large as it goes on the screen, within reason.
        var view = Stage.ViewOf(main.PlanOfBoard(main.LiveBoard));
        var room = Screen.FromControl(main).WorkingArea;
        float high = Math.Min(660, room.Height / scale - Below - 2 * Edge - 60), wide = Math.Min(800, room.Width / scale - Side - 3 * Edge - 30);
        float zoom = Math.Min(high / view.Height, wide / view.Width);
        int width = (int)(view.Width * zoom), height = (int)(view.Height * zoom);
        ClientSize = new Size(S(width + Side + 3 * Edge), S(height + Below + 2 * Edge));
        _stage = Put(new Stage(main, scale) { AccessibleName = "The motherboard and what's on it" }, Edge, Edge, width, height);
        Say("Drag each part to where it sits on your board, and a corner to make it larger or smaller. The arrow keys move it, too.", Edge, Edge + height + 8, width, 34, dim: true);
        _side = Put(new Panel { AutoScroll = true }, width + 2 * Edge, Edge, Side + Edge, height + Below);
        _side.HandleCreated += (_, _) => DarkScrollBars(_side);
        Fill();
    }

    /// <summary>There are new readings, or something else on it has changed.</summary>
    public void Renew()
    {
        Fill();
        _stage.Invalidate();
    }

    /// <summary>What's beside it: made again when there's something else to choose from, or another page of it is asked for.</summary>
    private void Fill(bool again = false)
    {
        var (spots, fans, look) = (_main.BoardSpots, _main.Fans, _main.LiveBoard);
        string now = $"{_page} {_text} {_picture} {string.Join(' ', spots)} {string.Join(';', fans)} {_main.LacksSensors} {_main.BoardStands}";
        if (now == _filledFor && !again)
            return;
        _filledFor = now;
        _filling = true;
        _side.SuspendLayout();
        foreach (var old in _side.Controls.Cast<Control>().ToList())
            old.Dispose();
        _to = _side;
        int y = 0;
        void Heading(string text) => Say(text, 0, y, Side - 20, 22).Font = _bold; // room for a scroll bar

        // One page at a time: all of it is more than there's room for.
        int left = 0;
        for (int i = 0; i < Pages.Length; i++)
        {
            var (page, wide) = (i, i == Pages.Length - 1 ? 62 : 46);
            var tab = Press(Pages[i], left, 0, wide, () => Turn(page));
            if (i == _page)
                (tab.BackColor, tab.ForeColor) = (Color.FromArgb(0x1F, 0x5F, 0xC4), Color.White);
            tab.AccessibleName = i == _page ? $"{Pages[i]}, shown" : Pages[i];
            left += wide + 4;
        }
        y = 38;

        // A number with what it counts after it.
        NumericUpDown Count(string what, int min, int max, int step, int value, string unit, Action<int> set, int at = 84)
        {
            Say(what, 0, y, at - 2, 24);
            var number = Number(min, max, at, y);
            (number.Increment, number.Value, number.AccessibleName) = (step, Math.Clamp(value, min, max), what);
            number.ValueChanged += (_, _) => { if (!_filling) set((int)number.Value); };
            if (unit.Length > 0)
                Say(unit, at + 56, y, Side - at - 58, 24, dim: true);
            return number;
        }
        // A color to click on, to pick another. Without one of its own it's in the color it has then, and says so.
        Button Swatch(int x, string what, Color? own, Color shown, Action<Color?> set)
        {
            Button? button = null;
            void Show(Color? color)
            {
                var its = color ?? shown;
                (button!.BackColor, button.ForeColor, button.Text) = (Color.FromArgb(its.R, its.G, its.B), Look.IsLight(its) ? Color.Black : Color.White, color is null ? "auto" : "");
            }
            button = Press("", x, y - 1, 48, () =>
            {
                using var pick = new ColorForm(what, button!.BackColor, _dpi, color =>
                {
                    set(color);
                    Show(color);
                    _stage.Invalidate();
                }) { Icon = Icon, TopMost = TopMost };
                pick.ShowDialog(this);
            });
            button.AccessibleName = what;
            Show(own);
            return button;
        }

        switch (_page)
        {
            case 0: Parts(); break;
            case 1: Looks(); break;
            case 2: Texts(); break;
            default: Pictures(); break;
        }

        void Parts()
        {
            Heading("On the board");
            y += 24;
            foreach (var spot in spots)
            {
                var box = Check(_main.SpotName(spot), 0, y, Side - 10);
                box.Checked = look.Shows(spot);
                box.CheckedChanged += (_, _) => Change(l => l.With(spot, box.Checked));
                y += 23;
            }
            if (_main.LacksSensors)
            {
                y += 4;
                Say("Your board's fans and its own temperatures need administrator rights.", 0, y, Side - 14, 34, dim: true);
                Press("Show them…", 0, y + 38, 100, _main.GetSensors);
                y += 72;
            }
            if (fans.Count == 0)
                return;
            y += 10;
            Heading("Fans");
            y += 24;
            foreach (string fan in fans)
            {
                // The sensors only know which connector each is on. What it does is for the user to say.
                var box = Check("", 0, y + 1, 18);
                var name = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = 24, Text = _main.FanName(fan), AccessibleName = $"Name of {BoardSensors.NameOf(fan)}" }, 22, y, Side - 40, 24);
                name.PlaceholderText = BoardSensors.NameOf(fan);
                (box.AccessibleName, box.Checked, name.Enabled) = ($"Show {BoardSensors.NameOf(fan)}", _main.ShowsFan(fan), _main.ShowsFan(fan));
                box.CheckedChanged += (_, _) =>
                {
                    if (_filling)
                        return;
                    name.Enabled = box.Checked;
                    _main.NameFan(fan, box.Checked ? name.Text : null);
                };
                name.TextChanged += (_, _) => { if (!_filling && box.Checked) _main.NameFan(fan, name.Text); };
                y += 28;
            }
        }

        void Looks()
        {
            Heading("Size and movement");
            y += 26;
            // In percent of the places they have. How large the texts are is with the texts.
            Count("Size of the parts", BoardLook.MinSize, BoardLook.MaxSize, 10, look.Parts, "%", percent => Change(l => l with { Parts = percent }), 118);
            y += 32;
            var moves = Check("The dots and the fans move", 0, y, Side - 10);
            moves.Checked = look.Moves;
            moves.CheckedChanged += (_, _) => Change(l => l with { Moves = moves.Checked });
            y += 24;
            var shakes = Check("A part shakes when it goes up a level", 0, y, Side - 10);
            shakes.Checked = look.Shakes;
            shakes.CheckedChanged += (_, _) => Change(l => l with { Shakes = shakes.Checked });
            y += 24;
            Say("For a second, as its color gets to medium or high.", 18, y, Side - 90, 34, dim: true);
            Press("Try it", Side - 70, y + 4, 56, () =>
            {
                if (!shakes.Checked)
                    shakes.Checked = true;
                _main.ShakeBoard();
            });
            y += 48;

            Heading("Background");
            y += 26;
            // The window's own: as see-through as it's set, and not there at all when that's all the way. The box says the same as 100 does.
            const int none = AppSettings.MaxTransparency;
            int through = _main.BoardBackground;
            if (through < none)
                _seeThrough = through;
            var window = Check("The window has a background", 0, y, Side - 10);
            window.Checked = through < none;
            y += 26;
            NumericUpDown? seen = null, frame = null;
            Button? color = null;
            bool setting = false;
            void Set(int percent)
            {
                if (_filling || setting)
                    return;
                setting = true;
                if (percent < none)
                    _seeThrough = percent; // what it goes back to
                _main.BoardBackground = percent;
                (window.Checked, seen!.Value) = (percent < none, percent);
                (color!.Enabled, frame!.Enabled) = (percent < none, percent < none);
                setting = false;
            }
            seen = Count("See-through", 0, none, 5, through, "%; 100 is none", Set);
            window.CheckedChanged += (_, _) => Set(window.Checked ? Math.Min(_seeThrough, none - 1) : none);
            y += 30;
            Say("Color", 0, y, 82, 24);
            color = Swatch(84, "Color of the window's background", _main.BoardBackColor, _main.BoardBackShown, picked => _main.BoardBackColor = picked);
            y += 34;
            // The frame around the window goes with the background: it fades with the last of it, and without one there's none.
            frame = Count("Frame", 0, Look.MaxBorder, 1, _main.BoardFrame, "px; 0 is none", width => _main.BoardFrame = width);
            (color.Enabled, frame.Enabled) = (through < none, through < none);
            y += 36;
            // The motherboard's own picture is what the parts are on: without it, there are just those and the lines between them.
            var photo = Check("The motherboard's picture is shown", 0, y, Side - 10);
            photo.Checked = look.Photo;
            y += 26;
            var light = Count("Light on it", BoardLook.MinLight, 100, 5, look.Light, "%", percent => Change(l => l with { Light = percent }));
            light.Enabled = look.Photo;
            photo.CheckedChanged += (_, _) =>
            {
                light.Enabled = photo.Checked;
                Change(l => l with { Photo = photo.Checked });
            };
            y += 30;
            Say("What each text is read on is with the texts.", 0, y, Side - 14, 34, dim: true);
            y += 36;
        }

        void Texts()
        {
            var texts = _main.BoardTexts;
            if (_text is BoardSpot gone && !spots.Contains(gone))
                _text = null;
            // What one hasn't of its own is shown as the others have it; and what all of them haven't, as it comes.
            var (own, shown) = (texts.OwnOf(_text), _text is BoardSpot one ? texts.Of(one) : texts.OwnOf(null));
            string rest = _text is null ? "As the window's" : "As the others";
            void Set(Func<BoardText, BoardText> change)
            {
                if (_filling)
                    return;
                _main.BoardTexts = _main.BoardTexts.With(_text, change(_main.BoardTexts.OwnOf(_text)));
                _stage.Invalidate();
            }

            Heading("Text");
            y += 26;
            var whose = Choose(0, y, Side - 20);
            whose.Items.Add("All texts");
            whose.Items.AddRange(spots.Select(s => (object)_main.SpotName(s)).ToArray());
            (whose.SelectedIndex, whose.AccessibleName) = (_text is BoardSpot chosen ? spots.ToList().IndexOf(chosen) + 1 : 0, "Which text");
            whose.SelectedIndexChanged += (_, _) =>
            {
                if (_filling)
                    return;
                _text = whose.SelectedIndex > 0 ? spots[whose.SelectedIndex - 1] : null;
                Again();
            };
            y += 34;

            Say("Font", 0, y, 82, 24);
            var font = Choose(84, y, Side - 104);
            font.Items.Add(rest);
            font.Items.AddRange(FontFamily.Families.Select(f => (object)f.Name).ToArray());
            (font.SelectedIndex, font.AccessibleName) = (own.Font is string named ? Math.Max(0, font.Items.IndexOf(named)) : 0, "Font");
            font.SelectedIndexChanged += (_, _) => Set(t => t with { Font = font.SelectedIndex > 0 ? (string)font.SelectedItem! : null });
            y += 30;

            Say("Style", 0, y, 82, 24);
            var style = Choose(84, y, Side - 104);
            style.Items.AddRange([rest, "Regular", "Bold", "Italic", "Bold italic"]);
            bool bold = shown.Bold ?? _main.BoardFont.Bold, italic = shown.Italic ?? false;
            (style.SelectedIndex, style.AccessibleName) = (own.Bold is null && own.Italic is null ? 0 : 1 + (bold ? 1 : 0) + (italic ? 2 : 0), "Style");
            style.SelectedIndexChanged += (_, _) =>
            {
                int which = style.SelectedIndex - 1;
                Set(t => which < 0 ? t with { Bold = null, Italic = null } : t with { Bold = (which & 1) != 0, Italic = (which & 2) != 0 });
            };
            y += 30;

            // All of them have the board's size for texts, and one of them is that much of theirs.
            if (_text is null)
                Count("Size", BoardLook.MinSize, BoardLook.MaxSize, 10, look.Text, "%", percent => Change(l => l with { Text = percent }));
            else
                Count("Size", BoardText.MinSize, BoardText.MaxSize, 10, own.Size, "% of the others", percent => Set(t => t with { Size = percent }));
            y += 30;

            Say("Color", 0, y, 82, 24);
            Swatch(84, "Color of the text", own.Color, shown.Color ?? Color.FromArgb(0x5A, 0x5A, 0x60), picked => Set(t => t with { Color = picked }));
            y += 32;

            Count("Outline", 0, BoardText.MaxOutline, 1, shown.Outline ?? 0, "", width => Set(t => t with { Outline = width }));
            Say("px", 140, y, 20, 24, dim: true);
            Swatch(162, "Color of the text's outline", own.OutlineColor, shown.OutlineColor ?? Color.Black, picked => Set(t => t with { OutlineColor = picked }));
            y += 32;

            Count("Background", 0, 100, 5, shown.Back ?? BoardText.StandardBack, "", percent => Set(t => t with { Back = percent }));
            Say("%", 140, y, 20, 24, dim: true);
            Swatch(162, "Color of the text's background", own.BackColor, shown.BackColor ?? _main.BoardBackShown, picked => Set(t => t with { BackColor = picked }));
            y += 28;
            Say("How much of what's behind the text it hides: 0 is no background.", 0, y, Side - 14, 34, dim: true);
            y += 36;
            Say("auto is the color it has by itself: a text's goes by what it shows.", 0, y, Side - 14, 34, dim: true);
            y += 40;

            Press(rest, 0, y, 146, () =>
            {
                _main.BoardTexts = _main.BoardTexts.With(_text, BoardText.Default);
                if (_text is null)
                    Change(l => l with { Text = BoardLook.Default.Text });
                Again();
            });
            y += 40;
        }

        void Pictures()
        {
            // Each part that has a picture here, and the board itself. The memory is drawn: it has no shape to go around.
            var whose = new List<(PicturePart? Part, string Name)> { (null, "All pictures"), (PicturePart.Board, "The motherboard") };
            whose.AddRange(spots.Where(s => BoardPlan.PartOf(s) is PicturePart p && p != PicturePart.Ram).Select(s => ((PicturePart?)BoardPlan.PartOf(s), _main.SpotName(s))));
            if (!whose.Any(w => w.Part == _picture))
                _picture = null;
            var its = _main.BoardPicture(_picture);
            bool isBoard = _picture == PicturePart.Board;
            void Set(Func<PictureLook, PictureLook> change)
            {
                if (_filling)
                    return;
                _main.ChangeBoardPicture(_picture, change);
                _stage.Invalidate();
            }

            Heading("Pictures");
            y += 26;
            var which = Choose(0, y, Side - 20);
            which.Items.AddRange(whose.Select(w => (object)w.Name).ToArray());
            (which.SelectedIndex, which.AccessibleName) = (whose.FindIndex(w => w.Part == _picture), "Which picture");
            which.SelectedIndexChanged += (_, _) =>
            {
                if (_filling)
                    return;
                _picture = whose[which.SelectedIndex].Part;
                Again();
            };
            y += 34;

            // The board's own picture is dark, for the parts to stand out: its color is the light on it.
            Say("Colored by", 0, y, 82, 24);
            var by = Choose(84, y, Side - 104);
            var kinds = new[] { PictureColor.Temperature, PictureColor.Load, PictureColor.Fixed, PictureColor.None };
            by.Items.AddRange(["Temperature", "Load", "One color", "Not at all"]);
            (by.SelectedIndex, by.AccessibleName, by.Enabled) = (Array.IndexOf(kinds, its.Color), "Colored by", !isBoard);
            y += 30;
            Say("Its color", 0, y, 82, 24);
            var tint = Swatch(84, "The picture's one color", its.Tint, Color.FromArgb(0x5A, 0x5A, 0x60), picked => Set(l => l with { Tint = picked }));
            tint.Enabled = !isBoard && its.Color == PictureColor.Fixed;
            by.SelectedIndexChanged += (_, _) =>
            {
                var kind = kinds[by.SelectedIndex];
                tint.Enabled = kind == PictureColor.Fixed;
                Set(l => l with { Color = kind });
            };
            y += 32;
            Count("Strength", PictureLook.MinStrength, 100, 5, its.Strength, "%", percent => Set(l => l with { Strength = percent })).Enabled = !isBoard;
            y += 30;
            var fill = Check("Only up to its load", 0, y, Side - 10);
            (fill.Checked, fill.Enabled) = (its.Fill, !isBoard);
            fill.CheckedChanged += (_, _) => Set(l => l with { Fill = fill.Checked });
            y += 34;

            Heading("Outline");
            y += 26;
            Count("Width", 0, PictureLook.MaxOutline, 1, its.Outline, "", width => Set(l => l with { Outline = width }));
            Say("px", 140, y, 20, 24, dim: true);
            Swatch(162, "Color of the picture's outline", its.OutlineColor, Color.FromArgb(0x5A, 0x5A, 0x60), picked => Set(l => l with { OutlineColor = picked }));
            y += 30;
            var outlineByLoad = Check("Its color goes by the load", 0, y, Side - 10);
            (outlineByLoad.Checked, outlineByLoad.Enabled) = (its.OutlineByLoad, !isBoard);
            outlineByLoad.CheckedChanged += (_, _) => Set(l => l with { OutlineByLoad = outlineByLoad.Checked });
            y += 34;

            Heading("Glow");
            y += 26;
            Count("Width", 0, PictureLook.MaxGlow, 2, its.Glow, "", width => Set(l => l with { Glow = width }));
            Say("px", 140, y, 20, 24, dim: true);
            Swatch(162, "Color of the picture's glow", its.GlowColor, Color.FromArgb(0x5A, 0x5A, 0x60), picked => Set(l => l with { GlowColor = picked }));
            y += 30;
            Count("Strength", 10, 100, 5, its.GlowStrength, "%", percent => Set(l => l with { GlowStrength = percent }));
            y += 30;
            var glowByLoad = Check("Its color goes by the load", 0, y, Side - 10);
            (glowByLoad.Checked, glowByLoad.Enabled) = (its.GlowByLoad, !isBoard);
            glowByLoad.CheckedChanged += (_, _) => Set(l => l with { GlowByLoad = glowByLoad.Checked });
            y += 26;
            Say("A part's picture looks the same here as in Appearance. auto: the color of what it shows.", 0, y, Side - 14, 50, dim: true);
            y += 56;
        }

        if (_main.BoardStands is string why)
        {
            Say(why, 0, y, Side - 14, 34, dim: true);
            y += 38;
        }
        Press("Put everything back", 0, y, 146, () =>
        {
            _main.PutBack();
            _stage.Invalidate();
        });
        y += 33;
        Press("Another photo…", 0, y, 146, _main.ShowPictures);
        y += 33;
        Press("Close", 0, y, 146, Close);
        _to = null;
        _side.ResumeLayout();
        _filling = false;
    }

    /// <summary>Another page of what's beside it.</summary>
    private void Turn(int page)
    {
        _page = page;
        Again();
    }

    /// <summary>What's beside it is made anew, once what asked for that is done: it's among what goes.</summary>
    private void Again() => BeginInvoke(() =>
    {
        Fill(again: true);
        _stage.Invalidate();
    });

    private void Change(Func<BoardLook, BoardLook> change)
    {
        if (_filling)
            return;
        _main.LiveBoard = change(_main.LiveBoard);
        _stage.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _bold.Dispose();
    }

    /// <summary>The board, large, with a frame around each thing on it to take hold of.</summary>
    private sealed class Stage : Control
    {
        private static readonly Color Bright = Color.FromArgb(0x6F, 0xAE, 0xFF);

        private readonly MainForm _main;
        private readonly BoardMap _map = new();
        private readonly float _dpi;
        private BoardSpot? _chosen, _over;
        private (bool Left, bool Top, bool Right, bool Bottom) _grip; // which edges are held; none: all of it
        private Point? _from; // where the mouse took hold of it, in the board's pixels
        private BoardPlace _was;
        private Rectangle _view;
        private int _viewFor;

        public Stage(MainForm main, float dpi)
        {
            (_main, _dpi) = (main, dpi);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
            TabStop = true;
        }

        /// <summary>The board, and room around it for what's beside it.</summary>
        public static Rectangle ViewOf(BoardPlan plan) => plan.Places.Values.Select(p => Rectangle.Inflate(p.Area, 30, 30)).Aggregate(new Rectangle(-280, -50, BoardPlace.Board + 560, plan.Height + 140), Rectangle.Union);

        private BoardPlan Plan
        {
            get
            {
                // While things are moved it stays the same: they never leave it. It only gets larger if there's something new beside it.
                var plan = _main.PlanOfBoard(_main.LiveBoard);
                _view = _viewFor == plan.Height ? Rectangle.Union(_view, ViewOf(plan)) : ViewOf(plan);
                _viewFor = plan.Height;
                return plan with { View = _view };
            }
        }

        private float Zoom(BoardPlan plan) => Math.Min(Width / (float)plan.Canvas.Width, Height / (float)plan.Canvas.Height);

        private RectangleF Of(BoardPlan plan, BoardPlace place)
        {
            var (view, zoom) = (plan.Canvas, Zoom(plan));
            return new((place.X - view.X) * zoom, (place.Y - view.Y) * zoom, place.Width * zoom, place.Height * zoom);
        }

        private Point There(BoardPlan plan, Point p) => new((int)(p.X / Zoom(plan)) + plan.Canvas.X, (int)(p.Y / Zoom(plan)) + plan.Canvas.Y);

        protected override void OnPaint(PaintEventArgs e)
        {
            var (g, plan) = (e.Graphics, Plan);
            var now = _main.OnBoard(plan, _main.LiveBoard with { Moves = false, Shakes = false });
            g.Clear(now.Palette.Background);
            _map.Paint(g, new Rectangle(Point.Empty, Size.Round((SizeF)plan.Canvas.Size * Zoom(plan))), now, _main.Pictures, _main.PictureSource, hurried: false);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var (spot, place) in plan.Places.OrderBy(p => p.Key == _chosen))
            {
                var its = Of(plan, place);
                bool chosen = spot == _chosen, over = spot == _over;
                using (var pen = new Pen(chosen ? Bright : Color.FromArgb(over ? 230 : 110, Color.White), (chosen ? 1.8f : 1.2f) * _dpi) { DashStyle = chosen ? DashStyle.Solid : DashStyle.Dash })
                    g.DrawRectangle(pen, its.X, its.Y, its.Width, its.Height);
                if (!chosen && !over)
                    continue;
                if (chosen)
                {
                    float half = 3.5f * _dpi;
                    using var grip = new SolidBrush(Bright);
                    foreach (var corner in new PointF[] { new(its.Left, its.Top), new(its.Right, its.Top), new(its.Left, its.Bottom), new(its.Right, its.Bottom) })
                        g.FillRectangle(grip, corner.X - half, corner.Y - half, half * 2, half * 2);
                }
                // What it is, on its upper edge or in it, if that's at the top.
                string name = _main.SpotName(spot);
                var size = TextRenderer.MeasureText(name, Font);
                var tag = new Rectangle((int)Math.Clamp(its.X, 0, Math.Max(0, Width - size.Width - 8 * _dpi)), (int)(its.Y > size.Height + 4 ? its.Y - size.Height - 3 * _dpi : its.Y + 3 * _dpi), size.Width + (int)(6 * _dpi), size.Height + 2);
                using (var back = new SolidBrush(chosen ? Color.FromArgb(0x1F, 0x5F, 0xC4) : Color.FromArgb(0x3A, 0x40, 0x4A)))
                    g.FillRectangle(back, tag);
                TextRenderer.DrawText(g, name, Font, tag, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        /// <summary>What's at a point: a corner of what's chosen, or the smallest thing there.</summary>
        private (BoardSpot Spot, (bool, bool, bool, bool) Grip)? At(BoardPlan plan, Point p)
        {
            float near = 7 * _dpi;
            if (_chosen is BoardSpot chosen && plan.Places.TryGetValue(chosen, out var its))
            {
                var r = Of(plan, its);
                bool left = Math.Abs(p.X - r.Left) <= near, right = Math.Abs(p.X - r.Right) <= near, top = Math.Abs(p.Y - r.Top) <= near, bottom = Math.Abs(p.Y - r.Bottom) <= near;
                if ((left || right) && (top || bottom))
                    return (chosen, (left && !right, top && !bottom, right, bottom));
            }
            var there = There(plan, p);
            foreach (var (spot, _) in plan.Places.Where(s => s.Value.Area.Contains(there)).OrderByDescending(s => s.Key == _chosen).ThenBy(s => s.Value.Width * s.Value.Height))
                return (spot, default);
            return null;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            var plan = Plan;
            if (e.Button != MouseButtons.Left)
                return;
            if (At(plan, e.Location) is var (spot, grip))
                (_chosen, _grip, _from, _was) = (spot, grip, There(plan, e.Location), plan.Places[spot]);
            else
                _chosen = null;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var plan = Plan;
            if (_from is Point from && _chosen is BoardSpot spot)
            {
                var by = There(plan, e.Location) - (Size)from;
                var (left, top, right, bottom) = _grip;
                if (_grip == default)
                    Shift(plan, spot, _was with { X = _was.X + by.X, Y = _was.Y + by.Y }, done: false);
                else
                {
                    int l = left ? Math.Min(_was.X + by.X, _was.X + _was.Width - BoardPlace.Least) : _was.X, t = top ? Math.Min(_was.Y + by.Y, _was.Y + _was.Height - BoardPlace.Least) : _was.Y;
                    int r = _was.X + _was.Width + (right ? by.X : 0), b = _was.Y + _was.Height + (bottom ? by.Y : 0);
                    Shift(plan, spot, new(l, t, Math.Max(BoardPlace.Least, r - l), Math.Max(BoardPlace.Least, b - t)), done: false);
                }
                return;
            }
            var at = At(plan, e.Location);
            Cursor = at?.Grip switch
            {
                null => Cursors.Default, (true, true, _, _) or (_, _, true, true) => Cursors.SizeNWSE, (true, _, _, true) or (_, true, true, _) => Cursors.SizeNESW, _ => Cursors.SizeAll,
            };
            if (_over == at?.Spot)
                return;
            _over = at?.Spot;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool moved = _from is not null && _chosen is BoardSpot spot && Plan.Places.TryGetValue(spot, out var now) && now != _was;
            _from = null;
            if (moved)
                _main.BoardEdited();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _over = null;
            Invalidate();
        }

        /// <summary>It never leaves what can be seen here: then it couldn't be brought back.</summary>
        private void Shift(BoardPlan plan, BoardSpot spot, BoardPlace to, bool done)
        {
            const int edge = 30;
            var view = Rectangle.Inflate(plan.Canvas, -edge, -edge);
            to = to with { Width = Math.Min(to.Width, view.Width), Height = Math.Min(to.Height, view.Height) };
            _main.PutOnBoard(plan, spot, to with { X = Math.Clamp(to.X, view.Left, view.Right - to.Width), Y = Math.Clamp(to.Y, view.Top, view.Bottom - to.Height) });
            if (done)
                _main.BoardEdited();
            Invalidate();
        }

        protected override bool IsInputKey(Keys key) => (key & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(key);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            var plan = Plan;
            if (_chosen is not BoardSpot spot || !plan.Places.TryGetValue(spot, out var place))
                return;
            int step = e.Control ? 20 : 2, x = e.KeyCode switch { Keys.Left => -step, Keys.Right => step, _ => 0 }, y = e.KeyCode switch { Keys.Up => -step, Keys.Down => step, _ => 0 };
            if (x == 0 && y == 0)
                return;
            e.Handled = true;
            Shift(plan, spot, e.Shift ? place with { Width = Math.Max(BoardPlace.Least, place.Width + x), Height = Math.Max(BoardPlace.Least, place.Height + y) } : place with { X = place.X + x, Y = place.Y + y }, done: true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _map.Dispose();
            base.Dispose(disposing);
        }
    }
}
