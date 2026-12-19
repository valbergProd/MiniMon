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
        string key = _settings.HotkeyOf(HotkeyAction.Lock) is { IsNone: false } hotkey ? $", or press {hotkey}" : "";
        _tray?.Tell("MiniMon is locked", $"Clicks go through it. To unlock it, right-click this icon{key}.");
    }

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
