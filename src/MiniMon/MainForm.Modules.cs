namespace MiniMon;

/// <summary>The modules: parts of MiniMon released into windows of their own (see <see cref="ModuleForm"/>).</summary>
internal sealed partial class MainForm
{
    private readonly Dictionary<ModuleId, ModuleForm> _modules = new();
    private readonly List<ToolStripMenuItem> _snapItems = new();
    private ContextMenuStrip? _moduleMenu;
    private ModuleForm? _menuModule; // the one that menu is for
    private bool _modulesOpen; // once the window has been shown
    private bool _modulesPop; // new ones are the user's doing, not those that were out already at the start
    private readonly List<ToolStripMenuItem> _physicsItems = new();

    // Modules attached to the window follow it: where it was last, and during a drag, which those are.
    private Rectangle _followed;
    private List<(ModuleForm Window, Side Side)>? _following;
    private Rectangle _dragStart;
    private Point _dragMouse;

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
        int shown = Modules.Mask(Modules.Shown(id));
        foreach (var other in _settings.Look.Released)
        {
            if (other != id && !Modules.IsComponent(other))
                shown &= ~Modules.Mask(Modules.Taken(other));
        }
        return ReadoutContents with { Without = ~shown };
    }

    /// <summary>What's no longer shown in the MiniMon window.</summary>
    private int ReleasedItems => Modules.Mask(_settings.Look.Released.SelectMany(Modules.Taken));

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
            var snap = new ToolStripMenuItem("Snappy modules");
            snap.Click += (_, _) => SetSnap(!_settings.SnapModules);
            _snapItems.Add(snap);
            var appearance = new ToolStripMenuItem("Appearance…");
            appearance.Click += (_, _) => ShowAppearance();
            _moduleMenu.Items.AddRange(new ToolStripItem[] { back, all, new ToolStripSeparator(), snap, appearance });
        }
        _menuModule = module;
        StyleMenu(_moduleMenu, _minimal ? new DarkMenuRenderer() : new ToolStripSystemRenderer(), _minimal ? Palette.Dark.Normal : Color.Black);
        SyncMenuChecks();
        _moduleMenu.Show(Cursor.Position);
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

    internal IReadOnlyCollection<Rectangle> SnapTargets(ModuleForm except) =>
        _modules.Values.Where(m => m != except && m.Visible).Select(m => m.VisibleBounds).Append(VisibleBounds).ToList();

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
    internal void ModulePlaced()
    {
        RememberPlaces();
        _settings.Save();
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
        if (before == after || before.IsEmpty)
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
        _following = AttachedModules(VisibleBounds);
        _dragStart = Bounds;
        _dragMouse = MouseAt();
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
