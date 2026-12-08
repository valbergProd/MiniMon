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
internal sealed class MainForm : Form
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
        public required int Width;
        public required bool OnLeft;
    }
    private readonly List<HeatPanel> _heat = new();
    private int _heatLeft, _heatRight;
    private Font? _heatFont;
    private int _heatFontKey;

    private readonly float _scale;
    private readonly Font _menuFont;
    private readonly Font _gearFont;
    private readonly Font _smallFont; // labels on the overheat panels
    private readonly MenuStrip _menu;
    private readonly ContextMenuStrip _gearMenu;
    private long _gearMenuClosedByClick = long.MinValue / 2;
    private readonly Size _baseReadoutSize; // readout size at the default text size
    private readonly Size _smallestReadoutSize; // readout size at the smallest text size
    private readonly AppSettings _settings;
    private readonly List<ToolStripMenuItem> _hoverItems = new();
    private readonly List<ToolStripMenuItem> _classicItems = new();
    private readonly List<ToolStripMenuItem> _minimalItems = new();
    private readonly List<(ToolStripMenuItem Item, int Hours)> _peakItems = new();
    private readonly List<ToolStripMenuItem> _showFpsItems = new();
    private readonly List<(ToolStripMenuItem Item, FpsCorner Corner)> _overlayItems = new();
    private readonly System.Windows.Forms.Timer _fpsTimer = new() { Interval = 500 };
    private FpsMeter? _fpsMeter;
    private bool _fpsFailed;
    private FpsOverlay? _overlay;
    private IntPtr _fpsWindow; // the last window in front that isn't MiniMon's
    private Display _fpsDisplay = Display.Blank;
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
        _gearFont = new Font("Segoe UI Symbol", 14f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _smallFont = new Font("Tahoma", 11f * _scale, FontStyle.Regular, GraphicsUnit.Pixel);

        var settingsMenu = new ToolStripMenuItem("Settings");
        settingsMenu.DropDownItems.AddRange(BuildSettingsItems());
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
        // Clicking the gear while the menu is open closes it: the press closes the menu, so the
        // release that follows mustn't open it again.
        _gearMenu.Closed += (_, e) =>
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.AppClicked && GearButton.Contains(PointToClient(Cursor.Position)))
                _gearMenuClosedByClick = Environment.TickCount64;
        };
        var context = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true, Font = _menuFont };
        context.Items.AddRange(BuildSettingsItems());
        ContextMenuStrip = context;

        _processPanel = new ProcessPanel(_scale, _settings.ProcessSort, _settings.ProcessSortDescending) { Visible = false };
        _processPanel.SortChanged += () =>
        {
            _settings.ProcessSort = _processPanel.Sort;
            _settings.ProcessSortDescending = _processPanel.Descending;
            _settings.Save();
        };
        _processPanel.RefreshRequested += () => _wake.Set();
        Controls.Add(_processPanel);
        _processesOpen = _settings.ProcessesEnabled && _settings.ProcessesOpen;
        _tab = new ProcessTab(_scale);
        _tab.Toggle += () => SetProcessListOpen(!_processesOpen);
        _search = new SearchTab(_scale);
        _search.SearchChanged += text => _processPanel.Filter = text;

        // Default size fits the readout at its normal text size; the window can be resized from
        // there and the text follows (see LayoutReadout).
        _readout = new Readout(_scale);
        _readoutScale = _scale;
        _baseReadoutSize = _readout.Size;
        using (var smallest = new Readout(_scale * MinZoom)) // text doesn't shrink exactly proportionally (hinting)
            _smallestReadoutSize = smallest.Size;
        ApplyDesign(_settings.Minimal, fitWindow: true);
        if (_settings.Size is Size savedSize && _settings.LayoutVersion is >= 3 and <= LayoutVersion)
        {
            // From an older layout: swap its margins for the current ones, so the text stays the same size.
            Size before = ChromeFor(_settings.LayoutVersion), now = ChromeFor(LayoutVersion);
            savedSize = new Size(savedSize.Width - S(before.Width - now.Width), savedSize.Height - S(before.Height - now.Height));
            // The saved size is without the process list; add it back if the list was open.
            int listHeight = _processesOpen ? ProcessPanelHeight : 0;
            Size = new Size(Math.Max(savedSize.Width, MinimumSize.Width), Math.Max(savedSize.Height + listHeight, MinimumSize.Height));
        }

        ApplyHoverOver();
        if (_settings.Location is Point saved && IsOnScreen(saved))
        {
            StartPosition = FormStartPosition.Manual;
            Location = saved;
        }
        else
        {
            StartPosition = FormStartPosition.WindowsDefaultLocation;
        }
        LayoutReadout();

        _fpsTimer.Tick += (_, _) => TickFps();
        UpdateFps();
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    // Title line geometry (classic): icon, "MiniMon", the Settings menu, and × at the right edge.
    private int TitleHeight => _minimal ? 0 : S(30);
    private int TitleTextX => S(34);
    private Rectangle CloseButton => new(ClientSize.Width - S(46), 0, S(46), TitleHeight);

    // The window's normal content sits between the overheat panels, if any are showing.
    private int ContentLeft => _heatLeft;
    private int ContentRight => ClientSize.Width - _heatRight;

    // Gear (minimal): a small square in the top-right corner, with its own column so it never
    // overlaps the table.
    private int GearBox => S(18);
    private int GearColumn => _minimal ? GearBox + S(2) : 0;
    private Rectangle GearButton => new(ContentRight - S(4) - GearBox, S(4), GearBox, GearBox);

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

    // Process list: it opens at the bottom of the window; its button is a tab just below the window.
    private bool ProcessesEnabled => _settings.ProcessesEnabled;
    private int ProcessPanelHeight => S(188);
    private int ListHeight => _processesOpen ? ProcessPanelHeight : 0;

    private Size ClientSizeFor(Size readout) => new(
        _heatLeft + PadX * 2 + readout.Width + GearColumn + _heatRight,
        TitleHeight + PadTop + readout.Height + PadBottom + ListHeight);

    private Rectangle ReadoutArea =>
        Rectangle.FromLTRB(ContentLeft + PadX, TitleHeight + PadTop, ContentRight - PadX - GearColumn,
                           ClientSize.Height - ListHeight - PadBottom);

    private Palette Palette => _minimal ? Palette.Dark : Palette.Classic;

    private bool IsOnScreen(Point location)
    {
        // Require the top of the window to be on some monitor, so a removed display can't hide it.
        var top = new Rectangle(location, new Size(Width, S(20)));
        return Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(top));
    }

    // ---- settings menu ---------------------------------------------------------------------

    /// <summary>One copy of the Settings menu: Hover over, Top temp (period), Design (Classic / Minimal), Exit.</summary>
    private ToolStripItem[] BuildSettingsItems()
    {
        var hover = new ToolStripMenuItem("Hover over");
        hover.Click += (_, _) => SetHoverOver(!_settings.HoverOver);
        _hoverItems.Add(hover);

        var topTemp = new ToolStripMenuItem("Top temp");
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

        var classic = new ToolStripMenuItem("Classic");
        classic.Click += (_, _) => SetDesign(minimal: false);
        _classicItems.Add(classic);
        var minimal = new ToolStripMenuItem("Minimal");
        minimal.Click += (_, _) => SetDesign(minimal: true);
        _minimalItems.Add(minimal);
        var design = new ToolStripMenuItem("Design");
        design.DropDownItems.AddRange(new ToolStripItem[] { classic, minimal });
        if (design.DropDown is ToolStripDropDownMenu designMenu)
        {
            designMenu.ShowImageMargin = false;
            designMenu.ShowCheckMargin = true;
        }

        var processes = new ToolStripMenuItem("Process list");
        processes.Click += (_, _) => SetProcessesEnabled(!_settings.ProcessesEnabled);
        _processItems.Add(processes);

        var showFps = new ToolStripMenuItem("Show FPS");
        showFps.Click += (_, _) => SetShowFps(!_settings.ShowFps);
        _showFpsItems.Add(showFps);

        var overlay = new ToolStripMenuItem("FPS overlay");
        foreach (var (corner, label) in new[]
        {
            (FpsCorner.Off, "Off"), (FpsCorner.TopLeft, "Top left"), (FpsCorner.TopRight, "Top right"),
            (FpsCorner.BottomLeft, "Bottom left"), (FpsCorner.BottomRight, "Bottom right"),
        })
        {
            var choice = new ToolStripMenuItem(label);
            choice.Click += (_, _) => SetFpsOverlay(corner);
            _overlayItems.Add((choice, corner));
            overlay.DropDownItems.Add(choice);
        }
        if (overlay.DropDown is ToolStripDropDownMenu overlayMenu)
        {
            overlayMenu.ShowImageMargin = false;
            overlayMenu.ShowCheckMargin = true;
        }

        var exit = new ToolStripMenuItem("Exit");
        exit.Click += (_, _) => Close();

        return new ToolStripItem[] { hover, topTemp, processes, showFps, overlay, design, new ToolStripSeparator(), exit };
    }

    private void SyncMenuChecks()
    {
        foreach (var item in _hoverItems) item.Checked = _settings.HoverOver;
        foreach (var item in _processItems) item.Checked = _settings.ProcessesEnabled;
        foreach (var item in _showFpsItems) item.Checked = _settings.ShowFps;
        foreach (var (item, corner) in _overlayItems) item.Checked = corner == _settings.FpsOverlay;
        foreach (var (item, hours) in _peakItems) item.Checked = hours == _settings.PeakHours;
        foreach (var item in _classicItems) item.Checked = !_minimal;
        foreach (var item in _minimalItems) item.Checked = _minimal;
    }

    /// <summary>Period for the "(…°C top)" peak; the next poll (within 2 s) shows it.</summary>
    private void SetPeakHours(int hours)
    {
        _settings.PeakHours = hours;
        _settings.Save();
        _peakHours = hours;
        SyncMenuChecks();
    }

    // ---- FPS -------------------------------------------------------------------------------

    /// <summary>Settings → Show FPS: the app in front's frame rate, next to CPU.</summary>
    private void SetShowFps(bool on)
    {
        _settings.ShowFps = on;
        _settings.Save();
        _fpsFailed = false; // turning it on again retries a frame counter that couldn't start
        UpdateFps();
        SyncMenuChecks();
    }

    /// <summary>Settings → FPS overlay: off, or the corner of the game's screen it sits in.</summary>
    private void SetFpsOverlay(FpsCorner corner)
    {
        _settings.FpsOverlay = corner;
        _settings.Save();
        _fpsFailed = false;
        UpdateFps();
        SyncMenuChecks();
    }

    /// <summary>
    /// Starts the frame counter and its twice-a-second update while the readout or the overlay
    /// shows FPS, and stops both (ending the trace session) when neither does, so FPS costs
    /// nothing while it's off.
    /// </summary>
    private void UpdateFps()
    {
        bool wanted = _settings.ShowFps || _settings.FpsOverlay != FpsCorner.Off;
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

        SetFpsDisplay(_settings.ShowFps ? View.FpsOf(fps) : Display.Blank);

        // The overlay is for games: only over a window that fills its screen.
        if (_settings.FpsOverlay != FpsCorner.Off && fps is float f && FillsScreen(window, out var screen))
        {
            _overlay ??= new FpsOverlay(_scale);
            _overlay.ShowText($"{(int)MathF.Round(f)} FPS", screen, _settings.FpsOverlay);
        }
        else
        {
            _overlay?.Hide();
        }
    }

    private void SetFpsDisplay(Display fps)
    {
        if (fps == _fpsDisplay)
            return;
        _fpsDisplay = fps;
        Apply(_view);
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
        SyncMenuChecks();
        if (ListHeight != before)
            ResizeHeightBy(ListHeight - before);
        UpdateTab();
    }

    /// <summary>Opens or closes the list; the window grows or shrinks downward by exactly its height.</summary>
    private void SetProcessListOpen(bool open)
    {
        if (open == _processesOpen || !ProcessesEnabled)
            return;
        _processesOpen = open;
        _settings.ProcessesOpen = open;
        _settings.Save();
        if (open)
            _wake.Set(); // sample right away instead of at the next 2-second tick
        else
            _processPanel.Clear();
        ResizeHeightBy(open ? ProcessPanelHeight : -ProcessPanelHeight);
        UpdateTab();
    }

    /// <summary>
    /// Keeps the process list's arrow centered just below the readout: below the window when the list
    /// is closed, and in the same spot, on the list's top edge, when it's open. While the list is open,
    /// its search field hangs below the window's bottom-left corner. Both are hidden when the feature
    /// is off or the window is minimized. At the bottom of the screen they tuck up over the window's
    /// edge so they stay reachable.
    /// </summary>
    private void UpdateTab()
    {
        if (_closing || !IsHandleCreated)
            return;
        if (!ProcessesEnabled || !Visible || WindowState == FormWindowState.Minimized)
        {
            _tab.Hide();
            _search.Hide();
            return;
        }
        _tab.SetState(_processesOpen, _minimal);
        // The visible frame: a sizable window's bounds include an invisible resize border.
        if (DwmGetWindowAttribute(Handle, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, Marshal.SizeOf<RECT>()) != 0)
            GetWindowRect(Handle, out frame);
        var content = RectangleToScreen(new Rectangle(ContentLeft, 0, ContentRight - ContentLeft, 1));
        var size = _tab.TabSize;
        int x = content.Left + (content.Width - size.Width) / 2;
        // On the readout's bottom edge, its tip just overlapping the window, open or closed: an open
        // list grows the window down past it.
        int y = Math.Min(frame.Bottom - ListHeight - S(4), Screen.FromHandle(Handle).WorkingArea.Bottom - size.Height);
        _tab.Bounds = new Rectangle(new Point(x, y), size);
        if (_tab.Owner is null)
            _tab.Owner = this;
        if (!_tab.Visible)
            _tab.Show();

        if (_processesOpen)
        {
            var searchSize = _search.TabSize;
            int searchY = Math.Min(frame.Bottom, Screen.FromHandle(Handle).WorkingArea.Bottom - searchSize.Height);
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
        foreach (var tab in new Form[] { _search, _tab })
        {
            if (tab.Visible)
                SetWindowPos(tab.Handle, _settings.HoverOver ? HWND_TOPMOST : IntPtr.Zero /* HWND_TOP */, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    protected override void OnLocationChanged(EventArgs e)
    {
        base.OnLocationChanged(e);
        UpdateTab();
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
        if (delta > 0 && bounds.Bottom + below > screen.Bottom)
            bounds.Y = Math.Max(screen.Top, screen.Bottom - below - bounds.Height);
        Bounds = bounds;
        UpdateMinimumSize();
        LayoutReadout();
    }

    private void UpdateMinimumSize() =>
        MinimumSize = SizeFromClientSize(ClientSizeFor(_smallestReadoutSize));

    private void LayoutProcessPanel()
    {
        bool show = _processesOpen && ProcessesEnabled;
        if (show)
            _processPanel.Bounds = new Rectangle(ContentLeft, ClientSize.Height - ProcessPanelHeight, ContentRight - ContentLeft, ProcessPanelHeight);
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
                changed |= shown.Temp != spot.Temp;
                shown.Temp = spot.Temp;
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
            _heat.Add(new HeatPanel { Label = spot.Label, Temp = spot.Temp, Width = width, OnLeft = onLeft });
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
        int top = TitleHeight, bottom = ClientSize.Height - ListHeight;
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
            TextRenderer.DrawText(g, panel.Label, _smallFont, new Point(r.Left + S(8), r.Top + S(6)), Palette.Peak, TextFormatFlags.NoPadding);
            var number = Rectangle.FromLTRB(r.Left + S(6), r.Top + S(18), r.Right - S(6), r.Bottom - S(4));
            TextRenderer.DrawText(g, $"{panel.Temp}°C", HeatFont(number), number, Palette.Hot,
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
        if (!_settings.HoverOver || !IsHandleCreated || WindowState == FormWindowState.Minimized)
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
        var bounds = Bounds;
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
            if (GetWindowRect(w, out var r) && Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom).IntersectsWith(bounds))
                return true;
        }
        return false;
    }

    // ---- design ----------------------------------------------------------------------------

    private void SetDesign(bool minimal)
    {
        if (minimal == _minimal)
            return;
        _settings.Minimal = minimal;
        _settings.Save();
        ApplyDesign(minimal, fitWindow: true);
    }

    /// <summary>
    /// Switches between the classic and minimal design. With <paramref name="fitWindow"/>, the window
    /// is resized around the readout at its current text size, so the text keeps its scale.
    /// </summary>
    private void ApplyDesign(bool minimal, bool fitWindow)
    {
        _minimal = minimal;
        _menu.Visible = !minimal;
        BackColor = Palette.Background;

        ToolStripRenderer renderer = minimal ? new DarkMenuRenderer() : new ToolStripSystemRenderer();
        foreach (var strip in new ToolStrip[] { _gearMenu, ContextMenuStrip!, _processPanel.Menu }.Concat(_menu.Items.OfType<ToolStripMenuItem>().Select(i => i.DropDown)))
            StyleMenu(strip, renderer, minimal ? Palette.Dark.Normal : Color.Black);
        _processPanel.SetTheme(Palette, minimal);
        _search.SetTheme(minimal);
        SyncMenuChecks();

        if (IsHandleCreated)
        {
            ApplyDwmFrame();
            SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }

        MinimumSize = Size.Empty;
        // Set the window size, not ClientSize: before the handle exists WinForms would add a standard
        // frame to a client size, which the minimal design doesn't have.
        if (fitWindow)
            Size = SizeFromClientSize(ClientSizeFor(_readout.Size));
        UpdateMinimumSize();

        // The frame change can leave WinForms' cached client size from before it; re-read the real one.
        if (IsHandleCreated)
            UpdateBounds();
        LayoutReadout();
        Invalidate();
        UpdateTab();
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
        int doNotRound = 1;
        _ = DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref doNotRound, sizeof(int));
        int dark = _minimal ? 1 : 0;
        _ = DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        int border = _minimal ? ColorTranslator.ToWin32(DarkBorder) : DWMWA_COLOR_DEFAULT;
        _ = DwmSetWindowAttribute(Handle, DWMWA_BORDER_COLOR, ref border, sizeof(int));
    }

    // ---- window lifetime -------------------------------------------------------------------

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDwmFrame();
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

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case WM_NCCALCSIZE when m.WParam != IntPtr.Zero:
            {
                if (_minimal)
                {
                    m.Result = IntPtr.Zero; // the whole window is client area
                    return;
                }
                // Let Windows compute the standard frame, then give the caption area to the client.
                var before = Marshal.PtrToStructure<NCCALCSIZE_PARAMS>(m.LParam);
                base.WndProc(ref m);
                var after = Marshal.PtrToStructure<NCCALCSIZE_PARAMS>(m.LParam);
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
        // Drag anywhere but the gear (the process list is its own control).
        return GearButton.Contains(p) ? HTCLIENT : HTCAPTION;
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
        if (_minimal)
            SetGearHot(GearButton.Contains(e.Location));
        else
            SetCloseHot(CloseButton.Contains(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetCloseHot(false);
        SetGearHot(false);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left)
            return;
        if (!_minimal && CloseButton.Contains(e.Location))
            Close();
        else if (_minimal && GearButton.Contains(e.Location))
        {
            if (Environment.TickCount64 - _gearMenuClosedByClick > 1000)
                _gearMenu.Show(this, new Point(GearButton.Right, GearButton.Bottom), ToolStripDropDownDirection.BelowLeft);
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

    private void PaintGear(Graphics g) =>
        TextRenderer.DrawText(g, "⚙", _gearFont, GearButton, _gearHot ? GearHotColor : GearColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        // Started via the admin shortcut (Task Scheduler), Windows doesn't let the window take focus
        // and drops the always-on-top flag it was created with, so it would open behind whatever is
        // in front, e.g. a game. Apply "Hover over" now that the window is shown; without it, raise
        // the window once to the top of the normal windows. Neither steals focus.
        if (_settings.HoverOver)
        {
            RaiseToTopmost();
        }
        else
        {
            TopMost = true;
            TopMost = false;
        }
        UpdateTab();

        _worker = new Thread(PollLoop)
        {
            Name = "MiniMon sensors",
            IsBackground = true,
            Priority = ThreadPriority.BelowNormal,
        };
        _worker.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _stop.Set();
        // End the trace session now: Windows would otherwise keep it running after MiniMon exits.
        _fpsTimer.Stop();
        _fpsMeter?.Dispose();
        _fpsMeter = null;
        if (WindowState == FormWindowState.Normal)
        {
            // Save the window's own size and place: without overheat panels or the open process list.
            _settings.Location = new Point(Left + _heatLeft, Top);
            _settings.Size = new Size(Width - _heatLeft - _heatRight, Height - ListHeight);
            _settings.LayoutVersion = LayoutVersion;
        }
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
            _menuFont.Dispose();
            _gearFont.Dispose();
            _smallFont.Dispose();
            _heatFont?.Dispose();
            _fpsTimer.Dispose();
            _tab.Dispose();
            _search.Dispose();
            _fpsMeter?.Dispose();
            _overlay?.Dispose();
            // _stop and _wake are deliberately not disposed: a worker that outlived the Join may still wait on them.
        }
    }

    // ---- sensor thread ---------------------------------------------------------------------

    private void PollLoop()
    {
        using var reader = new SensorReader();
        var peaks = PeakTracker.Load();
        var overheat = new OverheatTracker();
        var processes = new ProcessSampler();
        bool sampling = false; // whether the process sampler has a baseline for CPU %
        try
        {
            // Staged start so values appear as soon as each source is ready:
            // RAM at once, GPU/CPU after ~0.5 s, DIMM temperature after its SMBus scan (seconds).
            ReadAndPublish(reader, peaks, overheat, rows: null);
            try { reader.Open(); }
            catch { /* hardware library unavailable: RAM still works, the rest shows "—" */ }
            if (_stop.WaitOne(0))
                return;
            ReadAndPublish(reader, peaks, overheat, rows: null);

            try { reader.OpenGpuEngines(); }
            catch { /* GPU load falls back to the driver's utilization */ }
            if (_stop.WaitOne(0))
                return;

            try { reader.OpenDimms(); }
            catch { /* no DIMM temperature */ }
            if (_stop.WaitOne(0))
                return;

            // Opening enumerates a lot of hardware once; release that garbage and the init-only pages
            // before settling in. One-time only: the steady-state loop touches very little memory.
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            using (var self = Process.GetCurrentProcess())
                SetProcessWorkingSetSize(self.Handle, -1, -1);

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
                        if (_stop.WaitOne(300))
                            break;
                    }
                    rows = processes.Sample();
                }
                else if (sampling)
                {
                    processes.Reset();
                    sampling = false;
                }
                ReadAndPublish(reader, peaks, overheat, rows);
            }
            while (WaitHandle.WaitAny(waitFor, PollIntervalMs) != 0); // 0 = stop; 1 = woken early
        }
        finally
        {
            peaks.Save();
        }
    }

    private void ReadAndPublish(SensorReader reader, PeakTracker peaks, OverheatTracker overheat, List<ProcessRow>? rows)
    {
        Readings r;
        try { r = reader.Read(); }
        catch { r = default; }
#if HEAT_TEST
        r = HeatTest.Apply(r); // tests\MiniMon.HeatCheck only: temperatures from a file
#endif
        Publish(View.From(r, peaks.Record(r, _peakHours)), overheat.Update(r), rows);
    }

    private void Publish(View view, List<HotSpot> hot, List<ProcessRow>? rows)
    {
        try
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(() =>
                {
                    Apply(view);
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
        view = view with { Fps = _fpsDisplay }; // FPS is tracked by the window, not the sensor thread
        if (view == _view)
            return;
        _view = view;
        Invalidate();
    }

    // ---- layout and painting ---------------------------------------------------------------

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutReadout();
        UpdateTab();
    }

    /// <summary>
    /// Fits the readout's text to the window: the largest text size whose measured table fits the
    /// space for it, centred in it. Fonts are only recreated when the size actually changes.
    /// </summary>
    private void LayoutReadout()
    {
        if (_menu is null || _readout is null || _processPanel is null || _closing)
            return; // during construction or teardown

        LayoutProcessPanel();
        var area = ReadoutArea;
        if (area.Width <= 0 || area.Height <= 0)
            return;

        float zoom = Math.Max(MinZoom, Math.Min(area.Width / (float)_baseReadoutSize.Width, area.Height / (float)_baseReadoutSize.Height));
        float target = _scale * zoom;
        if (Math.Abs(target - _readoutScale) > 0.005f)
        {
            // Text doesn't scale perfectly linearly (hinting); step down until the measured table fits.
            var next = new Readout(target);
            for (int i = 0; i < 10 && (next.Size.Width > area.Width || next.Size.Height > area.Height); i++)
            {
                next.Dispose();
                target *= 0.97f;
                next = new Readout(target);
            }
            _readout.Dispose();
            _readout = next;
            _readoutScale = target;
        }

        _readoutOrigin = new Point(area.Left + (area.Width - _readout.Size.Width) / 2,
                                   area.Top + (area.Height - _readout.Size.Height) / 2);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (_closing)
            return;
        var g = e.Graphics;
        g.Clear(Palette.Background);
        _readout.Paint(g, _readoutOrigin, _view, Palette);
        PaintHeat(g);

        if (_minimal)
        {
            PaintGear(g);
            return;
        }

        PaintTitleLine(g);
        // Classic 1px sunken bevel around the readout, with the Windows 9x shadow gray (modern
        // SystemColors.ControlDark is too pale).
        int bottom = ClientSize.Height - ListHeight - S(4);
        int l = ContentLeft + S(4), t = TitleHeight + S(4), r = ContentRight - S(4) - 1, b = bottom - 1;
        g.DrawLine(Pens.Gray, l, t, r, t);
        g.DrawLine(Pens.Gray, l, t, l, b);
        g.DrawLine(Pens.White, l, b, r, b);
        g.DrawLine(Pens.White, r, t, r, b);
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
    private const int GWL_EXSTYLE = -20, WS_EX_TOPMOST = 0x8;
    private const uint GW_HWNDPREV = 3;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20, DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWA_BORDER_COLOR = 34;
    private const int DWMWA_CLOAKED = 14, DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    private const int DWMWA_COLOR_DEFAULT = unchecked((int)0xFFFFFFFF);
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010,
                       SWP_FRAMECHANGED = 0x0020, SWP_NOOWNERZORDER = 0x0200;
    private const int WM_NCCALCSIZE = 0x0083, WM_NCHITTEST = 0x0084, WM_NCACTIVATE = 0x0086, WM_NCRBUTTONUP = 0x00A5;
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
