using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// A released part of MiniMon (see <see cref="Modules"/>) in a window of its own: some of the readings,
/// or one graph. It looks like the MiniMon window, is dragged anywhere on it, resized at its edges
/// (the text follows), and clicks into place next to the others. It belongs to the MiniMon window:
/// stays above it, and hides and closes with it.
/// </summary>
internal sealed class ModuleForm : Form
{
    private const int WsExToolWindow = 0x80, WsExLayered = 0x80000;

    private readonly MainForm _main;
    private readonly float _dpi;
    private readonly LayeredSurface _surface = new();
    private readonly GraphHover _hover;
    private FrameSetup[] _arrangements = Array.Empty<FrameSetup>();
    private bool _pictured; // those have a picture of the hardware
    private bool _drawingScheduled;

    // A readout, and what it was laid out for.
    private Readout? _readout;
    internal Readout? Values => _readout;
    private FrameSetup? _arrangement; // null is one line, or the user's own frame setup
    private float _textScale;
    private Point _origin;
    private (Contents, string, string, Edges) _laidOut;

    // While it's being dragged or resized: where it and the mouse were at first.
    private Rectangle _start;
    private Point _startMouse;

    // While it's being dragged: the windows snapped together with it, directly or through others, which
    // come along, and where each of them was at first. The MiniMon window may be one of them.
    private List<(ModuleForm Window, Point Start)> _group = new();
    private Point? _mainStart;

    public ModuleId Id { get; }

    public ModuleForm(MainForm main, ModuleId id)
    {
        _main = main;
        Id = id;
        _dpi = main.Dpi;
        Text = "MiniMon module";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Icon = main.Icon;
        _hover = new GraphHover(this, GraphsAt, main.History, main.CurrentLook, main.HardwareOf);
    }

    private bool IsGraph => Modules.IsGraph(Id);

    private Look CurrentLook => _main.CurrentLook;

    private int S(int px) => (int)Math.Round(px * _dpi);

    /// <summary>Its own frame: Window → Window outline and Frame setup are the MiniMon window's only.</summary>
    private TextFrame OwnFrame => CurrentLook.ModuleFrameOf(Id);

    private WindowShape Shape => WindowShape.Of(OwnFrame);

    private Edges Around => Chrome.Around(Shape, _main.IsMinimal, _dpi);

    private bool SeeThrough => _main.IsSeeThrough;

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExToolWindow;
            if (_main is not null)
                cp.ExStyle |= WindowLayer.Styles(SeeThrough, _main.IsLocked);
            return cp;
        }
    }

    /// <summary>What can be seen of it, on the screen.</summary>
    public Rectangle VisibleBounds => VisibleAt(Location);

    /// <summary>What can be seen of it if it were somewhere else.</summary>
    public Rectangle VisibleAt(Point location)
    {
        var r = Chrome.Visible(Shape, _main.IsMinimal, _dpi, Size);
        r.Offset(location);
        return r;
    }

    // ---- layout ----------------------------------------------------------------------------

    private Size Padding2 => IsGraph ? new Size(S(5), S(4)) : new Size(S(8), S(5));

    private Rectangle ContentArea => Rectangle.FromLTRB(Around.Left + Padding2.Width, Around.Top + Padding2.Height,
        ClientSize.Width - Around.Right - Padding2.Width, ClientSize.Height - Around.Bottom - Padding2.Height);

    private Size SizeFor(Size content) => new(
        content.Width + 2 * Padding2.Width + Around.Left + Around.Right, content.Height + 2 * Padding2.Height + Around.Top + Around.Bottom);

    /// <summary>The size it gets when it's released: for text as large as in the MiniMon window.</summary>
    public Size NaturalSize(float textScale)
    {
        if (IsGraph)
            return SizeFor(new Size(S(170), S(CurrentLook.Graphs.Names ? 58 : 46)));
        using var readout = new Readout(textScale, oneLine: true, _main.ContentsOf(Id), CurrentLook, HasPicture ? Arrangements.First() : null, useGrid: false);
        return SizeFor(readout.Size);
    }

    /// <summary>Whether it has a picture of the hardware.</summary>
    private bool HasPicture => Modules.PictureOf(Id) is PicturePart part && CurrentLook.PictureOf(part).Released;

    private IEnumerable<FrameSetup> Arrangements => Modules.Arrangements(Id, item => PictureSet.PartOf(item) is null ? _main.IsShown(item) : HasPicture).Select(a => FrameSetup.Arrangement(a));

    /// <summary>Whether there's anything to show: everything in it may be hidden.</summary>
    public bool HasContent => IsGraph ? CurrentLook.Graphs.Place != GraphPlace.Off : _readout is { IsEmpty: false };

    /// <summary>The look changed, or what's shown: fits the window to that, so the text keeps its size.</summary>
    public void Restyle()
    {
        if (IsHandleCreated)
        {
            WindowLayer.Apply(Handle, SeeThrough, _main.IsLocked);
            int corners = Shape.Rounded && !SeeThrough /* rounds its own */ ? 2 /* round */ : 1;
            _ = DwmSetWindowAttribute(Handle, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, ref corners, sizeof(int));
        }
        BackColor = _main.CurrentPalette.Background;

        var now = (_main.ContentsOf(Id), CurrentLook.FontsKey, "", Around);
        if (!now.Equals(_laidOut))
        {
            _arrangements = Arrangements.ToArray();
            bool otherPicture = HasPicture != _pictured; // there is one now, or no longer
            _pictured = HasPicture;
            var size = Size;
            Size? moved = null; // the room made for a name that was moved left or up
            var (contents, _, _, around) = now;
            var before = _laidOut.Item4;
            size += new Size(around.Left + around.Right - before.Left - before.Right, around.Top + around.Bottom - before.Top - before.Bottom);
            if (otherPicture && _textScale > 0 && _laidOut.Item2 is not null)
            {
                size = NaturalSize(_textScale);
            }
            else if (_readout is { IsEmpty: false })
            {
                using var next = new Readout(_textScale, oneLine: true, contents, CurrentLook, _arrangement, useGrid: false);
                if (!next.IsEmpty)
                {
                    size += next.Size - _readout.Size;
                    if (next.MovesKey != _readout.MovesKey)
                        moved = (Size)next.MadeRoom - (Size)_readout.MadeRoom;
                }
            }
            else if (!IsGraph && NaturalSize(_textScale) is var natural && (size.Width < natural.Width / 2 || size.Height < natural.Height / 2))
            {
                size = natural; // there was nothing in it
            }
            // Until there are readings, what it shows isn't what it will: the text is fitted to the size it had.
            bool first = _laidOut.Item2 is null || !_main.HasReadings;
            _laidOut = now;
            if (first || size == Size || size.Width < 1 || size.Height < 1)
            {
                LayoutContent();
            }
            else
            {
                // Larger or smaller, such as the status message for another status: away from what it's at.
                var (right, bottom) = Visible ? _main.AnchorOf(this) : default;
                if (moved is Size by) // everything else stays where it is on the screen
                    Bounds = new Rectangle(Left - by.Width, Top - by.Height, size.Width, size.Height);
                else
                    Bounds = new Rectangle(right ? Right - size.Width : Left, bottom ? Bottom - size.Height : Top, size.Width, size.Height); // which lays it out
            }
        }
        Redraw();
    }

    /// <summary>
    /// Fits the text to the window, as the MiniMon window does: in one line or another arrangement,
    /// whichever gives the larger text.
    /// </summary>
    private void LayoutContent()
    {
        if (IsGraph)
            return;
        var area = ContentArea;
        if (area.Width <= 0 || area.Height <= 0)
            return;
        var contents = _main.ContentsOf(Id);
        Readout Make(float scale, FrameSetup? arrangement) => new(scale, oneLine: true, contents, CurrentLook, arrangement, useGrid: false);
        bool Fits(Size size) => size.Width <= area.Width && size.Height <= area.Height;

        var line = Make(_textScale > 0 ? _textScale : _dpi, null);
        if (line.IsEmpty) // everything in it is hidden: it has no size to fit
        {
            _readout?.Dispose();
            _readout = line;
            return;
        }
        line.Dispose();

        FrameSetup? best = null;
        float zoom = 0;
        foreach (var arrangement in HasPicture && _arrangements.Length > 0 ? _arrangements : _arrangements.Prepend(null))
        {
            using var probe = Make(_dpi, arrangement);
            float z = Math.Min(area.Width / (float)probe.Size.Width, area.Height / (float)probe.Size.Height);
            if (z > zoom * 1.02f)
                (best, zoom) = (arrangement, z);
        }
        float scale = _dpi * Math.Clamp(zoom, 0.4f, 30);
        // The window was made for this text size: rounding in the zoom shouldn't make it another.
        if (_textScale > 0)
        {
            using var same = Make(_textScale, best);
            if (Fits(same.Size) && (same.Size.Width == area.Width || same.Size.Height == area.Height))
                scale = _textScale;
        }
        var next = Make(scale, best);
        for (int i = 0; i < 12 && !Fits(next.Size); i++)
        {
            next.Dispose();
            scale *= 0.97f;
            next = Make(scale, best);
        }
        _readout?.Dispose();
        (_readout, _arrangement, _textScale) = (next, best, scale);
        next.SpreadTo(area.Size);
        _origin = new Point(area.Left + (area.Width - next.Extent.Width) / 2, area.Top + (area.Height - next.Extent.Height) / 2);
    }

    public float TextScale => _textScale;

    /// <summary>The size of the text before the window was first laid out: it's known when that's made for it.</summary>
    public void StartWith(float textScale) => _textScale = textScale;

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_laidOut.Item2 is null)
            return; // not shown yet
        LayoutContent();
        if (SeeThrough)
            DrawSeeThrough(); // at once, not after the drag
        else
            Invalidate();
    }

    // ---- painting --------------------------------------------------------------------------

    public void Redraw() => Invalidate();

    protected override void OnInvalidated(InvalidateEventArgs e)
    {
        base.OnInvalidated(e);
        if (_drawingScheduled || !IsHandleCreated || !SeeThrough)
            return;
        _drawingScheduled = true;
        BeginInvoke(DrawSeeThrough);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (SeeThrough)
            return;
        e.Graphics.Clear(_main.CurrentPalette.Background);
        PaintBelow(e.Graphics);
        PaintText(e.Graphics);
        PaintEdge(e.Graphics);
    }

    private void DrawSeeThrough()
    {
        _drawingScheduled = false;
        if (IsDisposed || !IsHandleCreated || !SeeThrough)
            return;
        var layers = new (double, Action<Graphics>)[] { (1, PaintBelow), (_main.TextOpacity, PaintText), (1, PaintEdge) };
        if (_main.TextOpacity >= 1) // all the same: one layer will do
            layers = new (double, Action<Graphics>)[] { (1, g => { PaintBelow(g); PaintText(g); PaintEdge(g); }) };
        _surface.Moving = MovingPicture is null ? null : DrawMotion;
        _surface.Show(Handle, ClientSize, Chrome.Background(Shape, _main.IsMinimal, _dpi, ClientSize), _main.CurrentPalette.Background, _main.BackgroundOpacity,
            Shape.Rounded ? S(8) : 0, layers);
    }

    /// <summary>The 3D model in it, if that moves.</summary>
    internal PictureNow? MovingPicture => HasPicture && _main.Animated ? _readout?.Pictured(_origin, _main.CurrentView, _main.CurrentPalette).FirstOrDefault(p => p.Shown.IsModel && p.Look.Moves) : null;

    /// <summary>What <see cref="_surface"/> draws over the finished window each time.</summary>
    private void DrawMotion(int[] pixels, Size size, List<Rectangle> touched)
    {
        if (MovingPicture is { } moving)
            _main.Hardware.DrawModel(pixels, size, moving, touched);
    }

    /// <summary>The model has turned a little.</summary>
    internal void MoveModel()
    {
        if (!Visible || _drawingScheduled || MovingPicture is not { } moving || _main.IsCovered(this, moving.Area))
            return;
        if (SeeThrough)
            _surface.Move(Handle);
        else
            Invalidate(Rectangle.Inflate(moving.Area, S(4), S(4)));
    }

    private Backdrop? _backdrop;

    /// <summary>What's behind the window, if its colors adapt to that.</summary>
    private Backdrop? Behind => _main.Adapts ? _backdrop : null;

    /// <summary>Looks at what's behind the window now.</summary>
    public void LookBehind()
    {
        if (!Visible || Backdrop.Of(Bounds, _surface.Drawn) is not { } now || !now.DiffersFrom(_backdrop))
            return;
        _backdrop = now;
        Redraw();
    }

    private Font LabelFont => Readout.MakeFont(CurrentLook.Text with { Bold = true }, italic: false, Math.Clamp(ContentArea.Height * 0.2f, 9 * _dpi, 15 * _dpi));

    /// <summary>Where a graph is, below its name.</summary>
    private Rectangle GraphArea
    {
        get
        {
            var area = ContentArea;
            if (!CurrentLook.Graphs.Names || area.Height < S(28))
                return area;
            using var font = LabelFont;
            int top = font.Height + S(2);
            return new Rectangle(area.X, area.Y + top, area.Width, area.Height - top);
        }
    }

    /// <summary>What goes below the text: the graphs, and a frame setup's boxes.</summary>
    private void PaintBelow(Graphics g)
    {
        var palette = _main.CurrentPalette;
        if (IsGraph)
        {
            var value = Modules.ValueOf(Id);
            GraphPainter.Paint(g, GraphArea, CurrentLook.Graphs, CurrentLook.GraphStyleOf(value), _main.History, value, CurrentLook.GraphColors(palette, _main.IsMinimal).Against(Behind?.Behind(GraphArea)), _hover.Mark?.TimeOf(value));
            return;
        }
        _readout?.PaintBoxes(g, _origin, _main.IsMinimal, Behind);
        _readout?.PaintPictures(g, _origin, _main.CurrentView, palette, _main.Pictures, _main.IsDrawnMoving);
        _readout?.PaintGraphs(g, _origin, _main.History, palette, _main.IsMinimal, _hover.Mark, Behind);
    }

    private void PaintText(Graphics g)
    {
        var palette = _main.CurrentPalette;
        double background = SeeThrough ? _main.BackgroundOpacity : 1;
        if (!IsGraph)
        {
            _readout?.Paint(g, _origin, _main.CurrentView, palette, background, SeeThrough, Behind);
            return;
        }
        var area = ContentArea;
        if (GraphArea == area)
            return; // no room for it, or not wanted
        using var font = LabelFont;
        var what = Modules.ValueOf(Id);
        float value = _main.History.Now(what);
        string now = float.IsNaN(value) ? View.Missing : what is LookColor.GpuTemp or LookColor.RamTemp or LookColor.CpuTemp ? View.Degrees(value) : $"{MathF.Round(value):0}%";
        var tone = float.IsNaN(value) ? Tone.Missing : View.Threshold((int)MathF.Round(value));
        const TextFormatFlags flags = TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
        int room = TextRenderer.MeasureText(now, font, Size.Empty, TextFormatFlags.NoPadding).Width;
        var label = Modules.ComponentOf(what) switch { LookColor.GpuLabel => palette.Gpu, LookColor.RamLabel => palette.Ram, _ => palette.Cpu };
        var texts = new[]
        {
            (Text: Modules.NameOf(what), Area: new Rectangle(area.X, area.Y, Math.Max(1, area.Width - room - S(6)), font.Height), Color: label, Flags: flags | TextFormatFlags.Left | TextFormatFlags.EndEllipsis),
            (Text: now, Area: new Rectangle(area.X, area.Y, area.Width, font.Height), Color: CurrentLook.ColorOf(what, tone, palette), Flags: flags | TextFormatFlags.Right),
        };
        if (Behind is { } behind)
        {
            for (int i = 0; i < texts.Length; i++)
                texts[i].Color = Backdrop.Readable(texts[i].Color, behind.Behind(texts[i].Area));
        }
        foreach (var t in texts)
        {
            if (background < 0.5)
                OutlinedText.DrawAround(g, t.Text, font, t.Area, t.Flags, Behind is { } there ? Backdrop.RimOf(t.Color, there.Behind(t.Area)) : Readout.RimColor(palette, background), 1);
        }
        foreach (var t in texts)
        {
            if (SeeThrough)
                OutlinedText.Draw(g, t.Text, font, t.Area, t.Flags, t.Color);
            else
                TextRenderer.DrawText(g, t.Text, font, t.Area, t.Color, t.Flags);
        }
    }

    private void PaintEdge(Graphics g)
    {
        var frame = OwnFrame;
        bool minimal = _main.IsMinimal;
        int radius = minimal && frame.Rounded ? S(8) : 0;
        if (frame.IsOn)
        {
            var color = frame.Color ?? Look.StandardFrame;
            if (Behind is { } behind)
                color = Backdrop.Readable(color, behind.Average, 3);
            // Open where it touches the others it's framed with: one frame goes around them all.
            var open = _main.FrameOpenings(this).Select(o => (o.Side, o.From - (o.Side is Side.Top or Side.Bottom ? Left : Top), o.To - (o.Side is Side.Top or Side.Bottom ? Left : Top))).ToList();
            Chrome.PaintFrame(g, Chrome.Frame(Shape, minimal, _dpi, ClientSize), Chrome.FrameWidth(frame.Width, minimal), color, radius, open);
            return;
        }
        if (SeeThrough)
            return;
        // Solid: the thin edge the MiniMon window has.
        int w = ClientSize.Width - 1, h = ClientSize.Height - 1;
        if (minimal)
        {
            Chrome.PaintFrame(g, ClientRectangle, 1, Look.Mix(_main.CurrentPalette.Background, Color.Gray, 0.3), radius);
            return;
        }
        g.DrawLine(Pens.White, 0, 0, w, 0);
        g.DrawLine(Pens.White, 0, 0, 0, h);
        g.DrawLine(Pens.Gray, 0, h, w, h);
        g.DrawLine(Pens.Gray, w, 0, w, h);
    }

    // ---- mouse -----------------------------------------------------------------------------

    private IReadOnlyList<(LookColor What, Rectangle Area)> GraphsAt(Point p)
    {
        if (IsGraph)
            return ClientRectangle.Contains(p) ? new[] { (Modules.ValueOf(Id), GraphArea) } : Array.Empty<(LookColor, Rectangle)>();
        return _readout?.GraphsAt(p - (Size)_origin).Select(graph => (graph.What, new Rectangle(graph.Area.Location + (Size)_origin, graph.Area.Size))).ToList()
            ?? (IReadOnlyList<(LookColor, Rectangle)>)Array.Empty<(LookColor, Rectangle)>();
    }

    private int HitTest(Point p)
    {
        int edge = Math.Clamp(Math.Min(Width, Height) / 4, 2, S(6)), w = ClientSize.Width, h = ClientSize.Height;
        bool left = p.X < edge, right = p.X >= w - edge, top = p.Y < edge, bottom = p.Y >= h - edge;
        const int caption = 2, atLeft = 10, atRight = 11, atTop = 12, atTopLeft = 13, atTopRight = 14, atBottom = 15, atBottomLeft = 16, atBottomRight = 17;
        if (top) return left ? atTopLeft : right ? atTopRight : atTop;
        if (bottom) return left ? atBottomLeft : right ? atBottomRight : atBottom;
        return left ? atLeft : right ? atRight : caption;
    }

    protected override void OnResizeBegin(EventArgs e)
    {
        base.OnResizeBegin(e);
        StopGliding();
        _start = Bounds;
        _startMouse = MainForm.MouseAt();
        _dragged = false;
        _trail.Clear();
        // What's snapped to it comes along: they move as one.
        var (modules, main) = _main.GroupOf(this);
        foreach (var module in modules)
            module.StopGliding();
        _group = modules.Select(m => (m, m.Location)).ToList();
        _mainStart = main ? _main.Location : null;
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        if (_dragged && _main.Physics)
            Drop();
        else
            LetGo();
    }

    /// <summary>The move is over: what came along stays where it is now.</summary>
    private void LetGo()
    {
        bool carriedMain = _mainStart is Point start && start != _main.Location;
        var carried = _group.Select(g => g.Window).ToList();
        _group.Clear();
        _mainStart = null;
        if (carriedMain)
            _main.Carried();
        _main.ModulePlaced(this, carried);
    }

    /// <summary>What can be seen of it and of what comes along, that far from where the drag started.</summary>
    private List<Rectangle> GroupAt(Size offset)
    {
        var all = new List<Rectangle> { VisibleAt(_start.Location + offset) };
        all.AddRange(_group.Select(g => g.Window.VisibleAt(g.Start + offset)));
        if (_mainStart is Point main)
            all.Add(_main.VisibleAt(main + offset));
        return all;
    }

    /// <summary>What it and what comes along can snap to: the others.</summary>
    private IReadOnlyCollection<Rectangle> Targets => _main.SnapTargets(_group.Select(g => g.Window).Append(this), exceptMain: _mainStart is not null);

    /// <summary>Puts what comes along that far from where it was.</summary>
    private void CarryGroup(Size offset)
    {
        foreach (var (window, start) in _group)
            window.Location = start + offset;
        if (_mainStart is Point main)
            _main.CarryTo(main + offset);
    }

    /// <summary>Moves what comes along by as much as it moved itself.</summary>
    private void Carry(Size by)
    {
        if (by.IsEmpty)
            return;
        foreach (var (window, _) in _group)
            window.Location += by;
        if (_mainStart is not null)
            _main.CarryTo(_main.Location + by);
    }

    /// <summary>Whether it's snapped to anything: the MiniMon window or another module.</summary>
    public bool IsAttached => _main.GroupOf(this) is var (modules, main) && (modules.Count > 0 || main);

    /// <summary>
    /// Double-click, or the menu: comes loose from what it's snapped to, a small gap away, so it can be
    /// dragged on its own.
    /// </summary>
    public void Free()
    {
        if (!Visible || !IsAttached)
            return;
        StopGliding();
        _group.Clear();
        _mainStart = null;
        var visible = VisibleBounds;
        var to = Snapping.Free(visible, _main.SnapTargets(this), Screen.FromRectangle(visible).WorkingArea, S(16)); // farther than it snaps when it's dropped
        var rest = new Point(Left + to.X - visible.X, Top + to.Y - visible.Y);
        if (_main.Physics)
        {
            Glide(rest, default);
            return;
        }
        Location = rest;
        LetGo();
    }

    // ---- weight ----------------------------------------------------------------------------
    //
    // A module that's dropped isn't at rest at once: it glides on a little the way it was going, and
    // if there's something close enough to snap to, it's drawn in and bounces off it, by a pixel or two.

    private bool _dragged; // in this drag it has been moved, not resized
    private readonly Queue<(long Time, Point At)> _trail = new(); // where it was the last moments
    private System.Windows.Forms.Timer? _gliding;
    private long _glideStart;
    private Point _rest; // where it comes to rest
    private Size _away; // how far from there it started
    private (bool X, bool Y) _wall; // there's something there to bounce off

    private void Drop()
    {
        // How fast it was going, px a second, over the last tenth.
        long now = Environment.TickCount64;
        while (_trail.Count > 1 && now - _trail.Peek().Time > 100)
            _trail.Dequeue();
        var velocity = SizeF.Empty;
        if (_trail.Count > 1 && now - _trail.Last().Time < 60 && _trail.Last().Time - _trail.Peek().Time is > 10 and var span)
            velocity = new SizeF((_trail.Last().At.X - _trail.Peek().At.X) * 1000f / span, (_trail.Last().At.Y - _trail.Peek().At.Y) * 1000f / span);
        int On(float speed) => (int)Math.Clamp(speed * 0.045f, -S(26), S(26));
        var free = DraggedTo(pull: 0);
        var to = free;
        var others = Targets;
        Size OffsetOf(Rectangle r) => new(r.X - _start.X, r.Y - _start.Y);
        // Dropped where it snaps: it stays there. Otherwise it glides on, but not onto another window.
        if (!_main.Snaps || Snapping.SnapGroup(GroupAt(OffsetOf(free)), others, S(12)) == (null, null))
        {
            foreach (float share in new[] { 1, 0.75f, 0.5f, 0.25f, 0 })
            {
                to = new Rectangle(free.X + (int)(On(velocity.Width) * share), free.Y + (int)(On(velocity.Height) * share), Width, Height);
                var landed = GroupAt(OffsetOf(to));
                if (!landed.Any(mine => others.Any(o => o.IntersectsWith(mine))))
                    break;
            }
        }
        var wall = (X: false, Y: false);
        if (_main.Snaps)
        {
            // What comes along may be what lands next to another.
            var snap = Snapping.MoveGroup(GroupAt(OffsetOf(to)), others, S(12));
            to.Offset(snap.Width, snap.Height);
            foreach (var mine in GroupAt(OffsetOf(to)))
            {
                foreach (var side in others.Select(o => Snapping.Attached(o, mine)))
                    wall = (wall.X || side is Side.Left or Side.Right, wall.Y || side is Side.Top or Side.Bottom);
            }
        }
        Glide(to.Location, wall);
    }

    /// <summary>Comes out of the MiniMon window when it's released from there.</summary>
    public void PopOut(Rectangle from)
    {
        if (!Visible)
            return;
        _group.Clear();
        _mainStart = null;
        var rest = Location;
        int hop = S(14);
        var away = Top >= from.Bottom - 2 ? new Size(0, -hop) : Bottom <= from.Top + 2 ? new Size(0, hop) : Left >= from.Right - 2 ? new Size(-hop, 0) : Right <= from.Left + 2 ? new Size(hop, 0) : new Size(0, -hop);
        Location += away;
        Glide(rest, default);
    }

    private void Glide(Point to, (bool X, bool Y) wall)
    {
        StopGliding();
        _rest = to;
        _away = new Size(Left - to.X, Top - to.Y);
        _wall = wall;
        if (_away.IsEmpty)
        {
            LetGo();
            return;
        }
        _glideStart = Environment.TickCount64;
        _gliding = new System.Windows.Forms.Timer { Interval = 10 };
        _gliding.Tick += (_, _) =>
        {
            double t = (Environment.TickCount64 - _glideStart) / 1000.0;
            bool done = t > 0.5;
            var next = done ? _rest : new Point(_rest.X + Away(_away.Width, t, _wall.X), _rest.Y + Away(_away.Height, t, _wall.Y));
            var before = Location;
            Location = next;
            Carry(new Size(next.X - before.X, next.Y - before.Y)); // what's snapped to it glides along
            if (!done)
                return;
            StopGliding();
            LetGo();
        };
        _gliding.Start();
    }

    /// <summary>How far it still is from where it comes to rest: a damped spring, or a ball that bounces off a wall.</summary>
    public static int Away(int start, double t, bool wall) =>
        (int)Math.Round(start * Math.Exp(-9 * t) * (wall ? Math.Abs(Math.Cos(20 * t)) : Math.Cos(11 * t)));

    private void StopGliding()
    {
        _gliding?.Dispose();
        _gliding = null;
    }

    /// <summary>Where it is, or will be once it's come to rest.</summary>
    public Rectangle RestingPlace => _gliding is null ? Bounds : new Rectangle(_rest, Size);

    /// <summary>Puts it somewhere, at once.</summary>
    public void PlaceAt(Rectangle place)
    {
        StopGliding();
        Bounds = place;
    }

    /// <summary>Moves it along with a window it's attached to.</summary>
    public void MoveBy(Size by)
    {
        _rest += by;
        Location += by;
    }

    /// <summary>Where a drag that started at <see cref="_start"/> takes the window. From the mouse, as Windows' own idea of it follows every snap.</summary>
    /// <param name="pull">How much of the way to what it would snap to: all of it, or some of it.</param>
    private Rectangle DraggedTo(float pull)
    {
        var mouse = MainForm.MouseAt();
        var offset = new Size(mouse.X - _startMouse.X, mouse.Y - _startMouse.Y);
        var window = new Rectangle(_start.Location + offset, Size);
        if (!_main.Snaps || pull == 0)
            return window;
        // What can be seen of it, and of what comes along, is what lands next to the others.
        var snap = Snapping.MoveGroup(GroupAt(offset), Targets, S(10));
        window.Offset((int)Math.Round(snap.Width * pull), (int)Math.Round(snap.Height * pull));
        return window;
    }

    /// <param name="edge">WM_SIZING's: 1 left, 2 right, 3 top, 4 and 5 its corners, 6 bottom, 7 and 8 its corners.</param>
    private Rectangle ResizedTo(int edge)
    {
        bool left = edge is 1 or 4 or 7, right = edge is 2 or 5 or 8, top = edge is 3 or 4 or 5, bottom = edge is 6 or 7 or 8;
        var mouse = MainForm.MouseAt();
        int dx = mouse.X - _startMouse.X, dy = mouse.Y - _startMouse.Y;
        var r = Rectangle.FromLTRB(_start.Left + (left ? dx : 0), _start.Top + (top ? dy : 0), _start.Right + (right ? dx : 0), _start.Bottom + (bottom ? dy : 0));
        if (_main.Snaps)
        {
            var v = Chrome.Visible(Shape, _main.IsMinimal, _dpi, r.Size);
            var at = new Rectangle(r.X + v.X, r.Y + v.Y, v.Width, v.Height);
            var s = Snapping.Resize(at, left, top, right, bottom, _main.SnapTargets(this), S(10));
            r = Rectangle.FromLTRB(r.Left + s.Left - at.Left, r.Top + s.Top - at.Top, r.Right + s.Right - at.Right, r.Bottom + s.Bottom - at.Bottom);
        }
        int width = Math.Max(S(28), r.Width), height = Math.Max(S(16), r.Height);
        return new Rectangle(left ? r.Right - width : r.Left, top ? r.Bottom - height : r.Top, width, height);
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_GETMINMAXINFO = 0x24, WM_CONTEXTMENU = 0x7B, WM_NCHITTEST = 0x84, WM_NCMOUSEMOVE = 0xA0, WM_NCLBUTTONDBLCLK = 0xA3, WM_NCRBUTTONUP = 0xA5, WM_SIZING = 0x214, WM_MOVING = 0x216;
        switch (m.Msg)
        {
            case WM_NCHITTEST:
                m.Result = (IntPtr)HitTest(PointToClient(new Point((short)(m.LParam.ToInt64() & 0xFFFF), (short)((m.LParam.ToInt64() >> 16) & 0xFFFF))));
                return;
            case WM_NCMOUSEMOVE:
                _hover.Watch();
                break;
            case WM_NCRBUTTONUP:
                _main.ShowModuleMenu(this);
                return;
            case WM_CONTEXTMENU:
                return;
            case WM_NCLBUTTONDBLCLK:
                Free();
                return;
            case WM_MOVING:
            case WM_SIZING:
            {
                if (MouseButtons != MouseButtons.Left && !MainForm.MouseIsFaked)
                    break; // with the keyboard
                _dragged = m.Msg == WM_MOVING;
                var r = _dragged ? DraggedTo(pull: _main.Physics ? 0.5f : 1) : ResizedTo((int)m.WParam);
                if (_dragged)
                {
                    _trail.Enqueue((Environment.TickCount64, MainForm.MouseAt()));
                    while (_trail.Count > 40)
                        _trail.Dequeue();
                    CarryGroup(new Size(r.X - _start.X, r.Y - _start.Y));
                    BeginInvoke(_main.RedrawFrames); // where it leaves others, or comes to them, their frames close or open
                }
                Marshal.Copy(new[] { r.Left, r.Top, r.Right, r.Bottom }, 0, m.LParam, 4);
                m.Result = (IntPtr)1;
                return;
            }
        }
        base.WndProc(ref m);
        if (m.Msg == WM_GETMINMAXINFO)
        {
            // MINMAXINFO.ptMinTrackSize (x, y) at offset 24: Windows wants a title bar's height.
            Marshal.WriteInt32(m.LParam, 24, 1);
            Marshal.WriteInt32(m.LParam, 28, 1);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.CloseReason != CloseReason.UserClosing)
            return;
        e.Cancel = true; // Alt+F4: not gone, but back where it came from
        _main.BeginInvoke(() => _main.PutBack(Id)); // which closes it
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing)
            return;
        StopGliding();
        _hover.Dispose();
        _surface.Dispose();
        _readout?.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
