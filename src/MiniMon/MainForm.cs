using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// The whole UI: a small resizable window with a three-row readout (GPU, CPU, RAM) painted with plain
/// GDI text that scales with the window, in one of two designs with the same functions:
/// <list type="bullet">
/// <item>Classic: gray, with a title line holding "MiniMon", the Settings menu and ×.</item>
/// <item>Minimal: dark, no title line at all, only a gear for the same Settings menu.</item>
/// </list>
/// Sensors are read on a low-priority background thread every 2 s; the window only repaints when a
/// displayed value actually changes.
/// </summary>
internal sealed partial class MainForm : Form, IAppearanceHost
{
    private const int PollIntervalMs = 2000;
    private const float MinZoom = 0.75f; // smallest text relative to the default size

    // Bump when the window's layout changes, so a window size saved for the old layout isn't reused
    // (see AppSettings.LayoutVersion). 2 = free-memory column added, 3 = process list button added,
    // 4 = that button moved out below the window and the gear column narrowed, 5 = tighter margins.
    // Sizes saved for 3 and later are converted (see ChromeFor).
    private const int LayoutVersion = 5;

    // Overheat warning panels: each is this share of the window's normal width.
    private const float HeatPanelShare = 0.2f;

    // Title line colors (classic design), matching the standard Windows 11 light title bar.
    private static readonly Color TitleBack = Color.FromArgb(0xF3, 0xF3, 0xF3);
    private static readonly Color TitleInactiveText = Color.FromArgb(0x8A, 0x8A, 0x8A);
    private static readonly Color CloseHotBack = Color.FromArgb(0xC4, 0x2B, 0x1C);

    // Gear (minimal design).
    private static readonly Color GearColor = Color.FromArgb(0x80, 0x80, 0x80);
    private static readonly Color GearHotColor = Color.FromArgb(0xE6, 0xE6, 0xE6);
    private static readonly Color DarkBorder = Color.FromArgb(0x3A, 0x3A, 0x3A);

    private readonly int _titleTextWidth;
    private bool _active = true;
    private bool _closeHot;
    private bool _gearHot;
    private readonly ProcessTab _tab;
    private AppearanceForm? _appearance; // while it's open
    private readonly SearchTab _search;
    private bool _minimal;

    // Process list: the thin button below the readout opens it; the sensor thread samples processes
    // only while it is open (_processesOpen) and is woken early (_wake) when it opens or a process ends.
    private readonly ProcessPanel _processPanel;
    private readonly List<ToolStripMenuItem> _processItems = new();
    private volatile bool _processesOpen;
    private readonly AutoResetEvent _wake = new(false);

    // Overheat warning panels beside the readout, and how much width they add on each side.
    private sealed class HeatPanel
    {
        public required string Label;
        public int Temp;
        public string Ago = ""; // no reading just now: it's the last there was, and this is how long ago (see HotSpot.Ago)
        public required int Width;
        public required bool OnLeft;
    }
    private readonly List<HeatPanel> _heat = new();
    private int _heatLeft, _heatRight;
    private Font? _heatFont;
    private int _heatFontKey;

    private readonly float _scale;
    private readonly Font _menuFont;
    private Font _gearFont;
    private int _gearSize;
    private readonly Font _smallFont; // labels on the overheat panels
    private readonly MenuStrip _menu;
    private readonly ContextMenuStrip _gearMenu;
    private long _gearMenuClosedByClick = long.MinValue / 2;
    // Readout sizes at the default and the smallest text size, for the table and for the one-line
    // layout (see MeasureReadouts).
    private List<Way> _ways = new(); // to arrange what's shown, measured (see MeasureReadouts)
    private Way? _way; // the one the readout is in
    private int _startHeight; // window height to apply once the window exists
    private bool _switchingDesign; // the window is between two designs: don't refit the text yet
    private readonly AppSettings _settings;
    private readonly List<ToolStripMenuItem> _hoverItems = new();
    private readonly List<(ToolStripMenuItem Item, int Hours)> _peakItems = new();
    private readonly List<(ToolStripMenuItem Item, Reading Reading)> _readingItems = new();
    private bool _keepMenuOpen; // the item being clicked shouldn't close the menu
    private readonly LayeredSurface _surface = new();
    private bool _drawingScheduled;
    private StatusTracker _status = new(); // used by the sensor thread only
    private readonly List<ToolStripMenuItem> _showStatusItems = new();
    private readonly List<ToolStripMenuItem> _showPeaksItems = new();
    private readonly List<ToolStripMenuItem> _showFpsItems = new();
    private readonly System.Windows.Forms.Timer _fpsTimer = new() { Interval = 500 };
    private FpsMeter? _fpsMeter;
    private bool _fpsFailed;
    private IntPtr _fpsWindow; // the last window in front that isn't MiniMon's
    private Display _fpsDisplay = Display.Blank, _lowDisplay, _frameDisplay;
    private volatile int _peakHours; // read by the sensor thread on each poll
    private readonly ManualResetEvent _stop = new(false);
    private Thread? _worker;

    private Readout _readout;
    private bool _closing; // set when the window is being disposed: no more layout or painting
    private float _readoutScale;
    private Point _readoutOrigin;
    private View _view = View.Empty;

    public MainForm()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

        _scale = DeviceDpi / 96f;
        _settings = AppSettings.Load();
        _pictures = new HardwarePictures(_settings);
        _pictures.Changed += PicturesChanged;
        RememberMissing();
        _alerts = new SoundAlerts(_settings, Sounds.Play);
        _settings.Look.BackgroundHidden = _settings.Transparency >= AppSettings.MaxTransparency;
        _graphHover = new GraphHover(this, p => _readout!.GraphsAt(p - (Size)_readoutOrigin)
            .Select(graph => (graph.What, new Rectangle(graph.Area.Location + (Size)_readoutOrigin, graph.Area.Size))).ToList(), _history, _settings.Look, HardwareOf) { Hint = p => BoardHint(p) ?? CpuTempHint(p) };
        _peakHours = _settings.PeakHours;

        Text = "MiniMon";
        // A normal window, not a tool window: tool windows never get a taskbar button or an
        // Alt+Tab entry, which makes MiniMon impossible to find when it opens behind a game.
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = false;
        MinimizeBox = false; // only ×, like the classic utility look
        ShowInTaskbar = true;
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); }
        catch { /* default icon */ }
        AutoScaleMode = AutoScaleMode.None;

        // The same Settings menu in three places: in the title line (classic), behind the gear
        // (minimal), and on right-click (both). All copies always show the same state.
        _menuFont = new Font("Segoe UI", 12f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _gearSize = _settings.Look.Gear.Size;
        _gearFont = NewGearFont();
        _smallFont = new Font("Tahoma", 11f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        View.Fahrenheit = _settings.Fahrenheit;
        var settingsMenu = new ToolStripMenuItem("Settings");
        settingsMenu.DropDownItems.AddRange(BuildSettingsItems());
        KeepOpenWhenAsked(settingsMenu.DropDown);
        _menu = new MenuStrip
        {
            Renderer = new BorderlessMenuRenderer(),
            BackColor = TitleBack,
            Font = _menuFont,
            Dock = DockStyle.None,
            AutoSize = true,
            Padding = Padding.Empty,
        };
        _menu.Items.Add(settingsMenu);
        MainMenuStrip = _menu;
        Controls.Add(_menu);
        _titleTextWidth = TextRenderer.MeasureText(Text, _menuFont, Size.Empty, TextFormatFlags.NoPadding).Width;
        _menu.Location = new Point(TitleTextX + _titleTextWidth + S(10), (S(30) - _menu.PreferredSize.Height) / 2);

        _gearMenu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true, Font = _menuFont };
        _gearMenu.Items.AddRange(BuildSettingsItems());
        KeepOpenWhenAsked(_gearMenu);
        // Clicking the gear while the menu is open closes it: the press closes the menu, so the
        // release that follows mustn't open it again.
        _gearMenu.Closed += (_, e) =>
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.AppClicked && GearButton.Contains(PointToClient(Cursor.Position)))
                _gearMenuClosedByClick = Environment.TickCount64;
        };
        var context = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true, Font = _menuFont };
        context.Items.AddRange(BuildSettingsItems());
        KeepOpenWhenAsked(context);
        ContextMenuStrip = context;

        _processPanel = new ProcessPanel(_scale, _settings.ProcessSort, _settings.ProcessSortDescending) { Visible = false };
        _processPanel.SortChanged += () =>
        {
            _settings.ProcessSort = _processPanel.Sort;
            _settings.ProcessSortDescending = _processPanel.Descending;
            _settings.Save();
        };
        _processPanel.RefreshRequested += () => _wake.Set();
        _processPanel.Invalidated += (_, _) => ScheduleDrawing();
        Controls.Add(_processPanel);
        _processesOpen = _settings.ProcessesEnabled && _settings.ProcessesOpen;
        _tab = new ProcessTab(_scale);
        _tab.Toggle += () => SetProcessListOpen(!_processesOpen);
        _search = new SearchTab(_scale);
        _search.SearchChanged += text => _processPanel.Filter = text;

        // Default size fits the readout at its normal text size; the window can be resized from
        // there and the text follows (see LayoutReadout).
        _view = _view with { Status = _settings.SizeStatus };
        _readout = new Readout(_scale, oneLine: false, ReadoutContents, _settings.Look);
        _readoutScale = _scale;
        MeasureReadouts();
        TakeLimits();
        _tab.SetColor(_settings.Look[LookColor.Arrow]);
        _tab.SetShape(_settings.Look.Arrow);
        ApplyDesign(_settings.Minimal, fitWindow: true);
        if (_settings.Size is Size savedSize && _settings.LayoutVersion is >= 3 and <= LayoutVersion)
        {
            // From an older layout: swap its margins for the current ones, so the text stays the same size.
            Size before = ChromeFor(_settings.LayoutVersion), now = ChromeFor(LayoutVersion);
            savedSize = new Size(savedSize.Width - S(before.Width - now.Width), savedSize.Height - S(before.Height - now.Height));
            // The saved size is without the process list; add it back if the list was open.
            int listHeight = _processesOpen ? ProcessPanelHeight : 0;
            Size = new Size(Math.Max(savedSize.Width, MinimumSize.Width), Math.Max(savedSize.Height + listHeight, MinimumSize.Height));
            if (Height > savedSize.Height + listHeight)
                _startHeight = savedSize.Height + listHeight; // a low one-line window: see SetBoundsCore
        }

        ApplyHoverOver();
        if (_settings.Location is Point saved && IsOnScreen(saved))
        {
            StartPosition = FormStartPosition.Manual;
            // The saved place is the readout's.
            _listAbove = BelongsAbove(new Rectangle(saved, new Size(Width, Height - ListHeight)));
            Location = new Point(saved.X, saved.Y - ListAbove);
        }
        else
        {
            StartPosition = FormStartPosition.WindowsDefaultLocation;
        }
        LayoutReadout();

        _fpsTimer.Tick += (_, _) => TickFps();
        _boardTimer.Tick += (_, _) => MoveBoard();
        _modelTimer.Tick += (_, _) => MoveModels();
        UpdateWanted();
        UpdateFps();
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    // Title line geometry (classic): icon, "MiniMon", the Settings menu, and × at the right edge.
    private int TitleHeight => _minimal ? 0 : S(30);
    private int TitleTextX => S(34);
    private Rectangle CloseButton => new(ClientSize.Width - S(46), 0, S(46), TitleHeight);

    // The window's normal content sits between the overheat panels, if any are showing.
    private int ContentLeft => Around.Left + _heatLeft;
    private int ContentRight => ClientSize.Width - Around.Right - _heatRight;

    /// <summary>The room around all that for the background and the frame, where the user has made those larger.</summary>
    private Edges Around => Chrome.Around(_settings.Look, _minimal, _scale);
    private Edges _around; // what the window's size has room for now

    // Gear (minimal): a small square in the top-right corner, with its own column so it never
    // overlaps the table.
    private int GearBox => S(_gearSize + 4);

    private Font NewGearFont() => new("Segoe UI Symbol", _gearSize * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

    /// <summary>The Settings button is there: the Minimal design, and a type that's not None (a right-click does the same).</summary>
    private bool HasGear => _minimal && _settings.Look.Gear.Type != GearType.None;

    private int GearColumn => HasGear ? GearBox + S(2) : 0;
    private Rectangle GearButton
    {
        get
        {
            if (!HasGear)
                return Rectangle.Empty;
            int x = ContentRight - S(4) - GearBox, y = Around.Top + ListAbove + (_readout.OneLine ? Math.Max(0, (ClientSize.Height - Around.Top - Around.Bottom - ListHeight - GearBox) / 2) : S(4));
            // Where the user has moved it, but never out of reach.
            var move = _settings.Look.GearMove;
            return new Rectangle(Math.Clamp(x + S(move.X), 0, Math.Max(0, ClientSize.Width - GearBox)), Math.Clamp(y + S(move.Y), 0, Math.Max(0, ClientSize.Height - GearBox)), GearBox, GearBox);
        }
    }

    // Space around the readout: side margins, gap below the title line, bottom margin.
    private int PadX => S(8);
    private int PadTop => S(7);
    private int PadBottom => S(7);

    /// <summary>
    /// The space a window of the given layout version adds around the readout (unscaled), so a size
    /// saved for an older layout can be converted and the text keeps its size.
    /// </summary>
    private Size ChromeFor(int layout) => layout switch
    {
        3 => new(24 + (_minimal ? 32 : 0), 10 + (ProcessesEnabled ? 16 : 11)), // button strip in the window
        4 => new(24 + (_minimal ? 20 : 0), 10 + 11),                            // button moved out, gear column narrowed
        _ => new(16 + (_minimal ? 20 : 0), 7 + 7),                              // 5: tighter margins
    };

    // Process list: it opens at the bottom of the window, and its button is a tab just below the window;
    // or at the top and above, when there's no room below on the screen.
    private bool ProcessesEnabled => _settings.ProcessesEnabled;
    private int ProcessPanelHeight => S(188);
    private int ListHeight => _processesOpen ? ProcessPanelHeight : 0;
    private int ListAbove => _listAbove ? ListHeight : 0;
    private int ListBelow => _listAbove ? 0 : ListHeight;
    private bool _listAbove;

    /// <summary>The window's bounds without the open list: where the readout is.</summary>
    private Rectangle BoundsWithoutList => new(Left, Top + ListAbove, Width, Height - ListHeight);

    /// <summary>And without what's beside it: the window as it's kept in the settings.</summary>
    private Rectangle WindowNow => new(Left + _heatLeft, Top + ListAbove, Width - _heatLeft - _heatRight, Height - ListHeight);

    /// <summary>Whether the list goes above a window: there's no room for it below, and more above.</summary>
    private bool BelongsAbove(Rectangle window)
    {
        var screen = Screen.FromRectangle(window).WorkingArea;
        int below = screen.Bottom - window.Bottom, above = window.Top - screen.Top;
        return below < ProcessPanelHeight + _search.TabSize.Height && above > below;
    }

    private Size ClientSizeFor(Size readout) => new(
        Around.Left + _heatLeft + PadX * 2 + GearBalance + readout.Width + GearColumn + _heatRight + Around.Right,
        TitleHeight + Around.Top + Math.Max(PadTop + readout.Height + PadBottom, HasGear ? GearBox + S(4) : 0) + ListHeight + Around.Bottom);

    /// <summary>As much room to the left as the gear has to the right, for a design with a middle.</summary>
    private int GearBalance => _settings.Look.Grid is { On: true, Balanced: true } ? GearColumn : 0;

    private Rectangle ReadoutArea =>
        Rectangle.FromLTRB(ContentLeft + PadX + GearBalance, TitleHeight + Around.Top + ListAbove + PadTop, ContentRight - PadX - GearColumn,
                           ClientSize.Height - Around.Bottom - ListBelow - PadBottom);

    /// <summary>The colors in effect: the design's, with the user's own (see <see cref="Look"/>).</summary>
    private Palette Palette => _palette;
    private Palette _palette = Palette.Dark;

    private bool IsOnScreen(Point location)
    {
        // Require the top of the window to be on some monitor, so a removed display can't hide it.
        var top = new Rectangle(location.X, location.Y + Around.Top, Width, S(20)); // what's above is mostly empty
        return Screen.AllScreens.Any(s => s.Bounds.IntersectsWith(top));
    }

    // ---- settings menu ---------------------------------------------------------------------

    /// <summary>One copy of the Settings menu: Hover over, Top temp (period), Appearance, Exit and so on.</summary>
    private ToolStripItem[] BuildSettingsItems()
    {
        var hover = new ToolStripMenuItem("Hover over");
        hover.Click += (_, _) => SetHoverOver(!_settings.HoverOver);
        _hoverItems.Add(hover);

        var snap = new ToolStripMenuItem("Snappy modules");
        snap.Click += (_, _) => SetSnap(!_settings.SnapModules);
        _snapItems.Add(snap);

        var physics = new ToolStripMenuItem("Module physics");
        physics.Click += (_, _) => SetPhysics(!_settings.ModulePhysics);
        _physicsItems.Add(physics);

        var sounds = new ToolStripMenuItem("Sound alerts…");
        sounds.Click += (_, _) => ShowSoundAlerts();

        var games = new ToolStripMenuItem("Game sessions…");
        games.Click += (_, _) => ShowSessions();

        var minimize = new ToolStripMenuItem("Minimize to tray");
        minimize.Click += (_, _) => MinimizeToTray();

        var topTemp = new ToolStripMenuItem("Top temp");
        var showPeaks = new ToolStripMenuItem("Show top temp");
        showPeaks.Click += (_, _) => SetShowPeaks(!_settings.ShowPeaks);
        _showPeaksItems.Add(showPeaks);
        topTemp.DropDownItems.Add(showPeaks);
        topTemp.DropDownItems.Add(new ToolStripSeparator());
        foreach (int hours in AppSettings.PeakHourChoices)
        {
            var choice = new ToolStripMenuItem($"Last {hours}h");
            choice.Click += (_, _) => SetPeakHours(hours);
            _peakItems.Add((choice, hours));
            topTemp.DropDownItems.Add(choice);
        }
        if (topTemp.DropDown is ToolStripDropDownMenu topTempMenu)
        {
            topTempMenu.ShowImageMargin = false;
            topTempMenu.ShowCheckMargin = true;
        }

        // Each reading can be hidden. The menu stays open, to change several in a row.
        var readings = new ToolStripMenuItem("Readings");
        foreach (var (reading, label) in new[]
        {
            (Reading.GpuTemp, "GPU temperature"), (Reading.GpuLoad, "GPU load"), (Reading.GpuMemory, "VRAM used"), (Reading.GpuFree, "VRAM free"),
            (Reading.None, ""),
            (Reading.RamTemp, "RAM temperature"), (Reading.RamMemory, "RAM used"), (Reading.RamFree, "RAM free"),
            (Reading.None, ""),
            (Reading.CpuTemp, "CPU temperature"), (Reading.CpuLoad, "CPU load"),
        })
        {
            if (reading == Reading.None)
            {
                readings.DropDownItems.Add(new ToolStripSeparator());
                continue;
            }
            var choice = new ToolStripMenuItem(label);
            choice.MouseDown += (_, _) => _keepMenuOpen = true;
            choice.Click += (_, _) =>
            {
                _keepMenuOpen = false;
                SetShown(reading, (_settings.Hidden & reading) != 0);
            };
            _readingItems.Add((choice, reading));
            readings.DropDownItems.Add(choice);
        }
        if (readings.DropDown is ToolStripDropDownMenu readingsMenu)
        {
            readingsMenu.ShowImageMargin = false;
            readingsMenu.ShowCheckMargin = true;
        }
        KeepOpenWhenAsked(readings.DropDown);

        var nerdy = BuildExtrasMenu(() => ShownExtras, on => ShownExtras = on);

        var unit = new ToolStripMenuItem("Temperature unit");
        foreach (var (fahrenheit, label) in new[] { (false, "Celsius (°C)"), (true, "Fahrenheit (°F)") })
        {
            var choice = new ToolStripMenuItem(label);
            choice.Click += (_, _) => SetFahrenheit(fahrenheit);
            _unitItems.Add((choice, fahrenheit));
            unit.DropDownItems.Add(choice);
        }
        if (unit.DropDown is ToolStripDropDownMenu unitMenu)
        {
            unitMenu.ShowImageMargin = false;
            unitMenu.ShowCheckMargin = true;
        }

        var processes = new ToolStripMenuItem("Process list");
        processes.Click += (_, _) => SetProcessesEnabled(!_settings.ProcessesEnabled);
        _processItems.Add(processes);

        var showFps = new ToolStripMenuItem("Show FPS");
        showFps.Click += (_, _) => SetShowFps(!_settings.ShowFps);
        _showFpsItems.Add(showFps);

        var showStatus = new ToolStripMenuItem("Status message");
        showStatus.Click += (_, _) => SetShowStatus(!_settings.ShowStatus);
        _showStatusItems.Add(showStatus);

        var overlay = BuildOverlayMenu();

        var hotkeys = new ToolStripMenuItem("Hotkeys…");
        hotkeys.Click += (_, _) => ShowHotkeys();

        var exit = new ToolStripMenuItem("Exit");
        exit.Click += (_, _) => Close();

        var appearance = new ToolStripMenuItem("Appearance…");
        appearance.Click += (_, _) => ShowAppearance();

        var pictures = new ToolStripMenuItem("Hardware pictures…") { ToolTipText = "The photos MiniMon has found of your hardware: pick others,\nuse your own, or turn them off." };
        pictures.Click += (_, _) => ShowPictures();

        var board = new ToolStripMenuItem("Motherboard settings…") { ToolTipText = "Move each part to where it sits on your motherboard, choose what's shown on it\nand how large, and name your fans." };
        board.Click += (_, _) => ShowBoard();
        _boardItems.Add(board);

        var profiles = new ToolStripMenuItem("Profiles");
        FillProfiles(profiles); // it needs something in it to open at all
        profiles.DropDownOpening += (_, _) => FillProfiles(profiles);
        if (profiles.DropDown is ToolStripDropDownMenu profilesMenu)
        {
            profilesMenu.ShowImageMargin = true; // for their pictures
            profilesMenu.ImageScalingSize = new Size(S(46), S(20));
            profilesMenu.ShowCheckMargin = true;
        }

        var advanced = new ToolStripMenuItem("Advanced MiniMon") { ToolTipText = "Everything MiniMon can do, in this menu. Off, it has the profiles and the basics." };
        advanced.Click += (_, _) => SetAdvanced(!_settings.Advanced, advanced.Owner);
        _advancedChecks.Add(advanced);

        // Only in the menu when it's the advanced one. The rest are the basics.
        ToolStripItem Advanced(ToolStripItem item)
        {
            _advancedItems.Add(item);
            return item;
        }
        return BuildCpuTempItems().Concat(new ToolStripItem?[]
        {
            // how it looks
            profiles, pictures, board, Advanced(appearance),
            new ToolStripSeparator(),
            // what's shown
            readings, Advanced(nerdy), Advanced(topTemp), showFps, showStatus, processes, unit,
            new ToolStripSeparator(),
            Advanced(overlay), Advanced(games), Advanced(sounds),
            Advanced(new ToolStripSeparator()),
            // how its windows behave
            hover, Advanced(BuildLockItem()), Advanced(snap), Advanced(physics), Advanced(hotkeys),
            Advanced(new ToolStripSeparator()),
            Advanced(BuildLoggingMenu()), Advanced(BuildTrayMenu()),
            new ToolStripSeparator(),
            advanced,
            new ToolStripSeparator(),
            BuildUpdateItem(), Environment.Version < DotNet.StillFixed ? BuildDotNetItem() : null, minimize, exit,
        }.OfType<ToolStripItem>()).ToArray();
    }

    private readonly List<ToolStripItem> _advancedItems = new();
    private readonly List<ToolStripItem> _boardItems = new();
    private readonly List<ToolStripMenuItem> _advancedChecks = new();

    /// <summary>Settings → Advanced MiniMon: the whole menu, or just the basics. What's been set up stays as it is.</summary>
    /// <param name="menu">The menu it was clicked in: it opens again, to see what changed.</param>
    private void SetAdvanced(bool on, ToolStrip? menu)
    {
        _settings.Advanced = on;
        _settings.Save();
        SyncMenuChecks();
        BeginInvoke(() =>
        {
            if (menu is ToolStripDropDown { OwnerItem: ToolStripMenuItem title })
                title.ShowDropDown();
            else if (menu is ToolStripDropDown dropDown)
                dropDown.Show(Cursor.Position);
        });
    }

    /// <summary>Menus close when an item in them, or in a submenu, is clicked, unless that item asked them not to.</summary>
    private void KeepOpenWhenAsked(ToolStripDropDown menu) => menu.Closing += (_, e) =>
    {
        if (_keepMenuOpen && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked)
            e.Cancel = true;
    };

    /// <summary>Settings → Readings: shows or hides one reading. The last one left can't be hidden.</summary>
    private void SetShown(Reading reading, bool on)
    {
        var hidden = on ? _settings.Hidden & ~reading : _settings.Hidden | reading;
        if (hidden == Reading.All)
            return;
        _settings.Hidden = hidden;
        if (on && Enum.TryParse<GridItem>(reading.ToString(), out var item))
            GiveRoom(item);
        _settings.Save();
        SyncMenuChecks();
        ReadoutChanged();
    }

    private void SyncMenuChecks()
    {
        foreach (var (item, reading) in _readingItems) item.Checked = (_settings.Hidden & reading) == 0;
        foreach (var sync in _extraItems) sync();
        foreach (var (item, fahrenheit) in _unitItems) item.Checked = fahrenheit == _settings.Fahrenheit;
        foreach (var item in _advancedItems) item.Available = _settings.Advanced;
        foreach (var item in _advancedChecks) item.Checked = _settings.Advanced;
        foreach (var item in _hoverItems) item.Checked = _settings.HoverOver;
        foreach (var item in _snapItems) item.Checked = _settings.SnapModules;
        foreach (var item in _physicsItems) item.Checked = _settings.ModulePhysics;
        foreach (var (start, stop) in _logItems)
        {
            start.Checked = _log is not null;
            start.Text = _log is null ? "Start logging" : $"Logging since {_log.Started:HH:mm}";
            stop.Enabled = _log is not null;
        }
        foreach (var (always, temperature, load) in _trayItems)
            (always.Checked, temperature.Checked, load.Checked) = (_settings.TrayIcon, !_settings.TrayShowsLoad, _settings.TrayShowsLoad);
        foreach (var item in _processItems) item.Checked = _settings.ProcessesEnabled;
        foreach (var item in _showStatusItems) item.Checked = _settings.ShowStatus;
        foreach (var item in _showFpsItems) item.Checked = _settings.ShowFps;
        foreach (var sync in _overlayItems) sync();
        foreach (var item in _lockItems) item.Checked = _settings.Locked;
        foreach (var item in _boardItems) item.Available = IsLive;
        foreach (var item in _showPeaksItems) item.Checked = _settings.ShowPeaks;
        foreach (var (item, hours) in _peakItems) item.Checked = hours == _settings.PeakHours;
    }

    /// <summary>How see-through the background and the text are (minimal design), in percent.</summary>
    private void SetTransparency(int background, int text)
    {
        _settings.Transparency = background;
        _settings.TextTransparency = text;
        bool hidden = background >= AppSettings.MaxTransparency;
        if (hidden == _settings.Look.BackgroundHidden)
        {
            ApplyTransparency();
            return;
        }
        // Colors that follow the background's no longer do, or do again.
        _settings.Look.BackgroundHidden = hidden;
        ApplyLook();
    }

    internal double BackgroundOpacity => 1 - _settings.Transparency / 100.0;
    internal double TextOpacity => 1 - _settings.TextTransparency / 100.0;

    /// <summary>Whether anything is see-through: then the window is drawn by <see cref="DrawSeeThrough"/>. The classic design is always solid.</summary>
    private bool SeeThrough => _minimal && (_settings.Transparency > 0 || _settings.TextTransparency > 0 || !Chrome.Fills(_settings.Look, _minimal, _scale) || BoardMoves || ModelsMove);

    /// <summary>Makes the window's background and text as see-through as chosen.</summary>
    private void ApplyTransparency()
    {
        // The search field is a real text box, which can't be drawn pixel by pixel: it fades as a whole, not beyond reading.
        _search.Opacity = _minimal ? Math.Max(0.5, BackgroundOpacity) : 1;
        if (!IsHandleCreated)
            return;
        bool changed = WindowLayer.Apply(Handle, SeeThrough, _settings.Locked);
        if (changed)
            ApplyDwmFrame();
        if (SeeThrough)
            DrawSeeThrough();
        else
        {
            _surface.Moving = null;
            if (changed)
                Invalidate(invalidateChildren: true);
        }
        WatchBehind();
        RefreshModules();
    }

    /// <summary>Draws the whole window, pixel by pixel see-through.</summary>
    private void DrawSeeThrough()
    {
        _drawingScheduled = false;
        if (_closing || !SeeThrough || !IsHandleCreated || WindowState == FormWindowState.Minimized)
            return;
        // The list is small plain text: it needs some background of its own to be read over anything.
        const double enough = 0.6;
        var background = Chrome.Background(_settings.Look, _minimal, _scale, ClientSize);
        int radius = _settings.Look.Rounded ? S(8) : 0;
        void PaintBacking(Graphics g)
        {
            if (!_processPanel.Visible || BackgroundOpacity >= enough)
                return;
            using var backing = new SolidBrush(Color.FromArgb((int)Math.Round(255 * (1 - (1 - enough) / (1 - BackgroundOpacity))), Palette.Background));
            using var inside = Chrome.Rounded(background, radius);
            g.SetClip(inside);
            g.FillRectangle(backing, _processPanel.Bounds);
            g.ResetClip();
        }
        // Windows doesn't show controls on a window drawn this way (they still work): draw the list, too.
        void PaintTextAndList(Graphics g)
        {
            PaintText(g);
            if (!_processPanel.Visible)
                return;
            g.TranslateTransform(_processPanel.Left, _processPanel.Top);
            _processPanel.PaintOn(g);
            g.ResetTransform();
        }
        var layers = new (double, Action<Graphics>)[] { (1, g => { PaintBacking(g); PaintBoxes(g); }), (TextOpacity, PaintTextAndList), (1, PaintGearAndFrame) };
        if (TextOpacity >= 1) // all the same: one layer will do
            layers = new (double, Action<Graphics>)[] { (1, g => { PaintBacking(g); PaintBoxes(g); PaintTextAndList(g); PaintGearAndFrame(g); }) };
        _surface.Moving = BoardMoves || ModelsMove ? DrawMotion : null;
        _surface.Show(Handle, ClientSize, background, Palette.Background, BackgroundOpacity, radius, layers);
        UpdateBoardMotion();
        UpdateModelMotion();
    }

    /// <summary>Something changed in a see-through window, which Windows doesn't ask to be painted: draw it soon.</summary>
    private void ScheduleDrawing()
    {
        if (_drawingScheduled || !SeeThrough || !IsHandleCreated || _closing)
            return;
        _drawingScheduled = true;
        BeginInvoke(DrawSeeThrough);
    }

    protected override void OnInvalidated(InvalidateEventArgs e)
    {
        base.OnInvalidated(e);
        ScheduleDrawing();
    }

    /// <summary>Settings → Status message: one that sums up how the PC is doing.</summary>
    private void SetShowStatus(bool on)
    {
        _settings.ShowStatus = on;
        GiveRoom(GridItem.Status);
        _settings.Save();
        SyncMenuChecks();
        ReadoutChanged();
    }

    /// <summary>
    /// Settings → Top temp → Show top temp: with it off the readout has no peaks, and gets narrower.
    /// They're still recorded, so turning it on again shows the whole period.
    /// </summary>
    private void SetShowPeaks(bool on)
    {
        _settings.ShowPeaks = on;
        _settings.Save();
        SyncMenuChecks();
        ReadoutChanged();
    }

    private readonly List<(ToolStripMenuItem Item, bool Fahrenheit)> _unitItems = new();

    /// <summary>Settings → Temperature unit. Values get their unit when they're read: read them again.</summary>
    private void SetFahrenheit(bool on)
    {
        _settings.Fahrenheit = View.Fahrenheit = on;
        _settings.Save();
        SyncMenuChecks();
        _wake.Set();
        Invalidate();
    }

    /// <summary>Period for the "(…°C top)" peak; the next poll (within 2 s) shows it. Picking one also shows the peaks.</summary>
    private void SetPeakHours(int hours)
    {
        _settings.PeakHours = hours;
        _settings.Save();
        _peakHours = hours;
        SyncMenuChecks();
        if (!_settings.ShowPeaks)
            SetShowPeaks(true);
    }

    // ---- FPS -------------------------------------------------------------------------------

    /// <summary>Settings → Show FPS: the app in front's frame rate, next to CPU.</summary>
    private void SetShowFps(bool on)
    {
        _settings.ShowFps = on;
        GiveRoom(GridItem.Fps);
        _settings.Save();
        _fpsFailed = false; // turning it on again retries a frame counter that couldn't start
        UpdateFps();
        SyncMenuChecks();
        ReadoutChanged();
    }

    /// <summary>
    /// Starts the frame counter and its twice-a-second update while the readout or the overlay
    /// shows FPS, and stops both (ending the trace session) when neither does, so FPS costs
    /// nothing while it's off.
    /// </summary>
    private void UpdateFps()
    {
        bool wanted = _settings.ShowFps || _settings.ShowOverlay || _overlayHost is not null || _session is not null || (_settings.Nerdy & Extras.FromFrames) != 0;
        if (wanted && _fpsMeter is null && !_fpsFailed)
        {
            _fpsMeter = FpsMeter.TryStart(out _);
            _fpsFailed = _fpsMeter is null; // usually: not running as administrator; shows "— FPS"
        }
        if (wanted)
        {
            _fpsTimer.Start();
            TickFps();
        }
        else
        {
            _fpsTimer.Stop();
            _fpsMeter?.Dispose();
            _fpsMeter = null;
            _overlay?.Hide();
            _lastFps = _lastLow = null;
            SetFpsDisplay(Display.Blank);
        }
    }

    private void TickFps()
    {
        // The app in front, or the one that was before MiniMon itself was clicked.
        var window = GetForegroundWindow();
        GetWindowThreadProcessId(window, out uint pid);
        if (pid != 0 && pid != Environment.ProcessId)
            _fpsWindow = window;
        else
            window = _fpsWindow;
        GetWindowThreadProcessId(window, out pid);
        float? fps = pid != 0 ? _fpsMeter?.FpsOfApp((int)pid) : null;
        _lastFps = fps;
        bool frames = FramesShown;
        _lastLow = frames ? _fpsMeter?.LowFps() : null;
        if (frames && _fpsMeter is not null)
            _history.AddFrames(fps, _lastLow, _fpsMeter.TakeSlowest());
        if (_session is not null && pid == _session.ProcessId)
            _session.AddFps(fps);

        SetFpsDisplay(_settings.ShowFps ? View.FpsOf(fps) : Display.Blank);

        UpdateOverlay(window, (int)pid, fps);
    }

    private float? _lastFps, _lastLow; // of the app in front, if frames are counted

    private void SetFpsDisplay(Display fps)
    {
        Display Show(LookColor what, float? value) => Extras.Show(Extras.Of(what)!, value, null, _settings.Look.FormatOf(what));
        var (low, frame) = (Show(LookColor.LowFps, _lastLow), Show(LookColor.FrameTime, _lastFps is > 0 and float rate ? 1000 / rate : null));
        if (fps == _fpsDisplay && low == _lowDisplay && frame == _frameDisplay)
            return;
        (_fpsDisplay, _lowDisplay, _frameDisplay) = (fps, low, frame);
        Apply(_view);
    }

    /// <summary>
    /// Where the FPS overlay goes over a window, if anywhere: its screen, if it fills that (a full-screen
    /// or borderless game), or else what's inside it, if it's a game in a window (see <see cref="KnownGames"/>)
    /// that draws its own frames: a game does, a launcher made of web pages draws them in a helper.
    /// </summary>
    private Rectangle? OverlayArea(IntPtr window, int pid, float? fps)
    {
        // Without administrator rights there's no telling what draws frames: then it's a game if it's known as one.
        if (fps is null && (_fpsMeter is not null || pid == 0 || !IsGame(pid)))
            return null;
        if (FillsScreen(window, out var screen))
            return screen;
        if (!_settings.FpsOverlayWindowed || window == IntPtr.Zero || IsIconic(window) || (fps is not null && !DrawsOwnFrames(pid)) || !IsGame(pid))
            return null;
        if (!GetClientRect(window, out var client) || client.Right < S(160) || client.Bottom < S(90))
            return null; // too small for it
        var corner = new Point(0, 0);
        ClientToScreen(window, ref corner);
        return new Rectangle(corner.X, corner.Y, client.Right, client.Bottom);
    }

#if HEAT_TEST
    internal static Func<int, bool>? TestDrawsOwnFrames { get; set; } // a test says whether a window draws its own frames
    private bool DrawsOwnFrames(int pid) => TestDrawsOwnFrames?.Invoke(pid) ?? _fpsMeter?.FpsOf(pid) is not null;
#else
    private bool DrawsOwnFrames(int pid) => _fpsMeter?.FpsOf(pid) is not null;
#endif

    private (int Pid, string? Program, bool Game, long At) _gameCheck;

    /// <summary>Whether a process is a game, asked again now and then: the lists can change.</summary>
    private bool IsGame(int pid)
    {
        long now = Environment.TickCount64;
        if (_gameCheck.Pid != pid || now - _gameCheck.At > 5000)
        {
            var program = SessionRecorder.ProgramOf(pid);
            _gameCheck = (pid, program, program is not null && KnownGames.IsGame(program, _settings), now);
        }
        return _gameCheck.Game;
    }

    /// <summary>
    /// Game overlay → "Show over …": for what was in front before MiniMon was clicked, if it's a game, or may be
    /// one: not a browser or the like, nor something that doesn't draw frames of its own.
    /// </summary>
    private void ShowGameItem(ToolStripMenuItem item)
    {
        GetWindowThreadProcessId(_fpsWindow, out uint pid);
        var program = pid != 0 && pid != Environment.ProcessId ? SessionRecorder.ProgramOf((int)pid) : null;
        bool show = program is not null && (KnownGames.IsChosen(program, _settings) || KnownGames.IsGame(program, _settings)
            || !KnownGames.IsOrdinaryApp(program) && (_fpsMeter is null || DrawsOwnFrames((int)pid)));
        item.Visible = show; // reads back false until the menu is shown
        if (!show)
            return;
        item.Tag = program;
        item.Text = $"Show over {Path.GetFileNameWithoutExtension(program)}"; // as it's kept: by its file name
        item.Checked = KnownGames.IsGame(program!, _settings);
        item.Enabled = _settings.FpsOverlayWindowed;
    }

    private void MarkGame(ToolStripMenuItem item)
    {
        if (item.Tag is not string program)
            return;
        KnownGames.Set(program, !item.Checked, _settings);
        _settings.Save();
        _gameCheck = default; // asked again
    }

    /// <summary>Whether a window covers its whole screen (a full-screen or borderless game), and that screen.</summary>
    private static bool FillsScreen(IntPtr window, out Rectangle screen)
    {
        screen = Rectangle.Empty;
        if (window == IntPtr.Zero || IsIconic(window) || !GetWindowRect(window, out var r))
            return false;
        // The desktop also fills the screen; it isn't a game.
        var className = new System.Text.StringBuilder(32);
        GetClassName(window, className, className.Capacity);
        if (className.ToString() is "Progman" or "WorkerW")
            return false;
        screen = Screen.FromHandle(window).Bounds;
        return r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right && r.Bottom >= screen.Bottom;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int capacity);

    // ---- process list ----------------------------------------------------------------------

    /// <summary>Settings → Process list: with it off there's no button, no list and no sampling.</summary>
    private void SetProcessesEnabled(bool on)
    {
        if (on == _settings.ProcessesEnabled)
            return;
        int before = ListHeight;
        if (!on)
        {
            _processesOpen = false;
            _settings.ProcessesOpen = false;
            _processPanel.Clear();
        }
        _settings.ProcessesEnabled = on;
        _settings.Save();
        UpdateMinimumSize();
        SyncMenuChecks();
        if (ListHeight != before)
            ResizeHeightBy(ListHeight - before);
        UpdateTab();
    }

    /// <summary>How narrow the window can be with the list open.</summary>
    private int WithList => S(220);
    private int? _widthWithoutList; // what it was, if the list made it wider

    /// <summary>Opens or closes the list; the window grows or shrinks by exactly its height, downward or (see <see cref="BelongsAbove"/>) upward. A very narrow one is wider while it's open.</summary>
    private void SetProcessListOpen(bool open)
    {
        if (open == _processesOpen || !ProcessesEnabled)
            return;
        int widest = WithList + _heatLeft + _heatRight;
        if (open)
            _widthWithoutList = Width < widest ? Width : null;
        if (open && Width < widest)
            Bounds = Resized(new Size(widest, Height));
        if (open)
            _listAbove = BelongsAbove(Bounds);
        _processesOpen = open;
        _settings.ProcessesOpen = open;
        _settings.Save();
        if (open)
            _wake.Set(); // sample right away instead of at the next 2-second tick
        else
            _processPanel.Clear();
        ResizeHeightBy(open ? ProcessPanelHeight : -ProcessPanelHeight);
        if (!open && _widthWithoutList is int before && Width == widest)
            Bounds = Resized(new Size(before, Height));
        UpdateTab();
    }

    /// <summary>
    /// Keeps the process list's arrow centered just below the readout: below the window when the list
    /// is closed, and in the same spot, on the list's top edge, when it's open. While the list is open,
    /// its search field hangs below the window's bottom-left corner. Both are hidden when the feature
    /// is off or the window is minimized. Where there's no room for the list below, all of it is the
    /// other way up: the arrow above the readout, and the search field above the window.
    /// </summary>
    private void UpdateTab()
    {
        if (_closing || !IsHandleCreated)
            return;
        UpdateLock();
        if (!ProcessesEnabled || !Visible || _settings.Locked /* no use: clicks go through */ || WindowState == FormWindowState.Minimized)
        {
            _tab.Hide();
            _search.Hide();
            RaiseTab();
            return;
        }
        if (!_processesOpen)
            _listAbove = BelongsAbove(Bounds);
        _tab.SetState(up: _processesOpen != _listAbove, _processesOpen, _minimal);
        _search.SetAbove(_listAbove);
        var screen = Screen.FromHandle(Handle).WorkingArea;
        // The visible frame: a sizable window's bounds include an invisible resize border.
        if (DwmGetWindowAttribute(Handle, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, Marshal.SizeOf<RECT>()) != 0)
            GetWindowRect(Handle, out frame);
        var content = RectangleToScreen(new Rectangle(ContentLeft, 0, ContentRight - ContentLeft, 1));
        var size = _tab.TabSize;
        int x = content.Left + (content.Width - size.Width) / 2;
        var beyond = Chrome.ForDividers(_settings.Look, _minimal, _scale); // room for tall dividers doesn't count: nothing else is there
        // On the readout's bottom edge, its tip just overlapping the window, open or closed: an open
        // list grows the window down past it.
        int y = !_listAbove ? Math.Min(frame.Bottom - (_processesOpen ? Around.Bottom + ListHeight : beyond.Bottom) - S(4), screen.Bottom - size.Height)
            : _processesOpen ? content.Top + TitleHeight + Around.Top + ListHeight - size.Height + S(4)
            : Math.Max(frame.Top + beyond.Top - size.Height + S(4), screen.Top);
        _tab.Bounds = new Rectangle(new Point(x, y), size);
        if (_tab.Owner is null)
            _tab.Owner = this;
        if (!_tab.Visible)
            _tab.Show();

        if (_processesOpen)
        {
            var searchSize = _search.TabSize;
            int searchY = _listAbove ? Math.Max(frame.Top + beyond.Top - searchSize.Height, screen.Top) : Math.Min(frame.Bottom - beyond.Bottom, screen.Bottom - searchSize.Height);
            _search.Bounds = new Rectangle(new Point(content.Left, searchY), searchSize);
            if (_search.Owner is null)
                _search.Owner = this;
            if (!_search.Visible)
                _search.Show();
        }
        else
        {
            _search.Hide();
        }
        RaiseTab();
    }

    /// <summary>
    /// Puts the arrow and the search field above the window: with the list open the arrow sits on top
    /// of the window, and raising the window to the top (see <see cref="RaiseToTopmost"/>) would
    /// otherwise cover them.
    /// </summary>
    private void RaiseTab()
    {
        foreach (var tab in _modules.Values.Cast<Form?>().Concat(new Form?[] { _search, _tab, _appearance }))
        {
            if (tab is { Visible: true, IsHandleCreated: true })
                SetWindowPos(tab.Handle, _settings.HoverOver ? HWND_TOPMOST : IntPtr.Zero /* HWND_TOP */, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        UpdateTab();
        MoveModulesAlong();
    }

    /// <summary>The user has moved or resized the window: an open list may belong on the other side now.</summary>
    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        BackUpToTheEdge(); // while what's attached still comes along
        _pictures.Hurried = false;
        if (HasPictures)
            Invalidate(); // sharp again
        _following = null;
        if (_modules.Count > 0)
            ModulePlaced(); // at least from the window's corner, they are somewhere else now
        AfterMoved();
    }

    /// <summary>
    /// Windows doesn't leave a window above the screen when it's let go: it moves it down until its top is there. A background that's smaller than the
    /// window (see <see cref="Chrome"/>) then has a see-through gap above it, so what can be seen never reaches the screen's edge. The window goes back
    /// up as far as it was dragged, but no further than that what can be seen is where Windows put the window's top.
    /// </summary>
    private void BackUpToTheEdge()
    {
        int? dragged = _draggedTop;
        _draggedTop = null;
        if (dragged is not int top || top >= Top || WindowState != FormWindowState.Normal)
            return;
        int hidden = VisibleBounds.Top - Top; // see-through, above what can be seen
        if (hidden > 0)
            Bounds = new Rectangle(Left, Math.Max(top, Top - hidden), Width, Height); // all of it, or a low window would get taller (see SetBoundsCore)
    }

    private void AfterMoved()
    {
        var readout = BoundsWithoutList;
        bool above = BelongsAbove(readout);
        if (!_processesOpen || above == _listAbove)
            return;
        _listAbove = above;
        Top = readout.Top - ListAbove; // the readout stays where it is
        LayoutReadout();
        UpdateTab();
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdateTab();
    }

    private void ResizeHeightBy(int delta)
    {
        MinimumSize = Size.Empty;
        var bounds = Bounds;
        bounds.Height += delta;
        // Growing past the bottom of the screen: move up so the whole window, and the search field
        // below an open list, stay visible.
        var screen = Screen.FromControl(this).WorkingArea;
        int below = _processesOpen ? _search.TabSize.Height : 0;
        if (_listAbove)
            bounds.Y = delta > 0 ? Math.Max(screen.Top + below, bounds.Y - delta) : bounds.Y - delta; // the readout stays where it is
        else if (delta > 0 && bounds.Bottom + below > screen.Bottom)
            bounds.Y = Math.Max(screen.Top, screen.Bottom - below - bounds.Height);
        Bounds = bounds;
        UpdateMinimumSize();
        LayoutReadout();
    }

    /// <summary>
    /// The smallest size of the window, told to Windows in <see cref="WndProc"/>. Not WinForms' own
    /// property: setting that activates the window, which took the focus from a name being typed in Appearance.
    /// </summary>
    private new Size MinimumSize
    {
        get => _minimumSize;
        set
        {
            _minimumSize = value;
            if (Width < value.Width || Height < value.Height)
                Size = new Size(Math.Max(Width, value.Width), Math.Max(Height, value.Height));
        }
    }

    private Size _minimumSize;

    /// <summary>
    /// The smallest window: as narrow and as low as any way to arrange the texts allows. Not both at
    /// once; see <see cref="KeepReadable"/>. However few readings are shown, the process list, while
    /// it's open, and the classic title line need some width.
    /// </summary>
    private void UpdateMinimumSize()
    {
        var least = Way.WithLeast(_ways).Select(w => w.Smallest).ToList();
        var client = ClientSizeFor(new Size(least.Min(s => s.Width), least.Min(s => s.Height)));
        int narrowest = _heatLeft + _heatRight + (_processesOpen || !_minimal ? WithList : S(90));
        MinimumSize = SizeFromClientSize(new Size(Math.Max(client.Width, narrowest), client.Height));
    }

    /// <summary>
    /// Measures the ways to arrange the texts, which depend on what's shown (peaks, FPS, 100 GB of memory
    /// or more). The smallest sizes are measured too: text doesn't shrink exactly proportionally (hinting).
    /// </summary>
    private void MeasureReadouts()
    {
        if (_started)
            Rearrange();
        UpdateWantedDrives();
        UpdateBoard();
        if (IsHandleCreated)
            BeginInvoke(UpdateNeedForPictures); // once this is done: a search that begins says so at once, and the window is measured again then
        _ways = Way.All(ReadoutContents, _settings.Look, _scale, _scale * MinZoom, IsInWindow);
    }

    private bool _rearranged, _applyingProfile;

    /// <summary>One of the profiles MiniMon comes with arranges what's shown now; not while the user changes it.</summary>
    private void Rearrange()
    {
        if (_settings.ReadyProfile is string ready && !_applyingProfile && _appearance is null)
            _rearranged |= ReadyMade.Arrange(ready, _settings.Look, ArrangedIn(ready));
    }

    /// <summary>Whether something is shown, and not released from the window.</summary>
    private bool IsInWindow(GridItem item) => IsShown(item) && (ReleasedItems >> (int)item & 1) == 0;

    /// <summary>A readout in one of the ways: the one with that name, or the table if it isn't there (any more).</summary>
    private Readout NewReadout(float scale, string? way) => (_ways.Find(w => w.Name == way) ?? _ways[0]).Make(scale, ReadoutContents, _settings.Look);

    /// <summary>The window a way to arrange the texts needs at the smallest text size.</summary>
    private Size SmallestWindow(Way way) => SizeFromClientSize(ClientSizeFor(way.Smallest));

    /// <summary>What the settings say to show.</summary>
    private Contents ReadoutContents => new(Reading.All & ~_settings.Hidden | _settings.Nerdy, _settings.ShowPeaks, _settings.ShowFps, _view.LargeMemory,
        _settings.ShowStatus ? _settings.Look.Messages[Math.Max(0, _view.Status - Status.Optimal)] : null, _settings.ShowStatus ? _view.Status : Status.None)
    {
        Graphs = ReadoutGraphs,
        Without = ReleasedItems,
        WordAway = _settings.Look.IsReleased(ModuleId.StatusWord),
        Formats = _settings.Look.FormatsKey,
        Names = new(NameOf(LookColor.GpuLabel), NameOf(LookColor.RamLabel), NameOf(LookColor.CpuLabel))
        {
            Drives = DrivesShown == 0 ? default : PerDrive<string?>.Of(i => i < Drives.All.Count ? NameOf(Drives.At(LookColor.Drive1Label, i)) : null),
            Board = HasBox(GridItem.BoardName) || HasBox(GridItem.BoardPicture) ? NameOf(LookColor.BoardLabel) ?? (IsLive ? "Motherboard" : null) : null,
        },
        // Only then is it found out what's in the PC, which takes a moment.
        Pictures = !HasPictures ? null : _pictures.Shown(_settings.Look) is var pictures && IsLive ? pictures with { Board = PlanOfBoard(_settings.Look.Board).Shown with { Percent = _settings.Look.PictureOf(PicturePart.Board).Size }, IsLive = true } : pictures,
    };

    /// <summary>What to call the GPU, RAM or CPU, if not just that; or a drive ("SSD C:") or the motherboard, if there is one.</summary>
    private string? NameOf(LookColor label)
    {
        var name = _settings.Look.NameOf(label);
        string? usual = label == LookColor.BoardLabel ? HardwareNames.Board is null ? null : "Motherboard" : Drives.Has(label) ? Drives.TitleOf(Drives.Of(label)) : null;
        return !name.Hardware ? usual : name.Own.Length > 0 ? name.Own : HardwareName(label, name.Short) ?? usual;
    }

    /// <summary>What the hardware is called. In a look that's about the hardware itself, as the ready-made Hardware is, the graphics card has its maker's name.</summary>
    private string? HardwareName(LookColor label, bool brief) =>
        HardwareNames.Of(label, _settings.GpuName, brief) is not string name ? null
        : label == LookColor.GpuLabel && !brief && _settings.Look.HardwareNamed ? HardwareParts.CardName(_pictures[PicturePart.Gpu]!, name) : name;

    /// <summary>Whether something that can be in a frame setup's box is shown.</summary>
    internal bool IsShown(GridItem item)
    {
        bool Has(Reading reading) => (_settings.Hidden & reading) == 0;
        return item switch
        {
            GridItem.GpuTemp => Has(Reading.GpuTemp),
            GridItem.GpuTop => Has(Reading.GpuTemp) && _settings.ShowPeaks,
            GridItem.GpuLoad => Has(Reading.GpuLoad),
            GridItem.GpuMemory => Has(Reading.GpuMemory),
            GridItem.GpuFree => Has(Reading.GpuFree),
            GridItem.RamTemp => Has(Reading.RamTemp),
            GridItem.RamTop => Has(Reading.RamTemp) && _settings.ShowPeaks,
            GridItem.RamMemory => Has(Reading.RamMemory),
            GridItem.RamFree => Has(Reading.RamFree),
            GridItem.CpuTemp => Has(Reading.CpuTemp),
            GridItem.CpuTop => Has(Reading.CpuTemp) && _settings.ShowPeaks,
            GridItem.CpuLoad => Has(Reading.CpuLoad),
            GridItem.Fps => _settings.ShowFps,
            GridItem.Status => _settings.ShowStatus,
            _ when PictureSet.PartOf(item) is not null => HasBox(item),
            _ when Drives.Has(item) => Drives.Of(item) is int drive && drive < Drives.All.Count && Drives.Kind(item) switch // that's all: those are shown where they've been placed
            {
                GridItem.Drive1Temp => Drives.All[drive].HasTemperature,
                GridItem.Drive1Used or GridItem.Drive1Free => Drives.All[drive].Letters.Length > 0,
                _ => !_settings.Look.IsHiddenName(item),
            },
            GridItem.BoardName => HardwareNames.Board is not null && !_settings.Look.IsHiddenName(item),
            _ when Extras.Has(item) => (_settings.Nerdy & Array.Find(Extras.All, e => e.Box == item)!.Flag) != 0,
            _ => !_settings.Look.IsHiddenName(item),
        };
    }

    private string? _wayBeforeGrid; // how the text was arranged before a frame setup
    private float? _movedScale;   // the text size when something was last moved from its place; null like the next
    private Size? _movedExtra;    // and how much room it was spread over
    private float? _fitScale;     // the text size the window was last fitted to; null once the user resizes it

    /// <summary>Another frame setup or size of all text: the window gets the size it needs, so the text isn't shrunk or stretched to fit.</summary>
    /// <param name="afresh">A frame setup's parts are arranged as they are to begin with, and not as they are now (see <see cref="FrameSetup.Flow"/>).</param>
    /// <param name="inWay">How the text is arranged, if there's no frame setup and that's not to be as it was (see <see cref="Way"/>).</param>
    private void FitToReadout(bool afresh = false, string? inWay = null)
    {
        var grid = _settings.Look.Grid;
        if (_readout.GridKey.Length == 0)
            _wayBeforeGrid = _way?.Name;
        _wayBeforeGrid = inWay ?? _wayBeforeGrid;
        float scale = _fitScale ?? _readoutScale;
        _fitScale = scale;
        (_movedScale, _movedExtra, _settings.Arranged) = (null, null, null);
        _rearranged = false;
        MinimumSize = Size.Empty;
        MeasureReadouts();
        if (IsHandleCreated && WindowState == FormWindowState.Normal)
        {
            using var next = NewReadout(scale, !grid.On ? _wayBeforeGrid : afresh ? null : _way?.Name);
            Bounds = Resized(SizeFromClientSize(ClientSizeFor(next.Size)));
        }
        UpdateMinimumSize();
        LayoutReadout();
    }

    /// <summary>What's shown is arranged differently now, or has other pictures, and not because the user is changing the look: a window that was just large enough is again. One that
    /// the user has made larger stays as large, if its parts are arranged for whatever window there is.</summary>
    private void FitAgain()
    {
        if (!_settings.Look.Grid.Flow || _fitScale is not null || IsSnug || WindowState != FormWindowState.Normal)
        {
            FitToReadout();
            return;
        }
        _rearranged = false;
        (_movedScale, _movedExtra, _settings.Arranged) = (null, null, null);
        MeasureReadouts();
        UpdateMinimumSize();
        GrowToFit();
        LayoutReadout();
    }

    /// <summary>The window where it is, in another size.</summary>
    private Rectangle Resized(Size size)
    {
        // Not over the taskbar, unless that's where the user has it. What can be seen is what counts: a see-through edge may be outside the screen (see BackUpToTheEdge).
        var screen = Screen.FromControl(this).WorkingArea.Contains(VisibleBounds) ? Screen.FromControl(this).WorkingArea : Screen.FromControl(this).Bounds;
        size = new Size(Math.Min(size.Width, screen.Width), Math.Min(size.Height, screen.Height));
        // The edges nearest the screen's stay put.
        int left = Left + Width / 2 > screen.Left + screen.Width / 2 ? Right - size.Width : Left;
        int top = Top + Height / 2 > screen.Top + screen.Height / 2 ? Bottom - size.Height : Top;
        int hidden = Math.Max(0, Chrome.Visible(_settings.Look, _minimal, _scale, size).Top); // see-through above what can be seen, in a window of that size
        return new Rectangle(Math.Clamp(left, screen.Left, screen.Right - size.Width), Math.Clamp(top, screen.Top - hidden, screen.Bottom - size.Height), size.Width, size.Height);
    }

    /// <summary>What's shown has changed: measure again and refit the text to the window.</summary>
    /// <param name="asMoved">The texts stay spread as they were when something was moved from its place.</param>
    private void ReadoutChanged(bool asMoved = false)
    {
        if (!asMoved)
            _movedExtra = null;
        MeasureReadouts();
        if (_rearranged)
        {
            FitAgain();
            RefreshModules();
            return;
        }
        UpdateMinimumSize();
        if (IsHandleCreated && WindowState == FormWindowState.Normal)
            GrowToFit();
        LayoutReadout();
        RefreshModules();
    }

    /// <summary>
    /// Another status message: the window gets as much wider or narrower as the message, so the text
    /// keeps its size and no room is wasted. The edge nearest the side of the screen stays put.
    /// </summary>
    private void MessageChanged()
    {
        Size change, before;
        bool moved = _way is not null && _readout.MovesKey != _settings.Look.MovesKey;
        using (var next = NewReadout(_readoutScale, _way?.Name))
        {
            if (moved)
                (_settings.Arranged, _movedScale, _movedExtra) = (_way!.Name, _readoutScale, _readout.Extra);
            if (_movedExtra is Size extra)
                next.SpreadBy(extra);
            (change, before) = (_movedExtra is null ? next.Size - _readout.Size : next.Extent - _readout.Extent, (Size)next.MadeRoom - (Size)_readout.MadeRoom);
        }
        if (change != Size.Empty && IsHandleCreated && WindowState == FormWindowState.Normal)
        {
            MinimumSize = Size.Empty;
            MeasureReadouts();
            var screen = Screen.FromControl(this).WorkingArea;
            int width = Math.Min(Width + change.Width, screen.Width), height = Math.Min(Height + change.Height, screen.Height);
            int left = Left + Width / 2 > screen.Left + screen.Width / 2 ? Right - width : Left;
            int top = change.Height != 0 && Top + Height / 2 > screen.Top + screen.Height / 2 ? Bottom - height : Top;
            if (moved) // the room is made on the side it was moved to: everything else stays where it is on the screen
                (left, top) = (Left - before.Width, Top - before.Height);
            Bounds = new Rectangle(Math.Clamp(left, screen.Left, screen.Right - width), top, width, height);
        }
        ReadoutChanged(asMoved: true);
    }

    /// <summary>
    /// Makes a window that has become too small for what's shown just large enough: a long line gets
    /// longer if the screen has room, otherwise the window gets tall enough for what fits its width.
    /// </summary>
    private void GrowToFit()
    {
        if (TallEnough(Width) is int height && Height >= height)
            return;
        var screen = Screen.FromControl(this).WorkingArea;
        if (_readout.OneLine && _ways.Find(w => w.OneLine) is { } way && SmallestWindow(way) is var line && line.Width <= screen.Width)
            Bounds = new Rectangle(Math.Max(screen.Left, Math.Min(Left, screen.Right - line.Width)), Top, line.Width, Math.Max(Height, line.Height));
        else if (TallEnough(Width) is int needed)
            Height = needed;
        else
            Size = SmallestWindow(_ways[^1].Less is null ? _ways[0] : Way.WithLeast(_ways).MinBy(w => w.Smallest.Width)!); // a column stays one
    }

    /// <summary>How tall a window that wide must be to have room for the texts, in any of the ways; null if it's too narrow for all.</summary>
    private int? TallEnough(int width)
    {
        var fitting = Way.WithLeast(_ways).Select(SmallestWindow).Where(s => s.Width <= width).ToList();
        return fitting.Count > 0 ? fitting.Min(s => s.Height) : null;
    }

    /// <summary>
    /// While the window is being resized: the narrower it is, the taller it must stay, for the texts to
    /// have room in one of the ways. Dragging it narrower than that makes it taller; dragging it lower
    /// stops there.
    /// </summary>
    private void KeepReadable(ref RECT window, int edge)
    {
        if (TallEnough(Math.Max(window.Right - window.Left, MinimumSize.Width)) is not int height || window.Bottom - window.Top >= height)
            return;
        if (edge is WMSZ_TOP or WMSZ_TOPLEFT or WMSZ_TOPRIGHT)
            window.Top = window.Bottom - height;
        else
            window.Bottom = window.Top + height;
    }

    private void LayoutProcessPanel()
    {
        bool show = _processesOpen && ProcessesEnabled;
        if (show)
        {
            // The frame goes around the list, too, or through where it is if the user has made it smaller.
            var edges = _minimal ? (_settings.Look.BackgroundEdges + _settings.Look.FrameEdges).Scaled(_scale) : default;
            int Inside(int edge) => _settings.Look.BorderWidth == 0 ? 0 : Math.Max(0, Chrome.FrameWidth(_settings.Look.BorderWidth, _minimal) - edge - (_minimal ? Chrome.Thick(_settings.Look.BorderWidth, _scale) : 0));
            int left = _heatLeft > 0 ? 0 : Inside(edges.Left), right = _heatRight > 0 ? 0 : Inside(edges.Right), outer = Inside(_listAbove ? edges.Top : edges.Bottom);
            _processPanel.SetAbove(_listAbove);
            _processPanel.Bounds = new Rectangle(ContentLeft + left, _listAbove ? TitleHeight + Around.Top + outer : ClientSize.Height - Around.Bottom - ProcessPanelHeight,
                ContentRight - ContentLeft - left - right, ProcessPanelHeight - outer);
        }
        _processPanel.Visible = show;
    }

    // ---- overheat panels -------------------------------------------------------------------

    /// <summary>
    /// Shows a panel per overheating component beside the readout: the window grows by about 20% of
    /// its width to the left for each (to the right when the screen has no room on the left) and
    /// shrinks back when the component cools down. <see cref="OverheatTracker"/> decides which are hot.
    /// </summary>
    private void ApplyOverheat(List<HotSpot> hot)
    {
        bool changed = false;
        foreach (var panel in _heat.Where(p => !hot.Exists(h => h.Label == p.Label)).ToList())
        {
            _heat.Remove(panel);
            MinimumSize = Size.Empty;
            var b = Bounds;
            if (panel.OnLeft)
            {
                _heatLeft -= panel.Width;
                b.X += panel.Width;
            }
            else
            {
                _heatRight -= panel.Width;
            }
            b.Width -= panel.Width;
            Bounds = b;
            changed = true;
        }

        foreach (var spot in hot)
        {
            if (_heat.Find(p => p.Label == spot.Label) is HeatPanel shown)
            {
                changed |= shown.Temp != spot.Temp || shown.Ago != spot.Ago;
                (shown.Temp, shown.Ago) = (spot.Temp, spot.Ago);
                continue;
            }
            int width = Math.Max(S(64), (int)Math.Round((ContentRight - ContentLeft) * HeatPanelShare));
            bool onLeft = Bounds.Left - width >= Screen.FromControl(this).WorkingArea.Left;
            MinimumSize = Size.Empty;
            var b = Bounds;
            if (onLeft)
            {
                _heatLeft += width;
                b.X -= width;
            }
            else
            {
                _heatRight += width;
            }
            b.Width += width;
            _heat.Add(new HeatPanel { Label = spot.Label, Temp = spot.Temp, Ago = spot.Ago, Width = width, OnLeft = onLeft });
            Bounds = b;
            changed = true;
        }

        if (changed)
        {
            UpdateMinimumSize();
            LayoutReadout();
        }
    }

    private void PaintHeat(Graphics g)
    {
        if (_heat.Count == 0)
            return;
        int top = TitleHeight + Around.Top + ListAbove, bottom = ClientSize.Height - Around.Bottom - ListBelow;
        int left = ContentLeft, right = ContentRight;
        using var line = new Pen(_minimal ? Color.FromArgb(0x33, 0x33, 0x38) : Color.Gray);
        foreach (var panel in _heat) // in the order they appeared: each further out than the last
        {
            Rectangle r;
            if (panel.OnLeft)
            {
                left -= panel.Width;
                r = new Rectangle(left, top, panel.Width, bottom - top);
            }
            else
            {
                r = new Rectangle(right, top, panel.Width, bottom - top);
                right += panel.Width;
            }

            int divider = panel.OnLeft ? r.Right - 1 : r.Left;
            g.DrawLine(line, divider, r.Top + S(6), divider, r.Bottom - S(6));
            Rectangle number;
            // Without a reading it's the last temperature there was, and the label says how long ago that was: as much of it as there's room for.
            // It's easier to read then, and the number is paler: that one is no longer what the component is, only what it was.
            string label = panel.Label;
            var (labelColor, numberColor) = panel.Ago.Length > 0 ? (Palette.Normal, Look.Mix(Palette.Hot, Palette.Background, 0.45)) : (Palette.Peak, Palette.Hot);
            if (panel.Ago.Length > 0)
            {
                int room = r.Height < S(40) ? r.Width * 2 / 5 : r.Width - S(12);
                label = new[] { $"{panel.Label} {panel.Ago}", panel.Label + " last" }.FirstOrDefault(text => TextRenderer.MeasureText(text, _smallFont, Size.Empty, TextFormatFlags.NoPadding).Width <= room)
                    ?? panel.Label + "?";
            }
            if (r.Height < S(40))
            {
                // A one-line window is too low for the label above the number: put them side by side.
                int labelWidth = TextRenderer.MeasureText(label, _smallFont, Size.Empty, TextFormatFlags.NoPadding).Width;
                TextRenderer.DrawText(g, label, _smallFont, new Rectangle(r.Left + S(8), r.Top, labelWidth, r.Height), labelColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                number = Rectangle.FromLTRB(r.Left + S(14) + labelWidth, r.Top + S(2), r.Right - S(6), r.Bottom - S(2));
            }
            else
            {
                TextRenderer.DrawText(g, label, _smallFont, new Point(r.Left + S(8), r.Top + S(6)), labelColor, TextFormatFlags.NoPadding);
                number = Rectangle.FromLTRB(r.Left + S(6), r.Top + S(18), r.Right - S(6), r.Bottom - S(4));
            }
            TextRenderer.DrawText(g, View.Degrees(panel.Temp), HeatFont(number), number, numberColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>The largest bold font whose widest temperature ("100°C") fits the panel's number area.</summary>
    private Font HeatFont(Rectangle area)
    {
        int key = area.Width * 10000 + area.Height;
        if (_heatFont is not null && key == _heatFontKey)
            return _heatFont;
        float px = Math.Max(8f, area.Height * 0.85f);
        using (var probe = new Font("Tahoma", px, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            int w = TextRenderer.MeasureText("100°C", probe, Size.Empty, TextFormatFlags.NoPadding).Width;
            if (w > area.Width)
                px = Math.Max(8f, px * area.Width / w);
        }
        _heatFont?.Dispose();
        _heatFont = new Font("Tahoma", px, FontStyle.Bold, GraphicsUnit.Pixel);
        _heatFontKey = key;
        return _heatFont;
    }

    // ---- hover over ------------------------------------------------------------------------

    private void SetHoverOver(bool on)
    {
        _settings.HoverOver = on;
        _settings.Save();
        ApplyHoverOver();
    }

    private void ApplyHoverOver()
    {
        SyncMenuChecks();
        TopMost = _settings.HoverOver;
        foreach (var module in _modules.Values)
            module.TopMost = _settings.HoverOver;
        if (IsHandleCreated)
            RaiseTab();
    }

    /// <summary>
    /// Keeps "Hover over" effective. Called after each poll (no timer of its own). Two things can
    /// defeat a plain TopMost: Windows drops the always-on-top flag from a window created by a process
    /// that Task Scheduler started (the admin shortcut), and many games run in an always-on-top window
    /// of their own, where whichever was activated last wins. In either case, move back to the top
    /// without taking focus. A game in exclusive fullscreen still cannot be covered by any window.
    /// </summary>
    private void KeepOnTop()
    {
        if (!_settings.HoverOver || !IsHandleCreated || _inTray || WindowState == FormWindowState.Minimized)
            return;
        bool lostFlag = (GetWindowLong(Handle, GWL_EXSTYLE) & WS_EX_TOPMOST) == 0;
        if (lostFlag || IsCovered())
            RaiseToTopmost();
    }

    private void RaiseToTopmost()
    {
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        RaiseTab();
    }

    private bool IsCovered()
    {
        var all = _modules.Values.Where(m => m.Visible).Select(m => m.Bounds).Append(Bounds).ToList();
        int self = Environment.ProcessId;
        // Walk up the z-order; while MiniMon is topmost only other topmost windows can be above it.
        var w = GetWindow(Handle, GW_HWNDPREV);
        for (int i = 0; w != IntPtr.Zero && i < 256; i++, w = GetWindow(w, GW_HWNDPREV))
        {
            if (!IsWindowVisible(w) || IsIconic(w))
                continue;
            if (DwmGetWindowAttribute(w, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
                continue;
            _ = GetWindowThreadProcessId(w, out int pid);
            if (pid == self)
                continue; // our own menus and tooltips
            if (GetWindowRect(w, out var r) && Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) is var other && all.Exists(other.IntersectsWith))
                return true;
        }
        return false;
    }

    // ---- design ----------------------------------------------------------------------------

    /// <summary>Switches the design; it's kept when the Appearance panel saves it.</summary>
    private void PreviewDesign(bool minimal)
    {
        if (minimal != _minimal)
            ApplyDesign(minimal, fitWindow: true);
    }

    /// <summary>
    /// Switches between the classic and minimal design. With <paramref name="fitWindow"/>, the window
    /// is resized around the readout at its current text size, so the text keeps its scale.
    /// </summary>
    private void ApplyDesign(bool minimal, bool fitWindow)
    {
        // The frame changes before the window is resized for it; refitting the text in between would
        // shrink it, and the window would then be fitted around that.
        _switchingDesign = true;
        _minimal = minimal;
        _palette = _settings.Look.PaletteFor(minimal);
        _menu.Visible = !minimal;
        BackColor = Palette.Background;

        ToolStripRenderer renderer = minimal ? new DarkMenuRenderer() : new ToolStripSystemRenderer();
        foreach (var strip in new ToolStrip[] { _gearMenu, ContextMenuStrip!, _processPanel.Menu }.Concat(_menu.Items.OfType<ToolStripMenuItem>().Select(i => i.DropDown)))
            StyleMenu(strip, renderer, minimal ? Palette.Dark.Normal : Color.Black);
        _processPanel.SetTheme(Palette, minimal);
        _search.SetTheme(Palette.Background);
        SyncMenuChecks();

        if (IsHandleCreated)
        {
            UpdateStyles(); // the minimal design has no caption (see CreateParams)
            ApplyDwmFrame();
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }

        MinimumSize = Size.Empty;
        // Set the window size, not ClientSize: before the handle exists WinForms would add a standard
        // frame to a client size, which the minimal design doesn't have.
        _around = Around;
        if (fitWindow)
            Size = SizeFromClientSize(ClientSizeFor(_readout.Size));
        UpdateMinimumSize();

        // The frame change can leave WinForms' cached client size from before it; re-read the real one.
        if (IsHandleCreated)
            UpdateBounds();
        _switchingDesign = false;
        ApplyTransparency();
        LayoutReadout();
        Invalidate();
        UpdateTab();
        _appearance?.FillIn();
    }

    // ---- the user's own appearance ---------------------------------------------------------

    /// <summary>Settings → Appearance.</summary>
    private void ShowAppearance()
    {
        if (_appearance is not null)
        {
            _appearance.Activate();
            return;
        }
        _appearance = new AppearanceForm(this, _scale) { Icon = Icon, TopMost = _settings.HoverOver };
        _appearance.FormClosed += (_, _) => _appearance = null;
        PlaceBeside(_appearance);
        _appearance.Show(this);
    }

    /// <summary>Beside the window: below it if there's room, else above, else wherever it fits.</summary>
    private void PlaceBeside(Form form)
    {
        var screen = Screen.FromControl(this).WorkingArea;
        int below = Bottom + S(16), above = Top - S(16) - form.Height;
        int y = below + form.Height <= screen.Bottom ? below : above >= screen.Top ? above : screen.Bottom - form.Height;
        int x = Math.Clamp(Left, screen.Left, Math.Max(screen.Left, screen.Right - form.Width));
        form.Location = new Point(x, Math.Max(screen.Top, y));
    }

    // What the panel needs (see IAppearanceHost).
    string IAppearanceHost.Title => "MiniMon appearance";
    OverlaySetup? IAppearanceHost.Overlay => null;
    Profiles IAppearanceHost.Profiles => Profiles.OfWindow;
    Look IAppearanceHost.Look => _settings.Look;
    bool IAppearanceHost.Minimal => _minimal;
    void IAppearanceHost.SetDesign(bool minimal) => PreviewDesign(minimal);
    (int Background, int Text) IAppearanceHost.Transparency => (_settings.Transparency, _settings.TextTransparency);
    void IAppearanceHost.SetTransparency(int background, int text) => SetTransparency(background, text);
    string? IAppearanceHost.HardwareName(LookColor label, bool brief) => HardwareName(label, brief);
    bool IAppearanceHost.IsShown(GridItem item) => IsShown(item);
    void IAppearanceHost.ChoosePictures() => ShowPictures();
    void IAppearanceHost.ArrangeBoard() => ShowBoard();
    void IAppearanceHost.ShowLook() => ApplyLook();
    IEnumerable<(LookColor What, bool Divided)> IAppearanceHost.DividerPlaces =>
        _modules.Values.Where(m => m.Visible).Select(m => m.Values).OfType<Readout>().Prepend(_readout).SelectMany(r => r.OnLine().Skip(1)).Select(t => (t.What, t.Divided));
    float IAppearanceHost.ScaleOf(Part part) =>
        _modules.Values.Where(m => m.Visible).Select(m => m.Values).OfType<Readout>().Prepend(_readout).FirstOrDefault(r => r.PlacesByPart.Any(p => p.Part == part), _readout).Scale;
    Reading IAppearanceHost.Extra
    {
        get => ShownExtras;
        set => ShownExtras = value;
    }
    string IAppearanceHost.Capture() => CaptureLook();
    string IAppearanceHost.CaptureProfile() => CaptureProfile();
    void IAppearanceHost.Apply(string profile) => ApplyProfile(profile);
    string? IAppearanceHost.Profile => _settings.Profile;

    void IAppearanceHost.UseProfile(string? name)
    {
        _settings.Profile = name;
        KeepAppearance(inProfile: false);
    }

    void IAppearanceHost.SwitchTo(string name, string profile)
    {
        KeepMyLook();
        SwitchTo(name, profile);
    }

    // Saved, the look is the user's own from then on. Kept as it was, after changes that are dropped, it's still the ready-made one it was.
    string? IAppearanceHost.Keep(bool inProfile) => KeepAppearance(inProfile, inProfile ? null : _settings.ReadyProfile);

    /// <summary>Keeps how MiniMon looks now, also in the profile in use if asked.</summary>
    /// <param name="ready">The ready-made profile it's just been given, if that's what it is.</param>
    /// <returns>What couldn't be written, in words for the user; null if all of it was.</returns>
    private string? KeepAppearance(bool inProfile, string? ready = null)
    {
        string? before = _settings.ReadyProfile;
        _settings.ReadyProfile = ready;
        _settings.Minimal = _minimal;
        RememberPlaces();
        if (!_settings.Save())
        {
            _settings.ReadyProfile = before; // nothing was kept, so it's what it was
            return $"MiniMon's settings couldn't be saved: {_settings.SaveProblem}";
        }
        if (!inProfile || _settings.Profile is not string name)
            return null;
        try
        {
            Profiles.OfWindow.Save(name, CaptureProfile());
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"The profile \"{name}\" couldn't be saved: {e.Message}"; // it's in the settings, but the profile is as it was
        }
    }

    /// <summary>How MiniMon looks now: the design, the transparency and the look.</summary>
    private string CaptureLook() => string.Join('\n',
        $"Design={(_minimal ? "Minimal" : "Classic")}",
        FormattableString.Invariant($"Transparency={_settings.Transparency}"),
        FormattableString.Invariant($"TextTransparency={_settings.TextTransparency}"),
        _settings.Look.Snapshot());

    /// <summary>The same as a profile: with where the modules are.</summary>
    private string CaptureProfile()
    {
        RememberPlaces();
        var released = _settings.Look.Released.Select(id => $"Look.Module.{id}=").ToList();
        return string.Join('\n', _settings.Look.SavePlaces().Where(line => released.Exists(line.StartsWith)).Prepend(CaptureLook()));
    }

    /// <summary>The profile MiniMon looks like, if none is known to be in use: it was chosen in a version that didn't remember.</summary>
    private string? ProfileLikeThis()
    {
        string now = CaptureLook();
        foreach (var name in Profiles.OfWindow.Names())
        {
            try
            {
                var lines = Profiles.OfWindow.Load(name).Split('\n').Select(line => line.Trim()).ToList();
                var look = new Look();
                look.Restore(string.Join('\n', lines));
                string Line(string key) => lines.Find(line => line.StartsWith(key + "=", StringComparison.Ordinal)) ?? "";
                if (string.Join('\n', Line("Design"), Line("Transparency"), Line("TextTransparency"), look.Snapshot()) == now)
                    return name;
            }
            catch (IOException) { /* then not that one */ }
        }
        return null;
    }

    /// <summary>Makes MiniMon look like a profile says.</summary>
    private void ApplyProfile(string profile)
    {
        bool minimal = true;
        int background = 0, text = 0;
        foreach (var line in profile.Split('\n'))
        {
            var parts = line.Trim().Split('=', 2);
            if (parts.Length < 2)
                continue;
            _ = int.TryParse(parts[1], out int number);
            switch (parts[0])
            {
                case "Design": minimal = parts[1] != "Classic"; break;
                case "Transparency": background = Math.Clamp(number, 0, AppSettings.MaxTransparency); break;
                case "TextTransparency": text = Math.Clamp(number, 0, AppSettings.MaxTextTransparency); break;
            }
        }
        _applyingProfile = true; // it's arranged as it says
        _settings.Look.Restore(profile);
        GiveRoom(Extras.All.Select(e => e.Box).ToArray());
        (_settings.Transparency, _settings.TextTransparency) = (background, text);
        _settings.Look.BackgroundHidden = background >= AppSettings.MaxTransparency;
        bool pop = _modulesPop;
        _modulesPop = false; // they just appear where they belong
        ApplyLook();
        PreviewDesign(minimal);
        ApplyTransparency();
        SyncMenuChecks();
        // Modules that were out already go where the profile has them, if it says (the panel's own don't).
        foreach (var (id, module) in _modules)
        {
            if (profile.Contains($"Look.Module.{id}=", StringComparison.Ordinal))
                module.PlaceAt(PlaceFor(module));
        }
        _modulesPop = pop;
        _applyingProfile = false;
        _appearance?.FillIn();
    }

    private const string MyLook = "My look";

    /// <summary>Makes MiniMon look like one of the profiles it comes with, or plain (null).</summary>
    private void UseReadyMade(string? name)
    {
        if (_appearance is { } changing && !changing.MayLeave())
            return; // what's being changed in Appearance isn't saved, and the user would rather stay with it
        KeepMyLook();
        if (_settings.ReadyProfile is null)
            _ownScale = _fitScale ?? _readoutScale;
        _fitScale = Math.Max(_scale, _fitScale ?? _readoutScale); // easy to read, however small the last one was
        string profile = ReadyMade.Profile(name, _settings.Look, ArrangedIn(name ?? ""));
        _settings.ReadyProfile = name; // not the last one any more: that would arrange this
        ApplyProfile(profile);
        FitToReadout(afresh: true, ReadyMade.WayOf(name)); // just large enough for it
        RememberWindow();
        _settings.Profile = null;
        KeepAppearance(inProfile: false, ready: name);
        _appearance?.ProfileChanged();
    }

    private float? _ownScale; // the text size of the user's own look, before the first ready-made one

    /// <summary>Makes MiniMon look like one of the user's own profiles from now on.</summary>
    private void SwitchTo(string name, string profile)
    {
        if (_settings.ReadyProfile is not null && _ownScale is float own)
            _fitScale = own; // as large as it was
        _settings.ReadyProfile = null; // or it would arrange this
        ApplyProfile(profile);
        BackToWindowOf(name);
        RememberWindow();
        _settings.Profile = name;
        KeepAppearance(inProfile: false);
    }

    /// <summary>Another look than this profile is about to be chosen: the window will be as it is now when the user comes back.</summary>
    private void KeepWindowOf(string profile)
    {
        if (WindowState != FormWindowState.Normal)
            return;
        _settings.Windows[profile] = (WindowNow, _view.Status);
        foreach (var gone in _settings.Windows.Keys.Where(name => !Profiles.OfWindow.Exists(name)).ToList())
            _settings.Windows.Remove(gone);
    }

    /// <summary>The window is as large as it was with this profile, and where it was, unless it has been moved since.</summary>
    private void BackToWindowOf(string profile)
    {
        if (!_settings.Windows.TryGetValue(profile, out var kept) || !IsHandleCreated || WindowState != FormWindowState.Normal)
            return;
        var (was, now, status) = (kept.Bounds, WindowNow, _view.Status);
        bool stayed = (now.Left == was.Left || now.Right == was.Right) && (now.Top == was.Top || now.Bottom == was.Bottom);
        var size = new Size(was.Width + _heatLeft + _heatRight, was.Height + ListHeight);
        _view = _view with { Status = kept.Status }; // it was as wide as that message
        _fitScale = null; // the text is as large as fits
        MinimumSize = Size.Empty;
        Bounds = stayed && IsOnScreen(was.Location) ? new Rectangle(new Point(was.X - _heatLeft, was.Y - ListAbove), size) : Resized(size);
        ReadoutChanged(); // larger, if more is shown by now
        _view = _view with { Status = status };
        MessageChanged();
    }

    /// <summary>Before another look is chosen. One the user has made but not saved as a profile would be gone: it becomes one.</summary>
    private void KeepMyLook()
    {
        if ((_settings.Profile ?? SavedMyLook()) is string name)
            KeepWindowOf(name);
    }

    /// <returns>The profile it is now, or null if it isn't the user's, or can't be saved.</returns>
    private string? SavedMyLook()
    {
        if (_settings.ReadyProfile is not null || IsPlain)
            return null;
        string look = CaptureProfile();
        try
        {
            for (int i = 1; i < 100; i++)
            {
                string name = i == 1 ? MyLook : $"{MyLook} {i}";
                bool taken = Profiles.OfWindow.Exists(name);
                if (taken && Profiles.OfWindow.Load(name) != look)
                    continue;
                if (!taken)
                    Profiles.OfWindow.Save(name, look);
                return name;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* then it can't be kept */ }
        return null;
    }

    private bool IsPlain => CaptureLook() == ReadyMade.Profile(null, _settings.Look);

    /// <summary>Settings → Profiles: those MiniMon comes with, and the saved ones as they are when the menu opens.</summary>
    private void FillProfiles(ToolStripMenuItem menu)
    {
        foreach (var old in menu.DropDownItems.Cast<ToolStripItem>().ToList())
        {
            old.Image?.Dispose();
            old.Dispose(); // which takes it out
        }
        menu.DropDownItems.Clear();
        foreach (var (name, about) in ReadyMade.Names)
        {
            var item = new ToolStripMenuItem(name, ReadyMade.Picture(name, _scale))
            {
                ForeColor = menu.ForeColor, ImageScaling = ToolStripItemImageScaling.None, ToolTipText = about,
                Checked = _settings.Profile is null && name == _settings.ReadyProfile,
            };
            item.Click += (_, _) => UseReadyMade(name);
            menu.DropDownItems.Add(item);
        }
        var standard = new ToolStripMenuItem(ReadyMade.Plain, ReadyMade.Picture(null, _scale))
        {
            ForeColor = menu.ForeColor, ImageScaling = ToolStripItemImageScaling.None, ToolTipText = ReadyMade.AboutPlain,
            Checked = _settings.Profile is null && _settings.ReadyProfile is null && IsPlain,
        };
        standard.Click += (_, _) => UseReadyMade(null);
        menu.DropDownItems.Add(standard);
        var saved = Profiles.OfWindow.Names();
        if (saved.Length > 0)
            menu.DropDownItems.Add(new ToolStripSeparator()); // below it, the user's own
        foreach (var name in saved)
        {
            var item = new ToolStripMenuItem(name.Replace("&", "&&")) { ForeColor = menu.ForeColor, Checked = name == _settings.Profile };
            item.Click += (_, _) =>
            {
                string saved;
                try { saved = Profiles.OfWindow.Load(name); }
                catch (IOException) { return; } // deleted meanwhile
                if (_appearance is { } changing && !changing.MayLeave())
                    return;
                KeepMyLook();
                SwitchTo(name, saved);
                _appearance?.ProfileChanged();
            };
            menu.DropDownItems.Add(item);
        }
    }

    /// <summary>Shows the look as it is now in the settings.</summary>
    private void ApplyLook()
    {
        var look = _settings.Look;
        _palette = look.PaletteFor(_minimal);
        BackColor = Palette.Background;
        _processPanel.SetTheme(Palette, darkMenu: _minimal);
        _search.SetTheme(Palette.Background);
        _tab.SetColor(ArrowColor);
        _tab.SetShape(look.Arrow);
        UpdateTab();
        if (IsHandleCreated)
            ApplyDwmFrame();
        ApplyLimits();
        bool otherGear = _gearSize != look.Gear.Size;
        if (otherGear)
        {
            _gearSize = look.Gear.Size;
            _gearFont.Dispose();
            _gearFont = NewGearFont();
        }
        var contents = ReadoutContents;
        bool another = _readout.GridKey != look.Grid.Key || _readout.TextSize != look.TextSize || _readout.Contents.Without != contents.Without || _readout.Contents.Graphs != contents.Graphs || _readout.Contents.Pictures != contents.Pictures;
        // Another arrangement needs another window, below, and other dividers may, too: the text shouldn't be fitted to this one between the two.
        _switchingDesign = another || _readout.DividersKey != look.DividersKey;
        MakeRoomAround();
        _switchingDesign = false;
        if (another)
            FitToReadout();
        else if (_readout.Spacing != look.Spacing && IsSnug)
            FitToReadout(); // it goes on being just large enough
        else if (_readout.Contents != ReadoutContents || _readout.MovesKey != look.MovesKey || _readout.DividersKey != look.DividersKey) // the status message or a name, or something was moved
            MessageChanged();
        else if (otherGear || _readout.FontsKey != look.FontsKey)
            ReadoutChanged();
        else
            LayoutReadout(); // a frame makes the list narrower
        ApplyTransparency(); // also whether there's background all over
        SyncModules();
        Invalidate();
    }

    /// <summary>Whether the window is just large enough for its text, rather than one the user made larger.</summary>
    private bool IsSnug => ReadoutArea.Size is var area && area.Width - _readout.Size.Width <= S(6) && area.Height - _readout.Size.Height <= S(6);

    /// <summary>The background or the frame got more room around what's in the window, or less: the window grows or shrinks by that.</summary>
    private void MakeRoomAround()
    {
        var (before, now) = (_around, Around);
        _around = now;
        if (now == before || !IsHandleCreated || WindowState != FormWindowState.Normal)
            return;
        MinimumSize = Size.Empty;
        Bounds = Rectangle.FromLTRB(Left - (now.Left - before.Left), Top - (now.Top - before.Top), Right + now.Right - before.Right, Bottom + now.Bottom - before.Bottom);
        UpdateMinimumSize();
    }

    /// <summary>The limits between the automatic colors and the formats, which values get when they're read: read them again if they changed.</summary>
    private void ApplyLimits()
    {
        var look = _settings.Look;
        if (View.WarmFrom == look.WarmFrom && View.HotAbove == look.HotAbove && _formats == look.FormatsKey)
            return;
        TakeLimits();
        _wake.Set();
    }

    private string _formats = "";

    private void TakeLimits()
    {
        var look = _settings.Look;
        (View.WarmFrom, View.HotAbove, View.Formats, _formats) = (look.WarmFrom, look.HotAbove, look.Formats, look.FormatsKey);
    }

    private static void StyleMenu(ToolStrip strip, ToolStripRenderer renderer, Color text)
    {
        strip.Renderer = renderer;
        foreach (ToolStripItem item in strip.Items)
        {
            item.ForeColor = text;
            if (item is ToolStripMenuItem { HasDropDownItems: true } parent)
                StyleMenu(parent.DropDown, renderer, text);
        }
    }

    /// <summary>Window corners and the 1px border DWM draws: dark in the minimal design.</summary>
    private void ApplyDwmFrame()
    {
        // Square Windows 11 corners for the classic look; ignored on Windows 10.
        int corners = _settings.Look.Rounded && !SeeThrough /* rounds its own */ ? 2 /* round */ : 1 /* don't round */;
        _ = DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref corners, sizeof(int));
        int dark = _minimal ? 1 : 0;
        _ = DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        int border = SeeThrough ? DWMWA_COLOR_NONE : _settings.Look.BorderWidth > 0 ? ColorTranslator.ToWin32(FrameColor)
            : _minimal ? ColorTranslator.ToWin32(_settings.Look[LookColor.Background] is Color own ? Look.Mix(own, Color.Gray, 0.25) : DarkBorder) : DWMWA_COLOR_DEFAULT;
        _ = DwmSetWindowAttribute(Handle, DWMWA_BORDER_COLOR, ref border, sizeof(int));
    }

    // ---- window lifetime -------------------------------------------------------------------

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        AllowShowMessage();
        WindowLayer.Apply(Handle, SeeThrough, _settings.Locked);
        ApplyDwmFrame();
        RegisterHotkeys();
        // Recalculate the frame so WM_NCCALCSIZE below takes effect.
        SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    // ---- frame: title line (classic) or none (minimal) ------------------------------------
    //
    // Windows can't put a menu inside its own title bar, so MiniMon draws the title line itself
    // (icon, "MiniMon", the Settings menu, ×) in the window's top strip; the minimal design has no
    // title line at all. Either way the window keeps its standard frame behavior: resizing,
    // snapping, shadow and taskbar button. Dragging works on the title line (classic) or anywhere
    // outside the gear (minimal).

    /// <summary>
    /// WinForms makes any sizable window at least a title bar tall, like Windows does (see
    /// <see cref="CreateParams"/>); set the lower height a one-line window asked for after all.
    /// </summary>
    protected override void SetBoundsCore(int x, int y, int width, int height, BoundsSpecified specified)
    {
        if (WindowState == FormWindowState.Normal)
            (width, height) = (Math.Max(width, _minimumSize.Width), Math.Max(height, _minimumSize.Height));
        base.SetBoundsCore(x, y, width, height, specified);
        if (_minimal && IsHandleCreated && WindowState == FormWindowState.Normal && (specified & BoundsSpecified.Height) != 0 && Height > height)
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, Width, height, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        if (_startHeight > 0)
            Height = _startHeight;
        // The first start here is as the design MiniMon standard, before there's anything to see. Whoever had MiniMon already keeps their look.
        if (_settings.IsNew)
            UseReadyMade(ReadyMade.Standard);
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // Windows keeps a window with the caption style at least a title bar tall (39 px), too
            // tall for one line of text. The minimal design has no title line, so it doesn't need it.
            if (_minimal)
                cp.Style = (cp.Style & ~WS_CAPTION) | WS_POPUP;
            if (_settings is not null)
                cp.ExStyle |= WindowLayer.Styles(SeeThrough, _settings.Locked);
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_GETMINMAXINFO && !_minimumSize.IsEmpty)
        {
            base.WndProc(ref m);
            const int smallest = 6 * sizeof(int); // ptMinTrackSize in MINMAXINFO, after three points
            Marshal.WriteInt32(m.LParam, smallest, _minimumSize.Width);
            Marshal.WriteInt32(m.LParam, smallest + sizeof(int), _minimumSize.Height);
            return;
        }
        if (m.Msg == ShowMessage)
        {
            ShowAgain();
            return;
        }
        if (m.Msg == WM_HOTKEY)
        {
            OnHotkey((HotkeyAction)((int)m.WParam - FirstHotkey));
            return;
        }
        if (m.Msg == ExitMessage)
        {
            Close();
            return;
        }
        switch (m.Msg)
        {
            case WM_NCCALCSIZE when m.WParam != IntPtr.Zero:
            {
                // Let Windows compute the standard frame, then give the caption area (classic) or the
                // whole window (minimal) to the client. The minimal design needs Windows' calculation
                // too: that's how it finds out that the window no longer has a caption after a switch
                // from classic, and so may be lower than one.
                var before = Marshal.PtrToStructure<NCCALCSIZE_PARAMS>(m.LParam);
                base.WndProc(ref m);
                var after = Marshal.PtrToStructure<NCCALCSIZE_PARAMS>(m.LParam);
                if (_minimal)
                    after.Rect0 = before.Rect0;
                else
                    after.Rect0.Top = before.Rect0.Top;
                Marshal.StructureToPtr(after, m.LParam, false);
                m.Result = IntPtr.Zero;
                return;
            }
            case WM_NCHITTEST:
            {
                base.WndProc(ref m);
                if (m.Result != (IntPtr)HTCLIENT)
                    return;
                var p = PointToClient(new Point((short)(m.LParam.ToInt64() & 0xFFFF), (short)((m.LParam.ToInt64() >> 16) & 0xFFFF)));
                m.Result = (IntPtr)(_minimal ? HitTestMinimal(p) : HitTestClassic(p));
                return;
            }
            case WM_NCRBUTTONUP when _minimal && m.WParam == (IntPtr)HTCAPTION:
                // Without a title line the whole window is "caption"; right-click gives MiniMon's
                // own menu there (as in the classic readout area), not the system menu.
                ContextMenuStrip?.Show(Cursor.Position);
                return;
            case WM_NCMOUSEMOVE: // most of the minimal window is a title line to Windows
                _graphHover.Watch();
                break;
            case WM_MOVING:
            {
                if (_settings.SnapModules && _modules.Count > 0 && (MouseButtons == MouseButtons.Left || MouseIsFaked))
                {
                    var r = DraggedTo();
                    Marshal.Copy(new[] { r.Left, r.Top, r.Right, r.Bottom }, 0, m.LParam, 4);
                    m.Result = (IntPtr)1;
                    _draggedTop = r.Top;
                    return;
                }
                _draggedTop = Marshal.ReadInt32(m.LParam, sizeof(int)); // the top of where it's dragged to
                break;
            }
            case WM_SIZING:
            {
                var window = Marshal.PtrToStructure<RECT>(m.LParam);
                KeepReadable(ref window, (int)m.WParam);
                (_fitScale, _movedScale, _movedExtra, _settings.Arranged) = (null, null, null, null);
                Marshal.StructureToPtr(window, m.LParam, false);
                m.Result = (IntPtr)1;
                return;
            }
            case WM_NCACTIVATE:
                _active = m.WParam != IntPtr.Zero;
                Invalidate(new Rectangle(0, 0, ClientSize.Width, Math.Max(TitleHeight, 1)));
                m.LParam = new IntPtr(-1); // don't let Windows paint its own (now hidden) caption
                break;
        }
        base.WndProc(ref m);
    }

    private int HitTestClassic(Point p)
    {
        int edge = S(5);
        if (p.Y < edge)
            return p.X < edge * 2 ? HTTOPLEFT : p.X >= ClientSize.Width - edge * 2 ? HTTOPRIGHT : HTTOP;
        if (p.Y < TitleHeight && !CloseButton.Contains(p))
            return HTCAPTION; // drag, snap, system menu on right-click
        return HTCLIENT;
    }

    private int HitTestMinimal(Point p)
    {
        int edge = S(5), w = ClientSize.Width, h = ClientSize.Height;
        bool left = p.X < edge, right = p.X >= w - edge, top = p.Y < edge, bottom = p.Y >= h - edge;
        if (top) return left ? HTTOPLEFT : right ? HTTOPRIGHT : HTTOP;
        if (bottom) return left ? HTBOTTOMLEFT : right ? HTBOTTOMRIGHT : HTBOTTOM;
        if (left) return HTLEFT;
        if (right) return HTRIGHT;
        // Drag anywhere but the gear and the edges of graphs (the process list is its own control).
        return GearButton.Contains(p) || GraphEdgeAt(p) != default ? HTCLIENT : HTCAPTION;
    }

    /// <summary>Window size for a client size: the client area includes the title line (classic) or is the whole window (minimal).</summary>
    protected override Size SizeFromClientSize(Size clientSize)
    {
        if (_minimal)
            return clientSize;
        var size = base.SizeFromClientSize(clientSize);
        int captionAndTopBorder = GetSystemMetrics(SM_CYCAPTION) + GetSystemMetrics(SM_CYSIZEFRAME) + GetSystemMetrics(SM_CXPADDEDBORDER);
        return new Size(size.Width, size.Height - captionAndTopBorder);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_graphEdge != default)
        {
            DragGraphEdge();
            return;
        }
        _graphHover.Watch();
        var edge = GraphEdgeAt(e.Location);
        Cursor = edge.Wider ? (edge.Taller ? Cursors.SizeNWSE : Cursors.SizeWE) : edge.Taller ? Cursors.SizeNS : Cursors.Default;
        if (_minimal)
            SetGearHot(GearButton.Contains(e.Location));
        else
            SetCloseHot(CloseButton.Contains(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        Cursor = Cursors.Default;
        SetCloseHot(false);
        SetGearHot(false);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
            return;
        if (_graphEdge != default)
        {
            _graphEdge = default;
            _settings.Save();
            return;
        }
        if (!_minimal && CloseButton.Contains(e.Location))
            Close();
        else if (_minimal && GearButton.Contains(e.Location))
        {
            if (Environment.TickCount64 - _gearMenuClosedByClick > 1000)
            {
                var corner = new Point(GearButton.Right, GearButton.Bottom);
                bool fits = PointToScreen(corner).Y + _gearMenu.PreferredSize.Height <= Screen.FromControl(this).WorkingArea.Bottom;
                if (fits)
                    _gearMenu.Show(this, corner, ToolStripDropDownDirection.BelowLeft);
                else
                    _gearMenu.Show(this, new Point(GearButton.Right, GearButton.Top), ToolStripDropDownDirection.AboveLeft);
            }
            _gearMenuClosedByClick = long.MinValue / 2;
        }
    }

    private void SetCloseHot(bool hot)
    {
        if (hot == _closeHot)
            return;
        _closeHot = hot;
        Invalidate(CloseButton);
    }

    private void SetGearHot(bool hot)
    {
        if (hot == _gearHot)
            return;
        _gearHot = hot;
        Invalidate(GearButton);
    }

    private void PaintTitleLine(Graphics g)
    {
        int h = TitleHeight;
        using (var back = new SolidBrush(TitleBack))
            g.FillRectangle(back, 0, 0, ClientSize.Width, h);

        int iconSize = S(16);
        if (Icon is Icon icon)
            g.DrawIcon(icon, new Rectangle(S(10), (h - iconSize) / 2, iconSize, iconSize));
        TextRenderer.DrawText(g, Text, _menuFont, new Rectangle(TitleTextX, 0, _titleTextWidth + S(2), h),
            _active ? Color.Black : TitleInactiveText, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

        // × like the standard caption button: red with a white cross when the mouse is over it.
        var close = CloseButton;
        if (_closeHot)
            using (var hot = new SolidBrush(CloseHotBack))
                g.FillRectangle(hot, close);
        int cx = close.Left + close.Width / 2, cy = close.Top + close.Height / 2, arm = S(5);
        using var pen = new Pen(_closeHot ? Color.White : _active ? Color.Black : TitleInactiveText, Math.Max(1f, _scale));
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.DrawLine(pen, cx - arm, cy - arm, cx + arm, cy + arm);
        g.DrawLine(pen, cx - arm, cy + arm, cx + arm, cy - arm);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.None;
    }

    private void PaintGear(Graphics g)
    {
        if (!HasGear)
            return;
        var color = _settings.Look[LookColor.Gear] is Color own ? (_gearHot ? Look.Mix(own, Look.IsLight(own) ? Color.Black : Color.White, 0.35) : own)
            : _gearHot ? (Look.IsLight(Palette.Background) ? Color.Black : GearHotColor) : GearColor;
        if (Behind is { } behind)
            color = Backdrop.Readable(color, behind.Behind(GearButton), _gearHot ? 6 : 3);
        var type = _settings.Look.Gear.Type;
        if (type != GearType.Gear)
        {
            float margin = (GearBox - S(_gearSize) * 0.9f) / 2;
            GearIcon.Draw(g, RectangleF.Inflate(GearButton, -margin, -margin), type, color);
            return;
        }
        TextRenderer.DrawText(g, "⚙", _gearFont, GearButton, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        // Started via the admin shortcut (Task Scheduler), Windows doesn't let the window take focus
        // and drops the always-on-top flag it was created with, so it would open behind whatever is
        // in front, e.g. a game. Apply "Hover over" now that the window is shown; without it, raise
        // the window once to the top of the normal windows. Neither steals focus.
        ApplyTransparency();
        if (_settings.HoverOver)
        {
            RaiseToTopmost();
        }
        else
        {
            TopMost = true;
            TopMost = false;
        }
        if (_settings.Unread is string why)
            BeginInvoke(() => MessageBox.Show(this, $"MiniMon couldn't read its settings: {why}\n\nIt shows its standard look for now, and keeps nothing of what you change. Your settings are as they were: close MiniMon and start it again.", "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning));
        UpdateTab();
        Start();
        BeginInvoke(AskAboutAdminTask);
    }

    private bool _started;

    /// <summary>Starts in the tray, with no window, if that's how MiniMon was closed.</summary>
    protected override void SetVisibleCore(bool value)
    {
        if (value && !_started && _settings is { InTray: true } && _worker is null)
        {
            _inTray = _toldAboutTray = true;
            if (!IsHandleCreated)
                CreateHandle();
            Start();
            UpdateTray();
            value = false;
        }
        base.SetVisibleCore(value);
    }

    /// <summary>Opens the modules and starts reading the sensors, once.</summary>
    private void Start()
    {
        if (_started)
            return;
        _started = true;
        _settings.Profile = _settings.Profile is string used && Profiles.OfWindow.Exists(used) ? used : _settings.ReadyProfile is null ? ProfileLikeThis() : null;
        // The window was made for the arrangement that was saved. If that's another now (there's a new drive in the PC, or a newer MiniMon), it gets
        // the size that one needs, and the text stays as large as it was; unless the user has made the window larger than that.
        Rearrange();
        if (_rearranged)
            FitAgain();
        _modulesOpen = true;
        _followed = VisibleBounds;
        SyncModules();
        _modulesPop = true;
        UpdateTray();
        WatchForUpdates();

        _worker = new Thread(PollLoop)
        {
            Name = "MiniMon sensors",
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
        };
        _worker.Start();
    }

    /// <summary>The window's own size and place, for the next start: without overheat panels or the open process list.</summary>
    private void RememberWindow()
    {
        if (WindowState != FormWindowState.Normal)
            return;
        (_settings.Location, _settings.Size) = (WindowNow.Location, WindowNow.Size);
        _settings.LayoutVersion = LayoutVersion;
        _settings.SizeStatus = _view.Status;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.Cancel) // by a window of MiniMon's, which asked
        {
            base.OnFormClosing(e);
            return;
        }
        _stop.Set();
        EndSession(closing: true);
        _log?.Dispose();
        _log = null;
        // End the trace session now: Windows would otherwise keep it running after MiniMon exits.
        _fpsTimer.Stop();
        _fpsMeter?.Dispose();
        _fpsMeter = null;
        RememberWindow();
        RememberPlaces();
        _settings.Save();

        // The worker closes the hardware library and saves the peaks itself; give it a moment to finish.
        _worker?.Join(3000);
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        // Tearing the window down (base.Dispose also disposes the menu bar) can still trigger
        // layout and paint messages, so stop drawing first and free our fonts only afterwards.
        _closing = true;
        var context = ContextMenuStrip;
        base.Dispose(disposing);
        if (disposing)
        {
            context?.Dispose();
            _gearMenu.Dispose();
            _readout.Dispose();
            _boardTimer.Dispose();
            _modelTimer.Dispose();
            _board.Dispose();
            _pictures.Dispose();
            _surface.Dispose();
            _menuFont.Dispose();
            _gearFont.Dispose();
            _smallFont.Dispose();
            _heatFont?.Dispose();
            _fpsTimer.Dispose();
            _tab.Dispose();
            _search.Dispose();
            _lockTimer?.Dispose();
            _lockButton?.Dispose();
            _fpsMeter?.Dispose();
            _overlay?.Dispose();
            _graphHover.Dispose();
            _tray?.Dispose();
            _trayMenu?.Dispose();
            _behindTimer?.Dispose();
            StopWatchingForUpdates();
            _updateStop.Dispose();
            _moduleMenu?.Dispose();
            foreach (var module in _modules.Values)
                module.Dispose();
            // _stop and _wake are deliberately not disposed: a worker that outlived the Join may still wait on them.
        }
    }

    // ---- sensor thread ---------------------------------------------------------------------

    private bool _settled; // the start is over

    private void PollLoop()
    {
        using var reader = new SensorReader();
        var peaks = PeakTracker.Load();
        var overheat = new OverheatTracker();
        _status = new StatusTracker();
        var processes = new ProcessSampler();
        GpuProcessMemory? vram = null; // opened with the list
        bool sampling = false; // whether the process sampler has a baseline for CPU %
        try
        {
            // Staged start so values appear as soon as each source is ready:
            // RAM at once, GPU/CPU after ~0.5 s, DIMM temperature after its SMBus scan (seconds).
            ReadAndPublish(reader, peaks, overheat, rows: null);
            try { reader.Open(); }
            catch { /* hardware library unavailable: RAM still works, the rest shows "—" */ }
            _sensorsOpen = true;
            if (_stop.WaitOne(0))
                return;
            ReadAndPublish(reader, peaks, overheat, rows: null);

            try { reader.OpenGpuEngines(); }
            catch { /* GPU load falls back to the driver's utilization */ }
            // Only as administrator does the next step take long. The GPU load needs half a second first, and shouldn't wait for all of that.
            if (_stop.WaitOne(OrdinaryRights.IsElevated ? 550 : 0))
                return;
            if (OrdinaryRights.IsElevated)
                ReadAndPublish(reader, peaks, overheat, rows: null);

            try { reader.OpenDimms(); }
            catch { /* no DIMM temperature */ }
            if (_stop.WaitOne(0))
                return;

            // Opening enumerates a lot of hardware once; release that garbage and the init-only pages
            // before settling in. One-time only: the steady-state loop touches very little memory.
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            using (var self = Process.GetCurrentProcess())
                SetProcessWorkingSetSize(self.Handle, -1, -1);

            _settled = true;
            var waitFor = new WaitHandle[] { _stop, _wake };
            do
            {
                // Processes are only sampled while the list is open. CPU % needs two samples, so a
                // freshly opened list takes a baseline first and a second sample 0.3 s later.
                List<ProcessRow>? rows = null;
                if (_processesOpen)
                {
                    if (!sampling)
                    {
                        processes.Reset();
                        processes.Sample();
                        sampling = true;
                        vram ??= reader.GpuName is string gpu ? GpuProcessMemory.TryOpen(gpu) : null;
                        if (_stop.WaitOne(300))
                            break;
                    }
                    rows = processes.Sample(vram?.Read());
                }
                else if (sampling)
                {
                    processes.Reset();
                    vram?.Dispose();
                    vram = null;
                    sampling = false;
                }
                ReadAndPublish(reader, peaks, overheat, rows);
            }
            while (WaitHandle.WaitAny(waitFor, PollIntervalMs) != 0); // 0 = stop; 1 = woken early
        }
        finally
        {
            vram?.Dispose();
            peaks.Save();
        }
    }

    private void ReadAndPublish(SensorReader reader, PeakTracker peaks, OverheatTracker overheat, List<ProcessRow>? rows)
    {
        reader.WantedExtras = (Reading)_wantedExtras;
        reader.WantedDrives = _wantedDrives;
        reader.WantsBoard = _wantsBoard && _settled; // it takes a moment to open them
        Readings r;
        try { r = reader.Read(); }
        catch { r = default; }
#if HEAT_TEST
        r = HeatTest.Apply(r); // tests\MiniMon.HeatCheck only: temperatures from a file
#endif
        var hot = overheat.Update(r);
        var highest = peaks.Record(r, _peakHours);
        Publish(View.From(r, highest) with { Status = _status.Update(r, overheated: hot.Count > 0), GpuName = reader.GpuName }, r, highest, hot, rows);
    }

    private void Publish(View view, Readings readings, Peaks peaks, List<HotSpot> hot, List<ProcessRow>? rows)
    {
        bool opened = _sensorsOpen;
        try
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(() =>
                {
                    _history.Add(readings);
                    (_latest, _latestPeaks) = (readings, peaks);
                    _log?.Add(readings, _lastFps, _lastLow, _lastFps is > 0 and float rate ? 1000 / rate : null);
                    _alerts.Update(readings, view.Status, Environment.TickCount64);
                    WatchGames(readings);
                    UpdateTray();
                    if (_settings.Look.Graphs.Place != GraphPlace.Off)
                        Invalidate(); // they move even when no value changes
                    RedrawModules(onlyGraphs: true);
                    LookForTemperatures(view, opened);
                    Apply(view);
                    LookAtBoard(readings);
                    BoardChanged();
                    UpdateModelMotion();
                    ApplyOverheat(hot);
                    if (rows is not null && _processesOpen)
                        _processPanel.SetRows(rows);
                    KeepOnTop();
                });
        }
        catch (InvalidOperationException) { /* window is closing (includes ObjectDisposedException) */ }
    }

    private void Apply(View view)
    {
        // What comes from frames is tracked by the window, not the sensor thread.
        view = view with { Fps = _fpsDisplay, Extra = view.Extra.With(LookColor.LowFps, _lowDisplay).With(LookColor.FrameTime, _frameDisplay) };
        if (view == _view)
            return;
        bool otherWidth = view.LargeMemory != _view.LargeMemory;
        bool otherMessage = _settings.ShowStatus && view.Status != _view.Status;
        _view = view;
        bool otherName = view.GpuName is { Length: > 0 } && view.GpuName != _settings.GpuName;
        if (otherName)
        {
            _settings.GpuName = view.GpuName;
            _pictures.CardChanged();
        }
        if (otherMessage)
            MessageChanged();
        else if (otherWidth || otherName && _readout.Contents != ReadoutContents)
            ReadoutChanged();
        Invalidate();
        RedrawModules(onlyGraphs: false);
        if (HasReadings)
            return;
        HasReadings = true; // from now on, a module that shows more or less gets larger or smaller
        UpdateNeedForPictures(); // there may be new hardware since last time
    }

    /// <summary>The first readings have been shown: until then, what's shown isn't what will be.</summary>
    internal bool HasReadings { get; private set; }

    // ---- layout and painting ---------------------------------------------------------------

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutReadout();
        UpdateTab();
        MoveModulesAlong();
        if (_settings is not null && SeeThrough)
            DrawSeeThrough(); // at once, not after the drag
    }

    /// <summary>
    /// Fits the readout to the window: arranged the way that gives the largest text in the space for it
    /// (a wide, low window gets one line, a tall, narrow one the values below each other), at the
    /// largest text size that fits, and spread over the room that's left. Fonts are only recreated when
    /// the layout or the size actually changes.
    /// </summary>
    private void LayoutReadout()
    {
        if (_menu is null || _readout is null || _processPanel is null || _closing || _switchingDesign)
            return; // during construction or teardown, or halfway through a design switch

        LayoutProcessPanel();
        var area = ReadoutArea;
        if (area.Width <= 0 || area.Height <= 0)
            return;

        if (_ways.Count == 0)
            MeasureReadouts();
        // What was moved from its place stays there among the rest, until the user resizes the window.
        var way = (_settings.Look.MovesKey.Length > 0 || _movedScale is not null ? _ways.Find(w => w.Name == _settings.Arranged) : null) ?? Way.BestIn(_ways, area.Size);
        float target = _scale * Math.Max(way.LeastZoom, way.ZoomIn(area.Size));
        if (_readout.IsEmpty || way.Base.Width <= 1)
            target = _readoutScale; // all released: nothing to fit
        // The window was made for this text size: rounding in the zoom shouldn't make it another.
        if (_movedScale is float was && way.Name == _settings.Arranged)
        {
            using var same = NewReadout(was, way.Name);
            if (same.Size.Width <= area.Width && same.Size.Height <= area.Height)
                target = was;
        }
        else if (_fitScale is float made)
        {
            using var same = NewReadout(made, way.Name);
            var size = same.Size;
            if (size.Width <= area.Width && size.Height <= area.Height && (size.Width == area.Width || size.Height == area.Height))
                target = made;
        }
        bool otherLayout = way.Name != _way?.Name || _readout.Contents != ReadoutContents || _readout.FontsKey != _settings.Look.FontsKey || _readout.GridKey != _settings.Look.Grid.Key;
        if (otherLayout || Math.Abs(target - _readoutScale) > 0.005f)
        {
            // Text doesn't scale perfectly linearly (hinting); step down until the measured readout fits.
            var next = NewReadout(target, way.Name);
            for (int i = 0; i < 10 && (next.Size.Width > area.Width || next.Size.Height > area.Height); i++)
            {
                next.Dispose();
                target *= 0.97f;
                next = NewReadout(target, way.Name);
            }
            _readout.Dispose();
            _readout = next;
            _readoutScale = target;
            _way = way;
        }

        if (_movedExtra is Size kept && _readoutScale == _movedScale)
            _readout.SpreadBy(kept);
        if (_movedExtra is null || _readout.Extent.Width > area.Width || _readout.Extent.Height > area.Height)
            _readout.SpreadTo(area.Size);
        _readoutOrigin = new Point(area.Left + (area.Width - _readout.Extent.Width) / 2,
                                   area.Top + (area.Height - _readout.Extent.Height) / 2);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_closing)
            return;
        if (SeeThrough)
        {
            ScheduleDrawing();
            return;
        }
        e.Graphics.Clear(Palette.Background);
        PaintContents(e.Graphics);
    }

    /// <summary>Draws everything but the background and the process list.</summary>
    private void PaintContents(Graphics g)
    {
        PaintBoxes(g);
        PaintText(g);
        if (_minimal)
        {
            PaintGearAndFrame(g);
            return;
        }

        PaintTitleLine(g);
        // Classic 1px sunken bevel around the readout, with the Windows 9x shadow gray (modern
        // SystemColors.ControlDark is too pale).
        int bottom = ClientSize.Height - ListBelow - S(4);
        int l = ContentLeft + S(4), t = TitleHeight + ListAbove + S(4), r = ContentRight - S(4) - 1, b = bottom - 1;
        g.DrawLine(Pens.Gray, l, t, r, t);
        g.DrawLine(Pens.Gray, l, t, l, b);
        g.DrawLine(Pens.White, l, b, r, b);
        g.DrawLine(Pens.White, r, t, r, b);
        PaintFrame(g);
    }

    /// <summary>What goes below the text: a frame setup's boxes, and the graphs.</summary>
    private void PaintBoxes(Graphics g)
    {
        _readout.PaintBoxes(g, _readoutOrigin, _minimal, Behind);
        _readout.PaintPictures(g, _readoutOrigin, _view, Palette, _pictures, IsDrawnMoving);
        PaintBoard(g);
        _readout.PaintGraphs(g, _readoutOrigin, _history, Palette, _minimal, _graphHover.Mark, Behind);
    }

    // ---- graphs ----------------------------------------------------------------------------

    private readonly GraphHistory _history = new();
    private readonly GraphHover _graphHover;

    // A graph's edge being dragged: which way, and where it started.
    private (bool Wider, bool Taller) _graphEdge;
    private Point _graphGrip;
    private GraphLook _graphBefore;
    private float _graphScale;

    private (bool Wider, bool Taller) GraphEdgeAt(Point p) => _readout.GraphEdgeAt(p - (Size)_readoutOrigin);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || GearButton.Contains(e.Location) || GraphEdgeAt(e.Location) is var edge && edge == default)
            return;
        _graphEdge = edge;
        _graphGrip = MouseAt();
        _graphScale = _readoutScale;
        _graphBefore = _settings.Look.Graphs;
        if (_graphBefore.Height == 0) // as tall as suits its place: it's that many px
            _graphBefore = _graphBefore with { Height = Math.Max(GraphLook.MinHeight, (int)Math.Round(_readout.GraphHeight / _graphScale)) };
    }

    /// <summary>Makes the graphs as wide or tall as the mouse says. They're all the same size.</summary>
    private void DragGraphEdge()
    {
        var mouse = MouseAt();
        var look = _settings.Look;
        var next = look.Graphs;
        if (_graphEdge.Wider)
            next = next with { Width = Math.Clamp(_graphBefore.Width + (int)Math.Round((mouse.X - _graphGrip.X) / _graphScale), GraphLook.MinWidth, GraphLook.MaxWidth) };
        if (_graphEdge.Taller)
            next = next with { Height = Math.Clamp(_graphBefore.Height + (int)Math.Round((mouse.Y - _graphGrip.Y) / _graphScale), GraphLook.MinHeight, GraphLook.MaxHeight) };
        if (next == look.Graphs)
            return;
        look.Graphs = next;
        ApplyLook();
        _appearance?.FillIn();
    }

    private void PaintText(Graphics g)
    {
        _readout.Paint(g, _readoutOrigin, _view, Palette, SeeThrough ? BackgroundOpacity : 1, SeeThrough, Behind, DividerRoom);
        PaintHeat(g);
    }

    /// <summary>What the dividers' height goes by: the readings' part of the window, and the background's size.</summary>
    private DividerRoom DividerRoom
    {
        get
        {
            var edges = _minimal ? _settings.Look.BackgroundEdges.Scaled(_scale) : default;
            if (_processesOpen) // not into the list, which is between the readings and that edge
                edges = _listAbove ? edges with { Top = Math.Min(edges.Top, 0) } : edges with { Bottom = Math.Min(edges.Bottom, 0) };
            var content = Rectangle.FromLTRB(ContentLeft, TitleHeight + Around.Top + ListAbove, ContentRight, ClientSize.Height - Around.Bottom - ListBelow);
            // Beyond the background only where there's nothing else: not in the list, or the classic design's title line.
            int top = !_minimal || ListAbove > 0 ? content.Top : 0, bottom = !_minimal || ListBelow > 0 ? content.Bottom : ClientSize.Height;
            return new DividerRoom(content, edges, Rectangle.FromLTRB(0, top, ClientSize.Width, bottom), _scale);
        }
    }

    private void PaintGearAndFrame(Graphics g)
    {
        PaintGear(g);
        PaintFrame(g);
    }

    private Color FrameColor => FrameColorOver(Behind);

    /// <summary>The user's own frame around the window, if any.</summary>
    private void PaintFrame(Graphics g)
    {
        double strength = Chrome.FrameStrength(_settings.Look, _minimal, IsLive, BackgroundOpacity);
        if (strength <= 0)
            return;
        var color = strength >= 1 ? FrameColor : Color.FromArgb((int)Math.Round(255 * strength), FrameColor);
        Chrome.PaintFrame(g, Chrome.Frame(_settings.Look, _minimal, _scale, ClientSize), Chrome.FrameWidth(_settings.Look.BorderWidth, _minimal), color, _minimal && _settings.Look.Rounded ? S(8) : 0);
    }

    /// <summary>The system menu look, without the separator line it draws under a menu bar (it sits in the title line).</summary>
    private sealed class BorderlessMenuRenderer : ToolStripSystemRenderer
    {
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
        }
    }

    /// <summary>Dark menus for the minimal design, with a light check mark and submenu arrow.</summary>
    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkMenuColors()) => RoundedEdges = false;

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) =>
            TextRenderer.DrawText(e.Graphics, "✓", e.Item.Font, e.ImageRectangle, Palette.Dark.Normal,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Palette.Dark.Normal;
            base.OnRenderArrow(e);
        }
    }

    private sealed class DarkMenuColors : ProfessionalColorTable
    {
        private static readonly Color Back = Color.FromArgb(0x2B, 0x2B, 0x2D);
        private static readonly Color Hover = Color.FromArgb(0x3D, 0x3D, 0x40);
        private static readonly Color Line = Color.FromArgb(0x45, 0x45, 0x48);

        public override Color ToolStripDropDownBackground => Back;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
        public override Color MenuBorder => Line;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Hover;
        public override Color MenuItemPressedGradientEnd => Hover;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Back;
        public override Color CheckBackground => Back;
        public override Color CheckSelectedBackground => Hover;
        public override Color CheckPressedBackground => Hover;
    }

    // ---- native ----------------------------------------------------------------------------

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const int GWL_EXSTYLE = -20, WS_EX_TOPMOST = 0x8, WS_EX_LAYERED = 0x80000;
    private const uint GW_HWNDPREV = 3;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_CLOAKED = 14, DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int DWMWA_COLOR_DEFAULT = unchecked((int)0xFFFFFFFF), DWMWA_COLOR_NONE = unchecked((int)0xFFFFFFFE);
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010,
                       SWP_FRAMECHANGED = 0x0020, SWP_NOOWNERZORDER = 0x0200;
    private const int WM_GETMINMAXINFO = 0x0024, WM_NCCALCSIZE = 0x0083, WM_NCHITTEST = 0x0084, WM_NCACTIVATE = 0x0086, WM_NCRBUTTONUP = 0x00A5,
                      WM_SIZING = 0x0214, WM_MOVING = 0x0216, WM_NCMOUSEMOVE = 0x00A0;
    private const int WS_CAPTION = 0x00C00000, WS_POPUP = unchecked((int)0x80000000);
    private const int WMSZ_TOP = 3, WMSZ_TOPLEFT = 4, WMSZ_TOPRIGHT = 5;
    private const int HTCLIENT = 1, HTCAPTION = 2, HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13, HTTOPRIGHT = 14,
                      HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
    private const int SM_CYCAPTION = 4, SM_CYSIZEFRAME = 33, SM_CXPADDEDBORDER = 92;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NCCALCSIZE_PARAMS
    {
        public RECT Rect0, Rect1, Rect2;
        public IntPtr Pos;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int index);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hWnd, ref Point point);

    [DllImport("user32.dll")]
    private static extern int GetWindowThreadProcessId(IntPtr hWnd, out int processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out RECT value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, nint minimum, nint maximum);
}
