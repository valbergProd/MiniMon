namespace MiniMon;

/// <summary>The modules: parts of MiniMon released into windows of their own (see <see cref="ModuleForm"/>).</summary>
internal sealed partial class MainForm
{
    private readonly Dictionary<ModuleId, ModuleForm> _modules = new();
    private readonly List<ToolStripMenuItem> _snapItems = new();
    private ContextMenuStrip? _moduleMenu;
    private ToolStripMenuItem? _freeItem;
    private TextFrameForm? _moduleFrame; // a module's frame, while it's open
    private ModuleId _moduleFrameOf;
    private ModuleForm? _menuModule; // the one that menu is for
    private bool _modulesOpen; // once the window has been shown
    private bool _modulesPop; // new ones are the user's doing, not those that were out already at the start
    private readonly List<ToolStripMenuItem> _physicsItems = new();

    // Modules attached to the window follow it: where it was last, and during a drag, which those are.
    private Rectangle _followed;
    private List<(ModuleForm Window, Side Side)>? _following;
    private Rectangle _dragStart;
    private Point _dragMouse;
    private int? _draggedTop; // where a drag last had the window's top: Windows may move it down again when it's let go (see BackUpToTheEdge)

    // ---- what a module needs ---------------------------------------------------------------

    internal float Dpi => _scale;
    internal Look CurrentLook => _settings.Look;
    internal Palette CurrentPalette => Palette;
    internal View CurrentView => _view;
    internal GraphHistory History => _history;
    internal bool IsMinimal => _minimal;
    internal bool IsSeeThrough => SeeThrough;
    internal bool Snaps => _settings.SnapModules;
    internal bool Physics => _settings.ModulePhysics;

    /// <summary>Where the mouse is. Tests put it elsewhere.</summary>
    internal static Func<Point> MouseAt = () => Cursor.Position;
    internal static bool MouseIsFaked = false;

    internal string? HardwareOf(LookColor label) => HardwareNames.Of(label, _settings.GpuName, brief: false);

    /// <summary>What's shown in a module: its own, but not what's been released from it again.</summary>
    internal Contents ContentsOf(ModuleId id)
    {
        long shown = Modules.Mask(Modules.Shown(id));
        if (id == ModuleId.StatusWord) // wherever the message itself is
            return ReadoutContents with { Without = ~shown, IsWord = true, StatusMessage = ReadoutContents.StatusMessage is null ? null : _settings.Look.StatusLabel.Text };
        foreach (var other in _settings.Look.Released)
        {
            if (other != id && !Modules.IsComponent(other))
                shown &= ~Modules.Mask(Modules.Taken(other));
        }
        bool picture = Modules.PictureOf(id) is PicturePart part && _settings.Look.PictureOf(part).Released;
        if (picture)
            shown &= ~Modules.Mask(Modules.Shown(id).Where(IsMissing));
        return ReadoutContents with { Without = ~shown, Pictures = picture ? _pictures.Shown(_settings.Look) : null };
    }

    /// <summary>What's no longer shown in the MiniMon window.</summary>
    private long ReleasedItems => Modules.Mask(_settings.Look.Released.SelectMany(Modules.Taken));

    /// <summary>The graphs in a readout: not those that have been released.</summary>
    private GraphLayout ReadoutGraphs
    {
        get
        {
            var graphs = _settings.Look.Graphs;
            if (graphs.Place == GraphPlace.Off)
                return default;
            var readings = graphs.Readings;
            foreach (var id in _settings.Look.Released.Where(Modules.IsGraph))
            {
                readings &= ~(id switch
                {
                    ModuleId.GraphGpuMemory => Reading.GpuMemory | Reading.GpuFree,
                    ModuleId.GraphRamMemory => Reading.RamMemory | Reading.RamFree,
                    _ => GraphLook.ReadingOf(Modules.ValueOf(id)),
                });
            }
            return new GraphLayout(graphs.Place, readings, graphs.Width, graphs.Height);
        }
    }

    // ---- opening and closing ---------------------------------------------------------------

    /// <summary>Opens and closes module windows to match what's released, and shows them all as they should look now.</summary>
    private void SyncModules()
    {
        if (!_modulesOpen || _closing)
            return;
        var look = _settings.Look;
        foreach (var (id, module) in _modules.Where(m => !look.IsReleased(m.Key)).ToList())
        {
            RememberPlace(module);
            _modules.Remove(id);
            module.Dispose();
        }
        var released = new List<ModuleForm>();
        foreach (var id in look.Released.Order().ToList())
        {
            if (_modules.ContainsKey(id))
                continue;
            var module = new ModuleForm(this, id);
            module.StartWith(_readoutScale);
            // The window first: when WinForms makes it, it sets the size it had before over the one it's given
            // (with a see-through background, a smaller one).
            _ = module.Handle;
            module.Bounds = PlaceFor(module);
            _modules[id] = module;
            module.Restyle();
            module.Owner = this;
            module.TopMost = _settings.HoverOver;
            if (_modulesPop && Physics)
                released.Add(module);
        }
        RefreshModules();
        RaiseTab();
        foreach (var module in released)
            module.PopOut(VisibleBounds);
    }

    /// <summary>What's shown in the modules changed, or how.</summary>
    private void RefreshModules()
    {
        foreach (var module in _modules.Values)
        {
            var before = module.VisibleBounds;
            module.Restyle();
            var after = module.VisibleBounds;
            // What's attached to one that got another size makes room, or closes the gap.
            if (module.Visible && before != after)
            {
                foreach (var (other, side) in Snapping.AttachedTo(before, _modules.Values.Where(m => m != module && m.Visible).Select(m => (m, m.VisibleBounds))))
                    other.MoveBy(Snapping.Along(side, before, after));
            }
            bool visible = module.HasContent && !_inTray;
            if (module.Visible != visible)
                module.Visible = visible;
        }
    }

    /// <summary>The modules with graphs move on, even when no value changes.</summary>
    private void RedrawModules(bool onlyGraphs)
    {
        foreach (var (id, module) in _modules)
        {
            if (!onlyGraphs || Modules.IsGraph(id) || _settings.Look.Graphs.Place != GraphPlace.Off)
                module.Redraw();
        }
    }

    internal void PutBack(ModuleId id)
    {
        _settings.Look.Release(id, false);
        ApplyLook();
        _settings.Save();
        _appearance?.FillIn();
    }

    internal void ShowModuleMenu(ModuleForm module)
    {
        if (_moduleMenu is null)
        {
            _moduleMenu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true, Font = _menuFont };
            var back = new ToolStripMenuItem("Put back");
            back.Click += (_, _) => PutBack(_menuModule!.Id);
            var all = new ToolStripMenuItem("Put all back");
            all.Click += (_, _) =>
            {
                foreach (var id in _settings.Look.Released.ToList())
                    _settings.Look.Release(id, false);
                ApplyLook();
                _settings.Save();
                _appearance?.FillIn();
            };
            _freeItem = new ToolStripMenuItem("Free from the others") { ShortcutKeyDisplayString = "Double-click" };
            _freeItem.Click += (_, _) => _menuModule?.Free();
            var frame = new ToolStripMenuItem("Frame…");
            frame.Click += (_, _) => ShowModuleFrame(_menuModule!);
            var snap = new ToolStripMenuItem("Snappy modules");
            snap.Click += (_, _) => SetSnap(!_settings.SnapModules);
            _snapItems.Add(snap);
            var appearance = new ToolStripMenuItem("Appearance…");
            appearance.Click += (_, _) => ShowAppearance();
            _moduleMenu.Items.AddRange(new ToolStripItem[] { back, all, new ToolStripSeparator(), _freeItem, frame, snap, appearance });
            _advancedItems.AddRange(new ToolStripItem[] { frame, snap, appearance });
        }
        _menuModule = module;
        _freeItem!.Enabled = module.IsAttached;
        StyleMenu(_moduleMenu, _minimal ? new DarkMenuRenderer() : new ToolStripSystemRenderer(), _minimal ? Palette.Dark.Normal : Color.Black);
        SyncMenuChecks();
        _moduleMenu.Show(Cursor.Position);
    }

    /// <summary>A module's frame: its own, apart from the MiniMon window's (Window → Frame).</summary>
    private void ShowModuleFrame(ModuleForm module)
    {
        _moduleFrameOf = module.Id;
        string title = $"Frame: {Modules.TitleOf(module.Id)}";
        if (_moduleFrame is null)
        {
            _moduleFrame = new TextFrameForm(_scale, module: true) { Icon = Icon, TopMost = _settings.HoverOver, StartPosition = FormStartPosition.Manual };
            void Changed()
            {
                RefreshModules();
                RedrawFrames();
                // Part of the look: saved with it, or with what's being changed in Appearance.
                if (_appearance is null)
                    _settings.Save();
                else
                    _appearance.LookChanged();
                _moduleFrame?.Show(default, $"Frame: {Modules.TitleOf(_moduleFrameOf)}", _settings.Look.ModuleFrameOf(_moduleFrameOf), Look.StandardFrame, _settings.Look.IsFramedAlone(_moduleFrameOf));
            }
            _moduleFrame.Changed += (_, frame) =>
            {
                // The whole group's frame, unless this one is framed on its own.
                if (_modules.TryGetValue(_moduleFrameOf, out var framed))
                {
                    foreach (var module in FrameGroupOf(framed))
                        _settings.Look.SetModuleFrame(module.Id, frame);
                }
                Changed();
            };
            _moduleFrame.AloneChanged += alone =>
            {
                _settings.Look.SetFramedAlone(_moduleFrameOf, alone);
                if (!alone && _modules.TryGetValue(_moduleFrameOf, out var framed))
                    JoinFrames(framed, Array.Empty<ModuleForm>()); // the group's again
                Changed();
            };
            _moduleFrame.FormClosed += (_, _) => _moduleFrame = null;
            var screen = Screen.FromRectangle(module.Bounds).WorkingArea;
            var at = new Point(module.Right + S(8), module.Top);
            if (at.X + _moduleFrame.Width > screen.Right)
                at.X = module.Left - S(8) - _moduleFrame.Width;
            _moduleFrame.Location = new Point(Math.Clamp(at.X, screen.Left, Math.Max(screen.Left, screen.Right - _moduleFrame.Width)), Math.Clamp(at.Y, screen.Top, Math.Max(screen.Top, screen.Bottom - _moduleFrame.Height)));
            _moduleFrame.Show(default, title, _settings.Look.ModuleFrameOf(module.Id), Look.StandardFrame, _settings.Look.IsFramedAlone(module.Id));
            _moduleFrame.Show(this);
            return;
        }
        _moduleFrame.Show(default, title, _settings.Look.ModuleFrameOf(module.Id), Look.StandardFrame, _settings.Look.IsFramedAlone(module.Id));
        _moduleFrame.Activate();
    }

    /// <summary>Settings → Module physics.</summary>
    private void SetPhysics(bool on)
    {
        _settings.ModulePhysics = on;
        _settings.Save();
        SyncMenuChecks();
    }

    /// <summary>Settings → Snappy modules.</summary>
    private void SetSnap(bool on)
    {
        _settings.SnapModules = on;
        _settings.Save();
        SyncMenuChecks();
    }

    // ---- where they are --------------------------------------------------------------------

    /// <summary>The point modules' places are measured from: the window's corner, without what comes and goes beside it.</summary>
    private Point ModuleOrigin => new(Left + _heatLeft, Top + ListAbove);

    /// <summary>What can be seen of the MiniMon window, on the screen.</summary>
    private Rectangle VisibleBounds
    {
        get
        {
            if (!_minimal && IsHandleCreated && DwmGetWindowAttribute(Handle, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, System.Runtime.InteropServices.Marshal.SizeOf<RECT>()) == 0)
                return Rectangle.FromLTRB(frame.Left, frame.Top, frame.Right, frame.Bottom);
            var r = Chrome.Visible(_settings.Look, _minimal, _scale, Size);
            r.Offset(Location);
            return r;
        }
    }

    /// <summary>What can be seen of the MiniMon window if it were somewhere else.</summary>
    internal Rectangle VisibleAt(Point location)
    {
        var r = VisibleBounds;
        r.Offset(location.X - Left, location.Y - Top);
        return r;
    }

    internal IReadOnlyCollection<Rectangle> SnapTargets(ModuleForm except) => SnapTargets(new[] { except }, exceptMain: false);

    /// <summary>What windows that are dragged can snap to: all the others.</summary>
    internal IReadOnlyCollection<Rectangle> SnapTargets(IEnumerable<ModuleForm> except, bool exceptMain)
    {
        var skip = except.ToHashSet();
        var others = _modules.Values.Where(m => !skip.Contains(m) && m.Visible).Select(m => m.VisibleBounds);
        return (exceptMain ? others : others.Append(VisibleBounds)).ToList();
    }

    /// <summary>The modules snapped to one, directly or through others, and whether the MiniMon window is among them: what moves with it.</summary>
    internal (List<ModuleForm> Modules, bool Main) GroupOf(ModuleForm module)
    {
        var windows = _modules.Values.Where(m => m != module && m.Visible).Select(m => ((object)m, m.VisibleBounds)).ToList();
        if (Visible && WindowState == FormWindowState.Normal)
            windows.Add((this, VisibleBounds));
        var found = Snapping.AttachedTo(module.VisibleBounds, windows).Select(f => f.Window).ToList();
        return (found.OfType<ModuleForm>().ToList(), found.Contains(this));
    }

    /// <summary>
    /// Which side of a module stays where it is when it gets larger or smaller, so it grows away from
    /// that: the side the MiniMon window is on, if it's snapped to that, directly or through others;
    /// otherwise the side it's attached at. What's attached on the other side moves along.
    /// </summary>
    internal (bool Right, bool Bottom) AnchorOf(ModuleForm module)
    {
        var me = module.VisibleBounds;
        if (GroupOf(module).Main)
        {
            var main = VisibleBounds;
            return (main.Left >= me.Right - 2, main.Top >= me.Bottom - 2);
        }
        var sides = _modules.Values.Where(m => m != module && m.Visible).Select(m => (Main: false, Side: Snapping.Attached(me, m.VisibleBounds))).ToList();
        if (Visible && WindowState == FormWindowState.Normal)
            sides.Add((true, Snapping.Attached(me, VisibleBounds)));
        bool Has(Side side, bool main = false) => sides.Any(s => s.Side == side && (!main || s.Main));
        return (Has(Side.Right) && (!Has(Side.Left) || Has(Side.Right, main: true) && !Has(Side.Left, main: true)),
                Has(Side.Bottom) && (!Has(Side.Top) || Has(Side.Bottom, main: true) && !Has(Side.Top, main: true)));
    }

    private bool _carried; // moved along with modules that are dragged, which move what's attached to it themselves

    /// <summary>Moves the window along with modules that are dragged.</summary>
    internal void CarryTo(Point location)
    {
        if (location == Location)
            return;
        _carried = true;
        // Not through Location, after which WinForms makes the window at least a title bar tall.
        try { SetWindowPos(Handle, IntPtr.Zero, location.X, location.Y, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE); }
        finally { _carried = false; }
        _followed = VisibleBounds;
    }

    /// <summary>It has been moved along with modules: as after a drag of its own.</summary>
    internal void Carried() => AfterMoved();

    private void RememberPlace(ModuleForm module)
    {
        var origin = ModuleOrigin;
        var place = module.RestingPlace;
        _settings.Look.SetPlace(module.Id, new ModulePlace(place.X - origin.X, place.Y - origin.Y, place.Width, place.Height));
    }

    private void RememberPlaces()
    {
        foreach (var module in _modules.Values)
            RememberPlace(module);
    }

    /// <summary>The user has placed a module.</summary>
    /// <param name="moved">The one that was dragged, if one was: it may have come to others, and gets their frame.</param>
    /// <param name="carried">What came along with that.</param>
    internal void ModulePlaced(ModuleForm? moved = null, IReadOnlyCollection<ModuleForm>? carried = null)
    {
        RememberPlaces();
        if (moved is not null)
            JoinFrames(moved, carried ?? Array.Empty<ModuleForm>());
        _settings.Save();
        RedrawFrames();
    }

    // ---- frames: one around the modules that are snapped together --------------------------

    private bool FramedAlone(ModuleForm module) => _settings.Look.IsFramedAlone(module.Id);

    /// <summary>The modules framed together with one: snapped to it, directly or through others, and not framed on their own.</summary>
    internal List<ModuleForm> FrameGroupOf(ModuleForm module)
    {
        if (FramedAlone(module) || !module.Visible)
            return new List<ModuleForm> { module };
        var others = _modules.Values.Where(m => m != module && m.Visible && !FramedAlone(m)).Select(m => (m, m.VisibleBounds));
        return Snapping.AttachedTo(module.VisibleBounds, others).Select(f => f.Window).Prepend(module).ToList();
    }

    /// <summary>Where a module's frame is open, on the screen: where it touches others it's framed with.</summary>
    internal List<(Side Side, int From, int To)> FrameOpenings(ModuleForm module)
    {
        if (!module.Visible || FramedAlone(module))
            return new List<(Side, int, int)>();
        var others = _modules.Values.Where(m => m != module && m.Visible && !FramedAlone(m) && _settings.Look.ModuleFrameOf(m.Id).IsOn).Select(m => m.VisibleBounds);
        return Snapping.Touching(module.VisibleBounds, others);
    }

    /// <summary>
    /// A module has come to others: they share one frame now. Theirs, if they have one, or else the one
    /// it brought along. Those framed on their own keep theirs.
    /// </summary>
    private void JoinFrames(ModuleForm moved, IReadOnlyCollection<ModuleForm> carried)
    {
        var group = FrameGroupOf(moved);
        var joined = group.Where(m => m != moved && !carried.Contains(m)).ToList();
        if (joined.Count == 0)
            return;
        var look = _settings.Look;
        var frame = joined.Select(m => look.ModuleFrameOf(m.Id)).FirstOrDefault(f => f.IsOn) is { IsOn: true } theirs ? theirs : look.ModuleFrameOf(moved.Id);
        if (group.All(m => look.ModuleFrameOf(m.Id) == frame))
            return;
        foreach (var module in group)
            look.SetModuleFrame(module.Id, frame);
        RefreshModules();
        _appearance?.LookChanged();
    }

    /// <summary>Draws the modules' frames again, as they're open or closed where modules touch.</summary>
    internal void RedrawFrames()
    {
        foreach (var module in _modules.Values)
        {
            if (_settings.Look.ModuleFrameOf(module.Id).IsOn)
                module.Redraw();
        }
    }

    /// <summary>Where a module was last, or where there's room for it at the MiniMon window.</summary>
    private Rectangle PlaceFor(ModuleForm module)
    {
        if (_settings.Look.PlaceOf(module.Id) is { } place)
        {
            var origin = ModuleOrigin;
            var last = new Rectangle(origin.X + place.X, origin.Y + place.Y, place.Width, place.Height);
            // A profile from someone else may be for a larger screen, or anything at all.
            var screen = Screen.FromRectangle(last).Bounds;
            last.Size = new Size(Math.Min(last.Width, screen.Width), Math.Min(last.Height, screen.Height));
            // On a screen that's still there?
            if (Screen.AllScreens.Any(s => Rectangle.Intersect(s.Bounds, last) is { Width: >= 20, Height: >= 10 }))
                return last;
        }

        // The word that goes with the status message: at the message, if that has a window too, and as large.
        if (module.Id == ModuleId.StatusWord && _modules.TryGetValue(ModuleId.Status, out var message) && message.HasContent)
        {
            var at = message.VisibleBounds;
            module.Size = module.NaturalSize(message.TextScale);
            var its = module.VisibleAt(Point.Empty);
            var beside = new Rectangle(at.Left - its.Right, at.Top + (at.Height - its.Height) / 2 - its.Y, module.Width, module.Height);
            if (Screen.FromRectangle(at).WorkingArea.Contains(beside))
            {
                module.StartWith(message.TextScale);
                return beside;
            }
        }

        var size = module.NaturalSize(_readoutScale);
        var visible = Chrome.Visible(_settings.Look, _minimal, _scale, size);
        var main = VisibleBounds;
        var room = Screen.FromRectangle(main).WorkingArea;
        bool above = main.Bottom + visible.Height > room.Bottom;
        var taken = _modules.Values.Select(m => m.VisibleBounds).ToList();
        var spot = new Rectangle(main.Left, above ? main.Top - visible.Height : main.Bottom, visible.Width, visible.Height);
        for (int i = 0; i < 100; i++)
        {
            int hit = taken.FindIndex(t => t.IntersectsWith(spot));
            if (hit < 0)
                break;
            spot.X = taken[hit].Right;
            if (spot.Right > room.Right) // on to the next row
                spot.Location = new Point(main.Left, above ? taken[hit].Top - spot.Height : taken[hit].Bottom);
        }
        return new Rectangle(spot.X - visible.X, spot.Y - visible.Y, size.Width, size.Height);
    }

    /// <summary>The MiniMon window moved or changed size: what's attached to it comes along.</summary>
    private void MoveModulesAlong()
    {
        if (!_modulesOpen || _closing || WindowState != FormWindowState.Normal)
            return;
        var (before, after) = (_followed, VisibleBounds);
        _followed = after;
        if (before == after || before.IsEmpty || _carried)
            return;
        foreach (var (module, side) in _following ?? AttachedModules(before))
            module.MoveBy(Snapping.Along(side, before, after));
    }

    private List<(ModuleForm Window, Side Side)> AttachedModules(Rectangle to) =>
        Snapping.AttachedTo(to, _modules.Values.Where(m => m.Visible).Select(m => (m, m.VisibleBounds)));

    /// <summary>
    /// The user starts dragging the MiniMon window, or one of its edges: only what's attached to it
    /// now comes along, not what it passes on the way.
    /// </summary>
    protected override void OnResizeBegin(EventArgs e)
    {
        base.OnResizeBegin(e);
        _pictures.Hurried = true;
        _following = AttachedModules(VisibleBounds);
        _dragStart = Bounds;
        _dragMouse = MouseAt();
        _draggedTop = null;
    }

    /// <summary>Where a drag takes the window, next to a module that's close and doesn't come along.</summary>
    private Rectangle DraggedTo()
    {
        var mouse = MouseAt();
        var window = new Rectangle(_dragStart.X + mouse.X - _dragMouse.X, _dragStart.Y + mouse.Y - _dragMouse.Y, Width, Height);
        var visible = VisibleBounds;
        visible.Offset(window.X - Left, window.Y - Top);
        var others = _modules.Values.Where(m => m.Visible && _following?.Exists(f => f.Window == m) != true).Select(m => m.VisibleBounds).ToList();
        var snapped = Snapping.Move(visible, others, S(10));
        window.Offset(snapped.X - visible.X, snapped.Y - visible.Y);
        return window;
    }
}
