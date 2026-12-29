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

    /// <summary>What's beside it: made again when there's something else to choose from.</summary>
    private void Fill()
    {
        var (spots, fans, look) = (_main.BoardSpots, _main.Fans, _main.LiveBoard);
        string now = $"{string.Join(' ', spots)} {string.Join(';', fans)} {_main.LacksSensors} {_main.BoardStands}";
        if (now == _filledFor)
            return;
        _filledFor = now;
        _filling = true;
        _side.SuspendLayout();
        foreach (var old in _side.Controls.Cast<Control>().ToList())
            old.Dispose();
        _to = _side;
        int y = 0;
        void Heading(string text) => Say(text, 0, y, Side - 20, 22).Font = _bold; // room for a scroll bar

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

        if (fans.Count > 0)
        {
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

        y += 10;
        Heading("Look");
        y += 24;
        // How large the parts are, and what's written on it: in percent of what they are by themselves.
        void Size(string what, int now, Func<BoardLook, int, BoardLook> with)
        {
            Say(what, 0, y, 116, 24);
            var size = Number(BoardLook.MinSize, BoardLook.MaxSize, 118, y);
            (size.Increment, size.Value, size.AccessibleName) = (10, Math.Clamp(now, BoardLook.MinSize, BoardLook.MaxSize), what);
            size.ValueChanged += (_, _) => Change(l => with(l, (int)size.Value));
            Say("%", 174, y, 20, 24, dim: true);
            y += 30;
        }
        Size("Size of the parts", look.Parts, (l, percent) => l with { Parts = percent });
        Size("Size of the text", look.Text, (l, percent) => l with { Text = percent });
        Say("Light on the board", 0, y, 116, 24);
        var light = Number(BoardLook.MinLight, 100, 118, y);
        (light.Increment, light.Value) = (5, look.Light);
        light.ValueChanged += (_, _) => Change(l => l with { Light = (int)light.Value });
        Say("%", 174, y, 20, 24, dim: true);
        y += 34;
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
        y += 40;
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
