using System.Drawing.Drawing2D;

namespace MiniMon;

/// <summary>Settings → Hardware pictures: whether MiniMon gets pictures of this PC's hardware from the internet, and which of those that were found is shown.</summary>
internal sealed class PicturesForm : DarkForm
{
    private const int Wide = 760, RowHeight = 152, FirstRow = 138;

    private static readonly Color Amber = Color.FromArgb(0xFF, 0xB6, 0x48), Accent = Color.FromArgb(0x2F, 0x6F, 0xD6);

    /// <summary>One product, with what belongs to it in the window.</summary>
    private sealed record Row(Label Name, Control Preview, TextBox Words, Button Search, Strip Strip, Label Said)
    {
        public required HardwarePart Part { get; set; }
    }

    private readonly HardwarePictures _pictures;
    private readonly Func<bool> _areShown;
    private readonly List<Row> _rows = new();
    private readonly CheckBox _on;
    private readonly Button _get, _delete, _showcase;
    private readonly Label _question, _problem;
    private readonly Font _bold;
    private readonly Panel _list;
    private readonly System.Windows.Forms.Timer _now = new() { Interval = 1000 }; // for the previews' colors
    private bool _filling;

    /// <param name="paint">Draws a part's picture as it looks in MiniMon now.</param>
    /// <param name="areShown">Whether MiniMon's look has pictures in it.</param>
    /// <param name="showcase">Uses the ready-made profile that has.</param>
    public PicturesForm(HardwarePictures pictures, Action<Graphics, Rectangle, PicturePart> paint, Func<bool> areShown, Action showcase, float scale)
        : base("MiniMon hardware pictures", Wide, HeightFor(pictures.Parts.DistinctBy(p => p.Key).Count(), scale), scale)
    {
        _pictures = pictures;
        _areShown = areShown;
        _bold = new Font(Font, FontStyle.Bold);

        // A box to check was too easy to miss: while it's off, there's a question and its button.
        _question = Say("Want real photos of your hardware?", 16, 10, 400);
        _get = Press("Get real photos", Wide - 176, 8, 160, () => _pictures.On = true);
        _get.BackColor = _get.FlatAppearance.BorderColor = Accent;
        _on = Check("Get pictures of my hardware from the internet", 16, 12, 400);
        _question.Font = _get.Font = _on.Font = _bold;
        _on.CheckedChanged += (_, _) =>
        {
            if (!_filling)
                _pictures.On = _on.Checked;
        };
        // It's on unless the user turns it off, so here's all it does.
        Say("For that, MiniMon looks up your graphics card's model in two lists on GitHub (OpenRGB's and the PCI ID Project's), sends the search words below " +
            "to the product database upcitemdb.com, and gets pictures from the shops it finds there and from Wikimedia Commons. If there's none of your exact model, " +
            "it takes the closest. It makes their background transparent. Like any website, those see your internet address, and the database sees which parts are in " +
            "the same PC, but nothing else about you or your PC is sent. The pictures stay on this PC. MiniMon's own drawing is only for what there's no picture of, or if you turn this off.", 16, 36, Wide - 32, 88, dim: true);

        // The rows, which are scrolled if there are more than the screen has room for.
        var parts = pictures.Parts.DistinctBy(p => p.Key).ToList();
        Put(new Label { BackColor = Line }, 16, FirstRow - 10, Wide - 32, 1);
        int rows = (int)Math.Round(ClientSize.Height / scale) - FirstRow - Below;
        bool scrolls = RowHeight * parts.Count > rows + 1;
        _list = Put(new Panel(), 0, FirstRow - 9, Wide, rows - 1);
        _list.AutoScroll = scrolls;
        _list.TabIndex = _on.TabIndex + 1;
        if (scrolls)
            _list.HandleCreated += (_, _) => DarkScrollBars(_list);
        _to = _list;
        int right = scrolls ? Wide - 20 : Wide; // beside the scroll bar
        int y = 9;
        foreach (var part in parts)
        {
            if (y > 9)
                Put(new Label { BackColor = Line }, 16, y - 10, right - 32, 1);
            var preview = Put(new Preview(paint, part.Part), 16, y, 168, 124);
            string kind = part.Kind switch
            {
                PictureKind.GraphicsCard => "Graphics card", PictureKind.Memory => "Memory", PictureKind.Laptop => "Laptop", PictureKind.Motherboard => "Motherboard",
                PictureKind.Drive => part.Family is DriveModels.HardDisk or DriveModels.SmallDisk ? "Hard disk" : "SSD",
                _ => pictures.Parts.Count(p => p.Key == part.Key) > 1 ? "Processor with graphics" : "Processor",
            };
            int wide = (int)Math.Ceiling(TextRenderer.MeasureText(kind, Font).Width / scale) + 6; // the name right behind it
            Say(kind, 198, y - 2, wide, 22, dim: true);
            var name = Say(part.Name, 198 + wide, y - 2, right - 214 - wide, 22);
            name.Font = _bold;

            Say("Search words", 198, y + 24, 90, 24, dim: true);
            var words = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = 80, AccessibleName = $"Search words for {part.Name}" }, 288, y + 25, right - 388, 24);
            words.PlaceholderText = Hint(part);
            Row row = null!;
            var search = Press("Search", right - 92, y + 23, 76, () => Search(row));
            words.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter)
                    return;
                e.SuppressKeyPress = true; // or it beeps
                Search(row);
            };
            words.TextChanged += (_, _) => { if (!_filling) search.Enabled = CanSearch(row); };
            var strip = Put(new Strip(scale, pictures.Source) { AccessibleName = $"Pictures of {part.Name}" }, 198, y + 56, right - 214, 58);
            strip.Picked += id => Picked(row, id);
            var said = Say("", 198, y + 116, right - 214, 20, dim: true);
            said.AutoEllipsis = true;
            _rows.Add(row = new Row(name, preview, words, search, strip, said) { Part = part });
            words.Text = pictures.WordsOf(part);
            y += RowHeight;
        }

        _to = this;
        y = FirstRow + rows;
        Put(new Label { BackColor = Line }, 16, y - 10, Wide - 32, 1);
        _delete = Press("Delete found pictures", 16, y + 4, 150, () => _pictures.Delete());
        _showcase = Press("Show them in MiniMon", 174, y + 4, 150, () =>
        {
            showcase();
            Fill();
        });
        _problem = Say("", 334, y + 6, Wide - 334 - 100, 24);
        _problem.ForeColor = Amber;
        _problem.AutoEllipsis = true;
        Press("Close", Wide - 92, y + 4, 76, Close);

        Fill();
        _pictures.Changed += Fill;
        _now.Tick += (_, _) => _rows.ForEach(r => r.Preview.Invalidate());
        _now.Start();
    }

    /// <summary>What the buttons below the rows need.</summary>
    private const int Below = 46;

    /// <summary>As high as all of them need, or as the screen has room for: then half a row shows that there are more.</summary>
    private static int HeightFor(int parts, float scale)
    {
        int room = (int)((Screen.PrimaryScreen?.WorkingArea.Height ?? 1040) / scale) - 40 /* the title bar */ - FirstRow - Below;
        int rows = RowHeight * parts <= room ? RowHeight * parts : Math.Max(RowHeight, (int)((room - RowHeight / 2f) / RowHeight) * RowHeight + RowHeight / 2);
        return FirstRow + rows + Below;
    }

    /// <summary>What a search is for while no words are typed.</summary>
    private static string Hint(HardwarePart part) => part.Words.FirstOrDefault("Gets a free photo of its kind, or type what to search for");

    private bool CanSearch(Row row) => _pictures.On && !_pictures.IsSearching && HardwareParts.Safe(row.Words.Text).Length is var letters && letters is 0 or > 2;

    private void Search(Row row)
    {
        if (!CanSearch(row))
            return;
        _pictures.Search(row.Part, row.Words.Text);
        if (_pictures.WordsOf(row.Part) is var words && words != row.Words.Text)
            row.Words.Text = words; // that's what's searched for
    }

    private const string OwnFile = "own", MoreOfThem = "more"; // no pictures: what the last two do

    private void Picked(Row row, string id)
    {
        switch (id)
        {
            case OwnFile:
                using (var dialog = new OpenFileDialog { Title = $"A picture of your {row.Part.Name}", Filter = "Pictures (*.png;*.jpg)|*.png;*.jpg;*.jpeg", RestoreDirectory = true })
                    if (dialog.ShowDialog(this) == DialogResult.OK)
                        _pictures.Open(row.Part, dialog.FileName);
                break;
            case MoreOfThem:
                if (!_pictures.IsSearching)
                    _pictures.More(row.Part);
                break;
            default:
                _pictures.Choose(row.Part, id);
                break;
        }
    }

    /// <summary>Shows how things are now.</summary>
    private void Fill()
    {
        if (IsDisposed)
            return;
        _filling = true;
        // One or the other, and the keyboard goes along.
        bool on = _on.Checked = _pictures.On;
        Control there = on ? _on : _get, gone = on ? _get : _on;
        there.Visible = true;
        if (gone.Focused)
            there.Select();
        gone.Visible = false;
        _question.Visible = !on;
        foreach (var row in _rows)
        {
            // Its model may have been looked up since.
            if (_pictures.Parts.FirstOrDefault(p => p.Key == row.Part.Key) is { } now && now.Name != row.Part.Name)
            {
                if (row.Words.Text == row.Part.Words.FirstOrDefault(""))
                    row.Words.Text = _pictures.WordsOf(now);
                row.Words.PlaceholderText = Hint(now);
                (row.Part, row.Name.Text) = (now, now.Name);
            }
            var (part, choices, found) = (row.Part, _pictures.ChoicesOf(row.Part), _pictures.FoundOf(row.Part));
            string shown = _pictures.ShownOf(part.Part).Id;
            var tiles = choices.Select(p => new Strip.Tile(p.Id, p.Id, "", $"{p.Title}\n{Origin(p)}")).ToList();
            tiles.Add(new(HardwarePictures.Drawing, Drawings.IdOf(part), "", "Drawn by MiniMon"));
            if (_pictures.On && found is { Next: > 0, Words.Length: > 0 })
                tiles.Add(new(MoreOfThem, null, "More…", $"Search for more of “{found.Words}”"));
            tiles.Add(new(OwnFile, null, "Your own…", "Use a picture of your own (PNG or JPEG)"));
            row.Strip.Show(tiles, PictureStore.IsId(shown) ? shown : HardwarePictures.Drawing);

            // Read-only and dim, not disabled: Windows would make it light gray.
            row.Words.ReadOnly = !_pictures.On;
            row.Words.ForeColor = _pictures.On ? Text1 : Text2;
            row.Words.TabStop = _pictures.On;
            row.Search.Enabled = CanSearch(row);

            var (doing, problem) = (_pictures.Doing, _pictures.On || found?.Pictures.Count > 0 ? found?.Problem ?? "" : "");
            row.Said.ForeColor = doing.Key != part.Key && problem.Length > 0 ? Amber : Text2;
            row.Said.Text = doing.Key == part.Key ? doing.Doing + "…" : problem.Length > 0 ? problem
                : choices.FirstOrDefault(p => p.Id == shown) is { } picture ? $"{(_pictures.IsAlike(part, picture) ? "Similar: " : "")}{picture.Title} ({Origin(picture)})" : "Drawn by MiniMon";
            row.Preview.Invalidate();
        }
        _problem.Text = _pictures.Problem;
        _delete.Enabled = !_pictures.IsSearching && _pictures.HasFound;
        _showcase.Visible = !_areShown();
        _filling = false;
    }

    private static string Origin(FoundPicture p) => p.From == PictureFinder.Own ? "your own picture" : p.Credit.Length > 0 ? p.Credit : p.From;

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pictures.Changed -= Fill;
            _now.Dispose();
        }
        base.Dispose(disposing);
        if (disposing)
            _bold.Dispose();
    }

    /// <summary>A part's picture as MiniMon shows it now.</summary>
    private sealed class Preview : Control
    {
        private readonly Action<Graphics, Rectangle> _paint;

        public Preview(Action<Graphics, Rectangle, PicturePart> paint, PicturePart part)
        {
            DoubleBuffered = true;
            TabStop = false;
            _paint = (g, area) => paint(g, area, part);
        }

        protected override void OnPaint(PaintEventArgs e) => _paint(e.Graphics, ClientRectangle);
    }

    /// <summary>The pictures to choose from side by side, and what else can be done.</summary>
    private sealed class Strip : Control
    {
        /// <param name="Picture">The picture in it, if it has one.</param>
        /// <param name="Text">What it says, if it has none.</param>
        public sealed record Tile(string Id, string? Picture, string Text, string Tip);

        private static readonly Color Behind = Color.FromArgb(0x45, 0x48, 0x50), Hovered = Color.FromArgb(0x58, 0x5C, 0x66), Chosen = Color.FromArgb(0x4C, 0x8D, 0xF6);

        private readonly float _scale;
        private readonly Func<string, Pixels?> _source;
        private readonly Dictionary<string, Bitmap?> _small = new();
        private readonly ToolTip _tip = new();
        private List<Tile> _tiles = new();
        private string _chosen = "";
        private int _first, _hover = -1;

        public event Action<string>? Picked;

        public Strip(float scale, Func<string, Pixels?> source)
        {
            (_scale, _source) = (scale, source);
            DoubleBuffered = true;
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.List;
        }

        private int S(int px) => (int)Math.Round(px * _scale);

        private int Step => S(86);

        /// <summary>How many there's room for.</summary>
        private int Room => Math.Max(1, (Width + S(6)) / Step);

        private Rectangle AreaOf(int tile) => new((tile - _first) * Step, 0, Step - S(6), Height);

        public void Show(List<Tile> tiles, string chosen)
        {
            if (_tiles.SequenceEqual(tiles) && _chosen == chosen)
                return;
            foreach (var gone in _small.Keys.Except(tiles.Select(t => t.Picture)).ToList())
            {
                _small[gone!]?.Dispose();
                _small.Remove(gone!);
            }
            bool other = _chosen != chosen;
            (_tiles, _chosen) = (tiles, chosen);
            if (other)
                Reveal(_tiles.FindIndex(t => t.Id == chosen));
            Scroll(0);
            Invalidate();
        }

        private void Reveal(int tile)
        {
            if (tile >= 0)
                _first = Math.Clamp(_first, tile - Room + 1, tile);
        }

        private void Scroll(int by)
        {
            int first = Math.Clamp(_first + by, 0, Math.Max(0, _tiles.Count - Room));
            if (first == _first)
                return;
            _first = first;
            Invalidate();
        }

        /// <summary>The arrow at an end behind which there are more: -1, 1, or 0 if it's neither.</summary>
        private int ArrowAt(Point p) => _first > 0 && p.X < S(18) ? -1 : _first + Room < _tiles.Count && p.X >= Width - S(18) ? 1 : 0;

        private int TileAt(Point p)
        {
            for (int i = _first; i < Math.Min(_tiles.Count, _first + Room); i++)
                if (AreaOf(i).Contains(p))
                    return i;
            return -1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = _first; i < Math.Min(_tiles.Count, _first + Room); i++)
            {
                var (tile, area) = (_tiles[i], AreaOf(i));
                using var shape = Chrome.Rounded(new RectangleF(area.X + 1, area.Y + 1, area.Width - 2.5f, area.Height - 2.5f), S(4));
                using (var back = new SolidBrush(i == _hover ? Hovered : tile.Picture is null ? Field : Behind))
                    g.FillPath(back, shape);
                if (tile.Picture is null)
                    TextRenderer.DrawText(g, tile.Text, Font, area, Text1, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                else if (Small(tile.Picture, new Size(area.Width - S(12), area.Height - S(10))) is { } picture)
                    g.DrawImageUnscaled(picture, area.X + (area.Width - picture.Width) / 2, area.Y + (area.Height - picture.Height) / 2);
                bool chosen = tile.Id == _chosen;
                using (var edge = new Pen(chosen ? Chosen : Line, chosen ? S(2) : 1))
                    g.DrawPath(edge, shape);
            }
            Arrow(-1, _first > 0);
            Arrow(1, _first + Room < _tiles.Count);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(g, ClientRectangle);

            void Arrow(int way, bool there)
            {
                if (!there)
                    return;
                var end = new Rectangle(way < 0 ? 0 : Width - S(18), 0, S(18), Height);
                using (var back = new SolidBrush(Color.FromArgb(225, Back)))
                    g.FillRectangle(back, end);
                int x = end.X + end.Width / 2, y = Height / 2, w = way * S(3), h = S(6);
                using var pen = new Pen(Text1, S(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                g.DrawLines(pen, new[] { new Point(x - w, y - h), new Point(x + w, y), new Point(x - w, y + h) });
            }
        }

        private Bitmap? Small(string id, Size room)
        {
            if (_small.TryGetValue(id, out var small))
                return small;
            if (_source(id) is { } source)
            {
                double zoom = Math.Min(room.Width / (double)source.Width, room.Height / (double)source.Height);
                small = source.Sized(Math.Max(1, (int)(source.Width * zoom)), Math.Max(1, (int)(source.Height * zoom))).ToBitmap();
            }
            return _small[id] = small;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hover = ArrowAt(e.Location) != 0 ? -1 : TileAt(e.Location);
            Cursor = hover >= 0 || ArrowAt(e.Location) != 0 ? Cursors.Hand : Cursors.Default;
            if (hover == _hover)
                return;
            _hover = hover;
            _tip.SetToolTip(this, hover >= 0 ? _tiles[hover].Tip : null);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = -1;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left)
                return;
            if (ArrowAt(e.Location) is int way and not 0)
                Scroll(way * Math.Max(1, Room - 1));
            else if (TileAt(e.Location) is int tile and >= 0)
                Picked?.Invoke(_tiles[tile].Id);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (Parent is not ScrollableControl { AutoScroll: true }) // else it scrolls the rows
                Scroll(-Math.Sign(e.Delta));
        }

        protected override bool IsInputKey(Keys key) => key is Keys.Left or Keys.Right || base.IsInputKey(key);

        /// <summary>The arrow keys go from picture to picture.</summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode is not (Keys.Left or Keys.Right))
                return;
            int next = _tiles.FindIndex(t => t.Id == _chosen) + (e.KeyCode == Keys.Right ? 1 : -1);
            if (next < 0 || next >= _tiles.Count || _tiles[next].Picture is null)
                return;
            Picked?.Invoke(_tiles[next].Id);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Scroll(0);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing)
                return;
            _tip.Dispose();
            foreach (var picture in _small.Values)
                picture?.Dispose();
        }
    }
}
