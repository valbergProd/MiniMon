namespace MiniMon;

/// <summary>What a hotkey can do.</summary>
internal enum HotkeyAction { Overlay, HideAll, Lock }

/// <summary>A key with what's held down with it, such as Ctrl+Shift+F9; the default is none.</summary>
internal readonly record struct Hotkey(uint Modifiers, Keys Key)
{
    public const uint Alt = 1, Ctrl = 2, Shift = 4; // as Windows has them

    public bool IsNone => Key == Keys.None;

    /// <summary>Ctrl+Alt is left out: it's AltGr on many keyboards, for writing signs.</summary>
    public static Hotkey StandardOf(HotkeyAction action) => new(Ctrl | Shift, action switch
    {
        HotkeyAction.Overlay => Keys.F9,
        HotkeyAction.HideAll => Keys.F10,
        _ => Keys.F11,
    });

    /// <summary>From what's pressed; none if it's only Ctrl and the like so far, or a key that's needed for writing.</summary>
    public static Hotkey From(Keys pressed)
    {
        var key = pressed & Keys.KeyCode;
        uint modifiers = ((pressed & Keys.Alt) != 0 ? Alt : 0) | ((pressed & Keys.Control) != 0 ? Ctrl : 0) | ((pressed & Keys.Shift) != 0 ? Shift : 0);
        bool special = key is >= Keys.F1 and <= Keys.F24 or Keys.Pause or Keys.Scroll;
        bool usable = special || (key is >= Keys.A and <= Keys.Z or >= Keys.D0 and <= Keys.D9 or >= Keys.NumPad0 and <= Keys.Divide
            or Keys.Insert or Keys.Delete or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown) && (modifiers & (Ctrl | Alt)) != 0;
        return usable ? new Hotkey(modifiers, key) : default;
    }

    public override string ToString() => IsNone ? "None"
        : $"{((Modifiers & Ctrl) != 0 ? "Ctrl+" : "")}{((Modifiers & Shift) != 0 ? "Shift+" : "")}{((Modifiers & Alt) != 0 ? "Alt+" : "")}{NameOf(Key)}";

    private static string NameOf(Keys key) => key is >= Keys.D0 and <= Keys.D9 ? ((char)key).ToString() : key switch
    {
        Keys.PageUp => "PageUp",
        Keys.PageDown => "PageDown",
        _ => key.ToString(),
    };

    /// <summary>The other way around; null if it isn't one.</summary>
    public static Hotkey? Parse(string text)
    {
        if (text == "None")
            return default(Hotkey);
        var parts = text.Split('+');
        uint modifiers = 0;
        foreach (var part in parts[..^1])
        {
            if (part is not ("Ctrl" or "Shift" or "Alt"))
                return null;
            modifiers |= part == "Ctrl" ? Ctrl : part == "Shift" ? Shift : Alt;
        }
        string name = parts[^1] is { Length: 1 } digit && char.IsAsciiDigit(digit[0]) ? "D" + digit : parts[^1];
        return Enum.TryParse<Keys>(name, out var key) && key != Keys.None ? new Hotkey(modifiers, key) : null;
    }
}

/// <summary>Settings → Hotkeys: click one and press the keys for it.</summary>
internal sealed class HotkeysForm : DarkForm
{
    private readonly AppSettings _settings;
    private readonly Func<IReadOnlySet<HotkeyAction>> _apply;
    private readonly List<(HotkeyAction Action, KeyBox Box, Label Note)> _rows = new();

    /// <param name="apply">Starts using the hotkeys as they are in the settings, and says which are taken by another program.</param>
    public HotkeysForm(AppSettings settings, float scale, Func<IReadOnlySet<HotkeyAction>> apply) : base("MiniMon hotkeys", 470, 226, scale)
    {
        (_settings, _apply) = (settings, apply);
        Say("They work in any program, also in games. Click one and press the new keys.", 16, 12, 440, 20, dim: true);
        int y = 44;
        foreach (var (action, name) in new[] { (HotkeyAction.Overlay, "Show or hide the game overlay"), (HotkeyAction.HideAll, "Show or hide all of MiniMon"), (HotkeyAction.Lock, "Lock or unlock MiniMon") })
        {
            Say(name, 16, y, 196);
            var box = Put(new KeyBox { ReadOnly = true, BackColor = Field, ForeColor = Color.FromArgb(0xE6, 0xE6, 0xE6), BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Center }, 216, y, 150, 24);
            box.Pressed += key => Set(action, key);
            Press("None", 376, y - 1, 78, () => Set(action, default));
            var note = Say("", 216, y + 27, 240, 18, dim: true);
            _rows.Add((action, box, note));
            y += 46;
        }
        Press("Standard", 16, 186, 90, () =>
        {
            foreach (var action in Enum.GetValues<HotkeyAction>())
                settings.SetHotkey(action, Hotkey.StandardOf(action));
            Keep();
        });
        Press("Close", 378, 186, 76, Close);
        Fill(apply());
    }

    private void Set(HotkeyAction action, Hotkey key)
    {
        // One that another of them had is moved here.
        foreach (var other in Enum.GetValues<HotkeyAction>())
        {
            if (!key.IsNone && other != action && _settings.HotkeyOf(other) == key)
                _settings.SetHotkey(other, default);
        }
        _settings.SetHotkey(action, key);
        Keep();
    }

    private void Keep()
    {
        _settings.Save();
        Fill(_apply());
    }

    private void Fill(IReadOnlySet<HotkeyAction> taken)
    {
        foreach (var (action, box, note) in _rows)
        {
            box.Text = _settings.HotkeyOf(action).ToString();
            note.Text = taken.Contains(action) ? "Another program uses these keys." : "";
        }
    }

    /// <summary>Takes the keys that are pressed in it, instead of writing.</summary>
    private sealed class KeyBox : TextBox
    {
        public event Action<Hotkey>? Pressed;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (Hotkey.From(keyData) is { IsNone: false } key)
            {
                Pressed?.Invoke(key);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
