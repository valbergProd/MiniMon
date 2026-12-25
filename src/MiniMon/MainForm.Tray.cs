using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>The notification area ("tray"): MiniMon can go there altogether, as a small icon (see <see cref="TrayIcon"/>).</summary>
internal sealed partial class MainForm
{
    private TrayIcon? _tray;
    private ContextMenuStrip? _trayMenu;
    private bool _inTray; // only there
    private bool _toldAboutTray;
    private Readings _latest;
    private readonly List<Form> _hiddenWindows = new(); // others of MiniMon's, such as Appearance
    private readonly List<(ToolStripMenuItem Always, ToolStripMenuItem Temperature, ToolStripMenuItem Load)> _trayItems = new();

    private ToolStripMenuItem BuildTrayMenu()
    {
        var always = new ToolStripMenuItem("Always show");
        always.Click += (_, _) => SetTray(!_settings.TrayIcon, _settings.TrayShowsLoad);
        var temperature = new ToolStripMenuItem("Highest temperature");
        temperature.Click += (_, _) => SetTray(_settings.TrayIcon, load: false);
        var load = new ToolStripMenuItem("Highest load");
        load.Click += (_, _) => SetTray(_settings.TrayIcon, load: true);
        _trayItems.Add((always, temperature, load));
        return Submenu("Tray icon", always, new ToolStripSeparator(), temperature, load);
    }

    private void SetTray(bool always, bool load)
    {
        (_settings.TrayIcon, _settings.TrayShowsLoad) = (always, load);
        _settings.Save();
        SyncMenuChecks();
        UpdateTray();
    }

    /// <summary>Shows the icon, with the latest readings, if it should be there.</summary>
    private void UpdateTray()
    {
        if (_closing || !_settings.TrayIcon && !_inTray && !_settings.Locked)
        {
            _tray?.Dispose();
            _tray = null;
            return;
        }
        if (_tray is null)
        {
            _tray = new TrayIcon(TrayMenu);
            _tray.Clicked += () =>
            {
                if (_inTray)
                    RestoreFromTray();
                else
                    RaiseToFront();
            };
        }

        var r = _latest;
        var values = _settings.TrayShowsLoad ? new[] { r.GpuLoad, r.CpuLoad, r.RamLoad } : new[] { r.GpuTemp, r.CpuTemp, r.RamTemp };
        var palette = Palette.Dark with // the user's colors for low, medium and high
        {
            Cool = _settings.Look[LookColor.Low] ?? Palette.Dark.Cool,
            Warm = _settings.Look[LookColor.Medium] ?? Palette.Dark.Warm,
            Hot = _settings.Look[LookColor.High] ?? Palette.Dark.Hot,
        };
        if (values.Max() is float highest)
        {
            string number = _settings.TrayShowsLoad ? $"{highest:0}" : View.Degrees(highest)[..^2];
            _tray.Show(number, palette.Of(View.Threshold((int)MathF.Round(highest))), TraySummary(r));
        }
        else
        {
            _tray.Show("–", Color.Gray, TraySummary(r));
        }
    }

    /// <summary>"GPU: 62°C (45%) | CPU: 58°C (22%) | RAM: 14.2 GB"</summary>
    private string TraySummary(Readings r)
    {
        static string Component(string name, float? temperature, float? load) => (temperature, load) switch
        {
            (float t, float l) => $"{name}: {View.Degrees(t)} ({l:0}%)",
            (float t, null) => $"{name}: {View.Degrees(t)}",
            (null, float l) => $"{name}: {l:0}%",
            _ => $"{name}: {View.Missing}",
        };
        string ram = r.RamUsedMB is double used ? $"RAM: {used / 1024:0.0} GB" : $"RAM: {View.Missing}";
        string log = _log is null ? "" : $"\nLogging since {_log.Started:HH:mm}";
        return $"{Component("GPU", r.GpuTemp, r.GpuLoad)} | {Component("CPU", r.CpuTemp, r.CpuLoad)} | {ram}{log}";
    }

    private ContextMenuStrip TrayMenu
    {
        get
        {
            if (_trayMenu is not null)
                return _trayMenu;
            var restore = new ToolStripMenuItem("Restore") { Font = new Font(_menuFont, FontStyle.Bold) };
            restore.Click += (_, _) => RestoreFromTray();
            var minimize = new ToolStripMenuItem("Minimize to tray");
            minimize.Click += (_, _) => MinimizeToTray();
            var exit = new ToolStripMenuItem("Exit");
            exit.Click += (_, _) => Close();
            _trayMenu = new ContextMenuStrip { ShowImageMargin = false, Font = _menuFont };
            var unlock = new ToolStripMenuItem("Lock");
            unlock.Click += (_, _) => SetLocked(!_settings.Locked);
            _trayMenu.Items.AddRange(new ToolStripItem[] { restore, minimize, unlock, new ToolStripSeparator(), exit });
            _trayMenu.Opening += (_, _) =>
            {
                (restore.Visible, minimize.Visible) = (_inTray, !_inTray);
                unlock.Text = _settings.Locked ? "Unlock" : "Lock (clicks go through)";
                StyleMenu(_trayMenu, new DarkMenuRenderer(), Palette.Dark.Normal);
            };
            return _trayMenu;
        }
    }

    /// <summary>Settings → Minimize to tray: only the icon is left. Readings, alerts and logging go on.</summary>
    private void MinimizeToTray()
    {
        if (_inTray)
            return;
        _inTray = true;
        _settings.InTray = true;
        _settings.Save();
        foreach (var window in Application.OpenForms.Cast<Form>().Where(f => f.Visible && f != this && f is not (ModuleForm or ProcessTab or SearchTab or LockButton or OverlayForm)).ToList())
        {
            _hiddenWindows.Add(window);
            window.Hide();
        }
        Hide();
        RefreshModules();
        UpdateTray();
        if (_toldAboutTray || _quietly)
            return;
        _toldAboutTray = true;
        _tray?.Tell("MiniMon is down here", "Click the icon to bring it back.");
    }

    private void RestoreFromTray()
    {
        if (!_inTray)
            return;
        _inTray = false;
        _settings.InTray = false;
        _settings.Save();
        Show();
        foreach (var window in _hiddenWindows.Where(w => !w.IsDisposed))
            window.Show();
        _hiddenWindows.Clear();
        RefreshModules();
        UpdateTab();
        UpdateTray();
        if (!_quietly)
            RaiseToFront();
        else if (_settings.HoverOver)
            RaiseToTopmost();
    }

    private void RaiseToFront()
    {
        if (_settings.HoverOver)
            RaiseToTopmost();
        Activate();
        RaiseTab();
    }

    // ---- started again ---------------------------------------------------------------------

    /// <summary>Sent to the MiniMon that's running when another is started: it may be in the tray, with no window to bring to the front.</summary>
    internal static readonly int ShowMessage = RegisterWindowMessage("MiniMon.Show");

    /// <summary>Sent by the installer, and the uninstaller, for MiniMon to close (see <see cref="Program"/>).</summary>
    internal static readonly int ExitMessage = RegisterWindowMessage("MiniMon.Exit");

    /// <summary>Lets them through from one without administrator rights.</summary>
    private void AllowShowMessage()
    {
        ChangeWindowMessageFilterEx(Handle, ShowMessage, 1 /* MSGFLT_ALLOW */, IntPtr.Zero);
        ChangeWindowMessageFilterEx(Handle, ExitMessage, 1, IntPtr.Zero);
    }

    private void ShowAgain()
    {
        _overlayShown = true; // a hotkey may have hidden it
        if (_inTray)
            RestoreFromTray();
        else
            RaiseToFront();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegisterWindowMessage(string name);

    [DllImport("user32.dll")]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr window, int message, int action, IntPtr info);
}
