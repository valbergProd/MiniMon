using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// Settings → Lock: MiniMon stays where it is, and clicks go straight through it to what's below. And the
/// hotkeys, which work in any program: for the lock, for the overlay and for hiding all of MiniMon.
/// </summary>
internal sealed partial class MainForm
{
    private readonly List<ToolStripMenuItem> _lockItems = new();
    private bool _toldAboutLock, _quietly;
    private HotkeysForm? _hotkeysForm;

    internal bool IsLocked => _settings.Locked;

    /// <summary>A hotkey brings MiniMon back without taking the focus from the game.</summary>
    protected override bool ShowWithoutActivation => _quietly;

    private ToolStripMenuItem BuildLockItem()
    {
        var item = new ToolStripMenuItem("Lock (clicks go through)");
        item.Click += (_, _) => SetLocked(!_settings.Locked);
        _lockItems.Add(item);
        return item;
    }

    private void SetLocked(bool locked)
    {
        _settings.Locked = locked;
        _settings.Save();
        ApplyTransparency(); // the windows' styles, the modules' too
        UpdateTab();
        UpdateTray(); // the way to unlock it
        SyncMenuChecks();
        if (!locked || _toldAboutLock)
            return;
        _toldAboutLock = true;
        string key = _settings.HotkeyOf(HotkeyAction.Lock) is { IsNone: false } hotkey && !_takenHotkeys.Contains(HotkeyAction.Lock) ? $", press {hotkey}" : "";
        _tray?.Tell("MiniMon is locked", $"Clicks go through it. To unlock it, hold the mouse over it and click Unlock{key}, or right-click this icon.");
    }

    // ---- the button that unlocks it --------------------------------------------------------

    private const int LockRest = 400, LockStay = 700; // ms the mouse rests over MiniMon before it's there, and is away before it's gone

    private LockButton? _lockButton;
    private System.Windows.Forms.Timer? _lockTimer;
    private long? _overSince;
    private long _overLast;

    /// <summary>Watches the mouse while MiniMon is locked: a window that clicks go through isn't told about it.</summary>
    private void UpdateLock()
    {
        if (!_settings.Locked || _closing)
        {
            _lockTimer?.Stop();
            _lockButton?.Hide();
            _overSince = null;
            return;
        }
        if (_lockTimer is null)
        {
            _lockTimer = new System.Windows.Forms.Timer { Interval = 150 };
            // A game that has hidden the pointer uses the mouse for something else.
            _lockTimer.Tick += (_, _) => WatchLock(PointerShown() ? Cursor.Position : null);
        }
        _lockTimer.Start();
    }

    /// <summary>Shows the button on the window the mouse rests over, MiniMon's own or a module's, and hides it when the mouse has left.</summary>
    private void WatchLock(Point? mouse)
    {
        if (!_settings.Locked || _closing)
            return;
        long now = Environment.TickCount64;
        Rectangle? over = null;
        if (mouse is Point at && Visible && !_inTray && WindowState != FormWindowState.Minimized)
        {
            if (_lockButton is { Visible: true } button && button.Bounds.Contains(at))
            {
                _overLast = now;
                return;
            }
            foreach (var window in _modules.Values.Where(m => m.Visible).Cast<Form>().Append(this))
            {
                var bounds = window is ModuleForm module ? module.VisibleBounds : VisibleBounds;
                if (bounds.Contains(at) && !IsCovered(window.Handle, at))
                {
                    over = bounds;
                    break;
                }
            }
        }
        if (over is not Rectangle place)
        {
            _overSince = null;
            if (now - _overLast > LockStay || !Visible)
                _lockButton?.Hide();
            return;
        }
        _overLast = now;
        _overSince ??= now;
        if (now - _overSince < LockRest)
            return;
        if (_lockButton is null)
        {
            _lockButton = new LockButton(_scale) { Owner = this };
            _lockButton.Unlock += () => SetLocked(false);
        }
        var size = _lockButton.ButtonSize;
        var screen = Screen.FromRectangle(place).Bounds;
        int x = Math.Clamp(place.Right - size.Width - S(4), screen.Left, screen.Right - size.Width);
        int y = Math.Clamp(place.Top + (place.Height > size.Height * 2 ? S(4) : (place.Height - size.Height) / 2), screen.Top, screen.Bottom - size.Height);
        _lockButton.Bounds = new Rectangle(new Point(x, y), size);
        if (!_lockButton.Visible)
            _lockButton.Show();
        SetWindowPos(_lockButton.Handle, _settings.HoverOver ? HWND_TOPMOST : IntPtr.Zero /* HWND_TOP */, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    /// <summary>Whether another program's window is in front of this one there.</summary>
    private static bool IsCovered(IntPtr window, Point at)
    {
        for (var above = GetWindow(window, 3 /* GW_HWNDPREV */); above != IntPtr.Zero; above = GetWindow(above, 3))
        {
            if (!IsWindowVisible(above) || !GetWindowRect(above, out RECT r) || at.X < r.Left || at.X >= r.Right || at.Y < r.Top || at.Y >= r.Bottom)
                continue;
            GetWindowThreadProcessId(above, out uint process);
            if (process == (uint)Environment.ProcessId || WindowLayer.IsClickThrough(above))
                continue;
            if (DwmGetWindowAttribute(above, 14 /* DWMWA_CLOAKED: there, but not shown */, out int cloaked, 4) == 0 && cloaked != 0)
                continue;
            return true;
        }
        return false;
    }

    private static bool PointerShown()
    {
        var info = new CursorInfo { Size = Marshal.SizeOf<CursorInfo>() };
        return !GetCursorInfo(ref info) || info.Flags == 1 /* CURSOR_SHOWING */;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorInfo { public int Size, Flags; public IntPtr Cursor; public int X, Y; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorInfo(ref CursorInfo info);


    // ---- hotkeys ---------------------------------------------------------------------------

    private const int WM_HOTKEY = 0x0312, FirstHotkey = 0x4D4D; // any number that's MiniMon's own

    /// <summary>The hotkeys another program has taken already.</summary>
    private readonly HashSet<HotkeyAction> _takenHotkeys = new();

    /// <summary>Asks Windows for the hotkeys, in place of those it had; they belong to the window, so again when that's made anew.</summary>
    private void RegisterHotkeys()
    {
        _takenHotkeys.Clear();
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            UnregisterHotKey(Handle, FirstHotkey + (int)action);
            var key = _settings.HotkeyOf(action);
            if (!key.IsNone && !RegisterHotKey(Handle, FirstHotkey + (int)action, key.Modifiers | 0x4000 /* MOD_NOREPEAT */, (uint)key.Key))
                _takenHotkeys.Add(action);
        }
    }

    private void OnHotkey(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.Overlay:
                if (!_settings.ShowOverlay)
                {
                    // It was never turned on: then that's what's meant.
                    _settings.ShowOverlay = _overlayShown = true;
                    OverlayChanged(keep: false);
                    _settings.Save();
                    break;
                }
                _overlayShown = !_overlayShown;
                TickFps();
                break;
            case HotkeyAction.HideAll:
                bool hide = !_inTray;
                _overlayShown = !hide;
                _quietly = true;
                if (hide)
                    MinimizeToTray();
                else
                    RestoreFromTray();
                _quietly = false;
                if (_fpsTimer.Enabled)
                    TickFps();
                break;
            case HotkeyAction.Lock:
                SetLocked(!_settings.Locked);
                break;
        }
    }

    private void ShowHotkeys()
    {
        if (_hotkeysForm is not null)
        {
            _hotkeysForm.Activate();
            return;
        }
        _hotkeysForm = new HotkeysForm(_settings, _scale, () =>
        {
            RegisterHotkeys();
            return _takenHotkeys;
        }) { Icon = Icon, TopMost = _settings.HoverOver };
        _hotkeysForm.FormClosed += (_, _) => _hotkeysForm = null;
        _hotkeysForm.Show(this);
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}

/// <summary>Whether a window is drawn see-through, and whether clicks go through it: both are styles Windows has for it.</summary>
internal static class WindowLayer
{
    public const int WsExTransparent = 0x20, WsExLayered = 0x80000;
    private const int GwlExStyle = -20;

    /// <summary>The styles for it, for when the window is made.</summary>
    public static int Styles(bool seeThrough, bool locked) => (seeThrough || locked ? WsExLayered : 0) | (locked ? WsExTransparent : 0);

    public static bool IsClickThrough(IntPtr window) => (GetWindowLong(window, GwlExStyle) & WsExTransparent) != 0;

    /// <summary>Gives a window that's there the styles it needs now; whether they changed.</summary>
    public static bool Apply(IntPtr window, bool seeThrough, bool locked)
    {
        const int both = WsExLayered | WsExTransparent;
        int style = GetWindowLong(window, GwlExStyle), wanted = Styles(seeThrough, locked);
        // Clicks only go through a layered window. One that isn't drawn pixel by pixel is layered as a whole, and solid.
        bool whole = locked && !seeThrough, isWhole = (style & WsExLayered) != 0 && GetLayeredWindowAttributes(window, out _, out _, out _);
        if ((style & both) == wanted && whole == isWhole)
            return false;
        // Windows only lets it go from one kind to the other by way of none.
        SetWindowLong(window, GwlExStyle, style & ~both);
        SetWindowLong(window, GwlExStyle, style & ~both | wanted);
        if (whole)
            SetLayeredWindowAttributes(window, 0, 255, 2 /* LWA_ALPHA */);
        return true;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);

    [DllImport("user32.dll")]
    private static extern bool GetLayeredWindowAttributes(IntPtr window, out uint color, out byte alpha, out uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr window, uint color, byte alpha, uint flags);
}
