namespace MiniMon;

/// <summary>
/// Settings → Game overlay: when it's shown, with what, and how. A game can have an overlay profile of
/// its own, which is used whenever that game is in front.
/// </summary>
internal sealed partial class MainForm
{
    /// <summary>An overlay that's in use: the one for all games, or a game's own.</summary>
    /// <param name="Program">The game's, by file name; null for the one for all.</param>
    /// <param name="Profile">The profile it's from, if it is.</param>
    private sealed record OverlayUse(string? Program, string? Profile, OverlaySetup Setup);

    private OverlayForm? _overlay;
    private OverlayUse? _gameOverlay; // the one of the game that was last in front, if it has its own
    private AppearanceForm? _overlayAppearance;
    private OverlayHost? _overlayHost; // what that changes
    private Peaks _latestPeaks;
    private readonly List<Action> _overlayItems = new(); // each sets a menu item's check mark

    /// <summary>The program in front, or that was before MiniMon was clicked, by its file name; null if it's Windows' own.</summary>
    private string? FrontProgram
    {
        get
        {
            GetWindowThreadProcessId(_fpsWindow, out uint pid);
            return pid != 0 && pid != Environment.ProcessId ? ProgramName((int)pid) : null;
        }
    }

    private (int Pid, string? Name) _programName;

    private string? ProgramName(int pid)
    {
        if (_programName.Pid != pid || _programName.Name is null)
        {
            var name = SessionRecorder.ProgramOf(pid) is string program ? Path.GetFileName(program) : null;
            _programName = (pid, name is null || name.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) ? null : name);
        }
        return _programName.Name;
    }

    /// <summary>The overlay for a program: its own, if it has one.</summary>
    private OverlayUse OverlayFor(string? program)
    {
        if (program is not null && _settings.OverlayPerGame.TryGetValue(program, out var profile))
        {
            if (_gameOverlay is { } last && last.Profile == profile && string.Equals(last.Program, program, StringComparison.OrdinalIgnoreCase))
                return last;
            try
            {
                var setup = new OverlaySetup();
                setup.Restore(Profiles.OfOverlay.Load(profile));
                _gameOverlay = new OverlayUse(program, profile, setup);
                UpdateWanted();
                return _gameOverlay;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* deleted: the one for all games */ }
        }
        return new OverlayUse(null, _settings.OverlayProfile, _settings.Overlay);
    }

    /// <summary>The one that's changed now: the one being edited, or that of the game last in front.</summary>
    private OverlayUse CurrentOverlay => _overlayHost?.Use ?? OverlayFor(FrontProgram);

    /// <summary>The overlays whose values are to be read: the one for all games, and the last game's.</summary>
    private IEnumerable<OverlaySetup> OverlaysInUse => _settings.ShowOverlay || _overlayHost is not null
        ? new[] { _settings.Overlay, _gameOverlay?.Setup, _overlayHost?.Use.Setup }.OfType<OverlaySetup>() : Array.Empty<OverlaySetup>();

    /// <summary>Shows the overlay over the window in front if it's a game, or a sample while it's being edited.</summary>
    private void UpdateOverlay(IntPtr window, int pid, float? fps)
    {
        bool editing = _overlayHost is not null;
        Rectangle? area = editing || _settings.ShowOverlay && _overlayShown ? OverlayArea(window, pid, fps) : null;
        bool sample = area is null && editing;
        if (sample)
            area = Screen.FromControl(_overlayAppearance is { Visible: true } open ? open : this).WorkingArea;
        if (area is not Rectangle where)
        {
            _overlay?.Hide();
            return;
        }
        var setup = editing ? _overlayHost!.Use.Setup : OverlayFor(ProgramName(pid)).Setup;
        _overlay ??= new OverlayForm(_scale);
        _overlay.ShowOver(where, setup, OverlayContents(setup), OverlayView(setup, sample && fps is null ? 144 : fps), _history);
    }

    private bool _overlayShown = true; // a hotkey hides it for now

    private Contents OverlayContents(OverlaySetup setup)
    {
        var graphs = setup.Look.Graphs;
        string? Name(LookColor label) => setup.Look.NameOf(label) is { Hardware: true } name
            ? name.Own.Length > 0 ? name.Own : HardwareNames.Of(label, _settings.GpuName, name.Short) : null;
        return new(setup.Readings, setup.Peaks, setup.Fps, _view.LargeMemory,
            setup.Status ? setup.Look.Messages[Math.Max(0, _view.Status - Status.Optimal)] : null, setup.Status ? _view.Status : Status.None)
        {
            Graphs = graphs.Place == GraphPlace.Off ? default : new GraphLayout(graphs.Place, graphs.Readings, graphs.Width, graphs.Height),
            Formats = setup.Look.FormatsKey,
            Names = (Name(LookColor.GpuLabel), Name(LookColor.RamLabel), Name(LookColor.CpuLabel)),
        };
    }

    /// <summary>The latest values, written and colored as the overlay's look says.</summary>
    private View OverlayView(OverlaySetup setup, float? fps)
    {
        using var style = View.Use(setup.Look);
        var view = View.From(_latest, _latestPeaks);
        Display Show(LookColor what, float? value) => Extras.Show(Extras.Of(what)!, value, null, setup.Look.FormatOf(what));
        return view with
        {
            Status = _view.Status,
            Fps = View.FpsOf(fps),
            Extra = view.Extra.With(LookColor.LowFps, Show(LookColor.LowFps, _lastLow))
                .With(LookColor.FrameTime, Show(LookColor.FrameTime, fps is > 0 and float f ? 1000 / f : null)),
        };
    }

    /// <summary>Something about the overlay changed: shows it at once, and keeps it if it isn't being tried out in its Appearance window.</summary>
    private void OverlayChanged(bool keep = true)
    {
        if (keep)
            KeepOverlay(CurrentOverlay);
        _fpsFailed &= !_settings.ShowOverlay;
        UpdateWanted();
        UpdateFps();
        SyncMenuChecks();
        _wake.Set(); // for values that weren't read until now
    }

    private void KeepOverlay(OverlayUse use)
    {
        if (use.Program is not null && use.Profile is string name)
        {
            try { Profiles.OfOverlay.Save(name, use.Setup.Snapshot()); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* it's as it is until MiniMon closes */ }
        }
        _settings.Save();
    }

    // ---- the menu --------------------------------------------------------------------------

    private ToolStripMenuItem BuildOverlayMenu()
    {
        ToolStripMenuItem Item(string text, Action click, Func<bool>? isChecked = null, bool staysOpen = false)
        {
            var item = new ToolStripMenuItem(text);
            if (staysOpen)
                item.MouseDown += (_, _) => _keepMenuOpen = true;
            item.Click += (_, _) =>
            {
                _keepMenuOpen = false;
                click();
            };
            if (isChecked is not null)
                _overlayItems.Add(() => item.Checked = isChecked());
            return item;
        }
        ToolStripItem Toggle(string text, Func<OverlaySetup, bool> get, Action<OverlaySetup, bool> set) => Item(text, () =>
        {
            var setup = CurrentOverlay.Setup;
            setup.Change(s => set(s, !get(s)));
            OverlayChanged();
            _overlayAppearance?.FillIn();
        }, () => get(CurrentOverlay.Setup), staysOpen: true);
        ToolStripItem Value(string text, Reading reading) => Toggle(text, s => (s.Readings & reading) == reading,
            (s, on) => s.Readings = on ? s.Readings | reading : s.Readings & ~reading);
        static ToolStripItem Line() => new ToolStripSeparator();

        var show = Item("Show over games", () =>
        {
            _settings.ShowOverlay = !_settings.ShowOverlay;
            _overlayShown = true;
            OverlayChanged();
        }, () => _settings.ShowOverlay);

        var shows = Submenu("Shows",
            Toggle("FPS", s => s.Fps, (s, v) => s.Fps = v), Line(),
            Value("GPU temperature", Reading.GpuTemp), Value("GPU load", Reading.GpuLoad), Value("VRAM used", Reading.GpuMemory), Value("VRAM free", Reading.GpuFree), Line(),
            Value("RAM temperature", Reading.RamTemp), Value("RAM used", Reading.RamMemory), Value("RAM free", Reading.RamFree), Line(),
            Value("CPU temperature", Reading.CpuTemp), Value("CPU load", Reading.CpuLoad), Line(),
            Toggle("Top temperatures", s => s.Peaks, (s, v) => s.Peaks = v), Toggle("Status message", s => s.Status, (s, v) => s.Status = v));
        KeepOpenWhenAsked(shows.DropDown);
        var nerdy = Submenu(Extras.Title, Extras.All.Select(e => Value(e.Name, e.Flag)).Append(Line()).Append(Value("All of it", Reading.Extra)).ToArray());
        KeepOpenWhenAsked(nerdy.DropDown);

        var corner = Submenu("Corner", OverlaySetup.Corners.Select(c => (ToolStripItem)Item(c.Name, () =>
        {
            CurrentOverlay.Setup.Corner = c.Corner;
            OverlayChanged();
            _overlayAppearance?.FillIn();
        }, () => CurrentOverlay.Setup.Corner == c.Corner)).ToArray());

        var profile = Submenu("Overlay profile", new ToolStripMenuItem("None yet")); // it needs something in it to open at all
        var appearance = Item("Appearance…", ShowOverlayAppearance);

        // Games in a window: whether, and whether the app that was in front is one.
        var windowed = Item("Also over games in a window", () =>
        {
            _settings.FpsOverlayWindowed = !_settings.FpsOverlayWindowed;
            _settings.Save();
            SyncMenuChecks();
        }, () => _settings.FpsOverlayWindowed);
        var isGame = new ToolStripMenuItem("A game");
        isGame.Click += (_, _) => MarkGame(isGame);

        var menu = Submenu("Game overlay", show, Line(), shows, nerdy, corner, appearance, profile, Line(), windowed, isGame);
        menu.DropDownOpening += (_, _) =>
        {
            ShowGameItem(isGame);
            FillOverlayProfiles(profile);
            foreach (var sync in _overlayItems) sync(); // another game may have come in front
        };
        return menu;
    }

    /// <summary>Game overlay → Profile: for the game last in front, or for all games.</summary>
    private void FillOverlayProfiles(ToolStripMenuItem menu)
    {
        string? program = _overlayHost is { } host ? host.Use.Program : FrontProgram;
        // Claude isn't a game, nor is a browser: then they're for all games.
        if (program is not null && _overlayHost is null && KnownGames.IsOrdinaryApp(program) && !KnownGames.IsGame(program, _settings) && !_settings.OverlayPerGame.ContainsKey(program))
            program = null;
        string game = program is null ? "all games" : Path.GetFileNameWithoutExtension(program).Replace("&", "&&");
        string? inUse = program is not null && _settings.OverlayPerGame.TryGetValue(program, out var own) ? own : null;
        menu.DropDownItems.Clear();
        void Add(string text, Action click, bool isChecked = false, bool enabled = true)
        {
            var item = new ToolStripMenuItem(text) { ForeColor = menu.ForeColor, Checked = isChecked, Enabled = enabled };
            item.Click += (_, _) => click();
            menu.DropDownItems.Add(item);
        }
        var names = Profiles.OfOverlay.Names();
        if (program is null)
        {
            foreach (var name in names)
                Add(name.Replace("&", "&&"), () => UseOverlayProfile(null, name), name == _settings.OverlayProfile);
            if (names.Length == 0)
                Add("None yet: save one in the overlay's Appearance", () => { }, enabled: false);
            return;
        }
        Add($"For {game}:", () => { }, enabled: false);
        Add("The same as all games", () => UseOverlayProfile(program, null), inUse is null);
        foreach (var name in names)
            Add(name.Replace("&", "&&"), () => UseOverlayProfile(program, name), name == inUse);
        if (inUse is null)
        {
            menu.DropDownItems.Add(new ToolStripSeparator());
            Add($"A new one for {game}", () => NewOverlayProfile(program));
        }
    }

    /// <summary>Uses a profile for a game, or for all that don't have their own. Null for a game: as all others.</summary>
    private void UseOverlayProfile(string? program, string? name)
    {
        // What's being changed in the overlay's Appearance and isn't saved would be gone with the overlay it's for: that's asked first.
        if (_overlayHost is { } changing && changing.Use.Program == program && _overlayAppearance is { } open && !(program is null && name is null) && !open.MayLeave())
            return;
        if (program is null)
        {
            if (name is null)
                return;
            try { _settings.Overlay.Restore(Profiles.OfOverlay.Load(name)); }
            catch (IOException) { return; } // deleted meanwhile
            _settings.OverlayProfile = name;
        }
        else if (name is null)
        {
            _settings.OverlayPerGame.Remove(program);
        }
        else
        {
            _settings.OverlayPerGame[program] = name;
        }
        _gameOverlay = null;
        _settings.Save();
        if (_overlayHost is { } host && host.Use.Program == program)
        {
            host.Use = OverlayFor(program);
            ReopenOverlayAppearance(); // what it was changing isn't in use any more
        }
        OverlayChanged(keep: false);
    }

    /// <summary>A game gets a profile of its own, which starts as the overlay it has now, and is opened to be changed.</summary>
    private void NewOverlayProfile(string program)
    {
        string name = Profiles.CleanName(Path.GetFileNameWithoutExtension(program)), free = name;
        for (int n = 2; Profiles.OfOverlay.Exists(free); n++)
            free = $"{name} {n}";
        try { Profiles.OfOverlay.Save(free, OverlayFor(program).Setup.Snapshot()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"The profile couldn't be saved.\n\n{e.Message}", "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        UseOverlayProfile(program, free);
        ShowOverlayAppearance();
    }

    // ---- its Appearance window -------------------------------------------------------------

    private void ShowOverlayAppearance()
    {
        if (_overlayAppearance is not null)
        {
            _overlayAppearance.Activate();
            return;
        }
        _overlayHost = new OverlayHost(this, OverlayFor(FrontProgram));
        OpenOverlayAppearance();
        PlaceBeside(_overlayAppearance!);
        _overlayAppearance!.Show(this);
        OverlayChanged(keep: false);
    }

    private void OpenOverlayAppearance()
    {
        var window = new AppearanceForm(_overlayHost!, _scale) { Icon = Icon, TopMost = _settings.HoverOver };
        window.FormClosed += (_, _) =>
        {
            if (_overlayAppearance != window)
                return; // another has taken its place
            (_overlayAppearance, _overlayHost) = (null, null);
            if (!_closing)
                OverlayChanged(keep: false);
        };
        _overlayAppearance = window;
    }

    private void ReopenOverlayAppearance()
    {
        if (_overlayAppearance is not { } before)
            return;
        OpenOverlayAppearance();
        _overlayAppearance.Location = before.Location;
        _overlayAppearance.Show(this);
        before.Dispose();
    }

    /// <summary>What the overlay's Appearance window changes.</summary>
    private sealed class OverlayHost : IAppearanceHost
    {
        private readonly MainForm _main;

        public OverlayUse Use { get; set; }

        public OverlayHost(MainForm main, OverlayUse use) => (_main, Use) = (main, use);

        public string Title => Use.Program is string program ? $"MiniMon overlay for {Path.GetFileNameWithoutExtension(program)}" : "MiniMon game overlay";
        public OverlaySetup? Overlay => Use.Setup;
        public Look Look => Use.Setup.Look;
        public bool Minimal => Use.Setup.Minimal;

        public void ShowLook() => _main.OverlayChanged(keep: false);
        public IEnumerable<(LookColor What, bool Divided)> DividerPlaces =>
            _main._overlay?.Readout?.OnLine().Skip(1).Select(t => (t.What, t.Divided)) ?? Enumerable.Empty<(LookColor, bool)>();

        public float ScaleOf(Part part) => _main._overlay?.Readout?.Scale ?? 1;

        public void SetDesign(bool minimal)
        {
            Use.Setup.Minimal = minimal;
            ShowLook();
            _main._overlayAppearance?.FillIn();
        }

        public (int Background, int Text) Transparency => (Use.Setup.Transparency, Use.Setup.TextTransparency);

        public void SetTransparency(int background, int text)
        {
            (Use.Setup.Transparency, Use.Setup.TextTransparency) = (background, text);
            ShowLook();
        }

        public string? HardwareName(LookColor label, bool brief) => HardwareNames.Of(label, _main._settings.GpuName, brief);
        public bool IsShown(GridItem item) => Use.Setup.Has(item);
        public void ChoosePictures() { } // it has none
        public void ArrangeBoard() { }
        public void PaintPicture(Graphics g, Rectangle area, PicturePart part) { }
        public PicturePart? Previewed { set { } }
        public void TurnModel(PicturePart part, double right, double down) { }
        public bool Animated => false;
        public Reading Extra
        {
            get => Use.Setup.Readings & Reading.Extra;
            set
            {
                Use.Setup.Change(s => s.Readings = s.Readings & ~Reading.Extra | value);
                ShowLook();
            }
        }

        public string Capture() => Use.Setup.Snapshot();
        public string CaptureProfile() => Use.Setup.Snapshot();

        public void Apply(string state)
        {
            Use.Setup.Restore(state);
            ShowLook();
            _main._overlayAppearance?.FillIn();
        }

        public Profiles Profiles => Profiles.OfOverlay;
        public string? Profile => Use.Profile;

        public void UseProfile(string? name)
        {
            // A game's own overlay is always a profile: without one, it has the same as all others.
            if (Use.Program is string program)
            {
                if (name is null)
                    _main._settings.OverlayPerGame.Remove(program);
                else
                    _main._settings.OverlayPerGame[program] = name;
                Use = Use with { Profile = name };
                _main._gameOverlay = name is null ? null : Use;
            }
            else
            {
                _main._settings.OverlayProfile = name;
                Use = Use with { Profile = name };
            }
            _main._settings.Save();
        }

        public string? Keep(bool inProfile)
        {
            string? problem = null;
            if ((inProfile || Use.Program is not null) && Use.Profile is string name)
            {
                try { Profiles.OfOverlay.Save(name, Capture()); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { problem = $"The profile \"{name}\" couldn't be saved: {e.Message}"; } // it's as it is until MiniMon closes
            }
            return _main._settings.Save() ? problem : problem ?? $"MiniMon's settings couldn't be saved: {_main._settings.SaveProblem}";
        }
    }
}
