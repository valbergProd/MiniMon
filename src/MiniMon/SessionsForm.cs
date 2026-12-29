using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;

namespace MiniMon;

/// <summary>Settings → Game sessions: which games to record, and how they ran, to compare.</summary>
internal sealed class SessionsForm : DarkForm
{
    private readonly AppSettings _settings;
    private readonly ListBox _games;
    private readonly ListView _list;
    private readonly Label _compared;
    private readonly SessionChart _chart;
    private readonly TextBox _note;
    private List<GameSession> _sessions = new();
    private bool _toldNotKept;
    private GameSession? _noted; // whose note is in the box

    /// <summary>The user chose other games.</summary>
    public event Action? GamesChanged;

    public SessionsForm(AppSettings settings, float scale) : base("MiniMon game sessions", 1100, 690, scale)
    {
        _settings = settings;

        var record = Check("Record the games below", 14, 12, 200);
        record.Checked = settings.RecordGames;
        record.CheckedChanged += (_, _) =>
        {
            settings.RecordGames = record.Checked;
            GamesChanged?.Invoke();
        };
        _games = Put(new ListBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.None, IntegralHeight = false }, 14, 40, 190, 250);
        Button add = null!;
        add = Press("Add a running game…", 14, 298, 190, () => ShowRunning(add));
        Press("Browse…", 14, 331, 92, Browse);
        Press("Remove", 112, 331, 92, Remove);
        Say("A session is recorded from when a game starts until it's closed: frames per second, temperatures and how long.", 14, 368, 190, 70, dim: true);

        _list = Put(new ListView { View = System.Windows.Forms.View.Details, FullRowSelect = true, MultiSelect = true, HideSelection = false, BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.None, OwnerDraw = true }, 220, 12, 866, 226);
        foreach (var (name, width, right) in new[]
        {
            ("Started", 112, false), ("Game", 150, false), ("Time", 58, true), ("FPS", 44, true), ("1% low", 52, true), ("Lowest", 52, true), ("GPU", 44, true), ("CPU", 44, true), ("GPU load", 64, true),
            ("Driver", 62, false), ("Note", 182, false),
        })
            _list.Columns.Add(name, S(width), right ? HorizontalAlignment.Right : HorizontalAlignment.Left);
        // Windows has no dark column headings.
        _list.DrawColumnHeader += (_, e) =>
        {
            using (var back = new SolidBrush(Back))
                e.Graphics.FillRectangle(back, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Header!.Text, Font, Rectangle.Inflate(e.Bounds, -S(5), 0), Text2,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | (e.Header.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left));
        };
        // Nor readable selected rows, when something else has the focus.
        _list.DrawSubItem += (_, e) =>
        {
            using (var back = new SolidBrush(e.Item!.Selected ? Color.FromArgb(0x2A, 0x4A, 0x80) : Field))
                e.Graphics.FillRectangle(back, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.SubItem!.Text, Font, Rectangle.Inflate(e.Bounds, -S(5), 0), Text1,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | (e.Header!.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left));
        };
        _list.SelectedIndexChanged += (_, _) => ShowSelected();
        _list.HandleCreated += (_, _) => DarkScrollBars(_list);

        _compared = Say("", 220, 244, 866, 40);
        _chart = Put(new SessionChart(scale), 220, 290, 866, 310);
        Say("Note", 220, 611, 40);
        _note = Put(new TextBox { BackColor = Field, ForeColor = Text1, BorderStyle = BorderStyle.FixedSingle, MaxLength = 120, PlaceholderText = "What you had changed, such as: DLSS Quality, shadows low" }, 262, 612, 824, 24);
        _note.Leave += (_, _) => KeepNote();
        _note.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
                return;
            KeepNote();
            e.SuppressKeyPress = true;
        };
        Press("Delete", 220, 650, 92, Delete);
        Press("Save as table…", 318, 650, 120, Export);
        Press("Close", 994, 650, 92, Close);

        FillGames();
        Reload();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        KeepNote();
        base.OnFormClosing(e);
    }

    // ---- games -----------------------------------------------------------------------------

    private void FillGames()
    {
        _games.Items.Clear();
        _games.Items.AddRange(_settings.Games.Cast<object>().ToArray());
    }

    private void Add(string program)
    {
        string name = Path.GetFileName(program);
        if (!_settings.Games.Contains(name, StringComparer.OrdinalIgnoreCase))
            _settings.Games.Add(name);
        FillGames();
        GamesChanged?.Invoke();
    }

    private void Remove()
    {
        if (_games.SelectedItem is not string name)
            return;
        _settings.Games.Remove(name);
        FillGames();
        GamesChanged?.Invoke();
    }

    private void Browse()
    {
        using var dialog = new OpenFileDialog { Title = "Choose a game", Filter = "Programs (*.exe)|*.exe", RestoreDirectory = true };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            Add(dialog.FileName);
    }

    /// <summary>A menu of the programs that have a window.</summary>
    private void ShowRunning(Control at)
    {
        var menu = new ContextMenuStrip { ShowImageMargin = false };
        foreach (var process in Process.GetProcesses().OrderBy(p => p.ProcessName, StringComparer.OrdinalIgnoreCase))
        {
            using (process)
            {
                if (process.Id == Environment.ProcessId || process.MainWindowHandle == IntPtr.Zero || process.MainWindowTitle.Length == 0)
                    continue;
                string program = process.ProcessName + ".exe", title = process.MainWindowTitle;
                menu.Items.Add($"{program}  –  {(title.Length > 50 ? title[..50] + "…" : title)}".Replace("&", "&&"), null, (_, _) => Add(program));
            }
        }
        if (menu.Items.Count == 0)
            menu.Items.Add(new ToolStripMenuItem("No programs with a window are running") { Enabled = false });
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(at, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
    }

    // ---- sessions --------------------------------------------------------------------------

    /// <summary>Shows what's been recorded, the newest at the top.</summary>
    public void Reload()
    {
        KeepNote();
        // A game can end while a note is being written about another: what's selected stays, and what's been typed.
        var selected = Selected;
        var (writing, typed, caret) = (_note.Focused ? _noted : null, _note.Text, _note.SelectionStart);
        _sessions = GameSessions.Load().OrderByDescending(s => s.Started).ToList();
        _noted = null;
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var s in _sessions)
            _list.Items.Add(new ListViewItem(Columns(s)) { Tag = s, Selected = selected.Exists(was => GameSessions.Same(was, s)) });
        _list.EndUpdate();
        ShowSelected();
        if (writing is null || _noted is null || !GameSessions.Same(writing, _noted))
            return;
        _note.Text = typed;
        _note.Focus();
        _note.SelectionStart = Math.Min(caret, _note.TextLength);
    }

    private static string Degrees(float? celsius) => celsius is float c ? View.Degrees(c)[..^1] : View.Missing;

    private static string Number(float? value) => value is float v ? $"{v:0}" : View.Missing;

    private static string Duration(int seconds) => seconds >= 3600 ? $"{seconds / 3600} h {seconds / 60 % 60:00}" : $"{seconds / 60} min";

    private static string[] Columns(GameSession s) => new[]
    {
        s.Started.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), s.Game, Duration(s.Seconds), Number(s.AverageFps), Number(s.LowFps), Number(s.LowestFps),
        Degrees(s.GpuTemp), Degrees(s.CpuTemp), s.GpuLoad is float l ? $"{l:0}%" : View.Missing, s.Driver, s.Note,
    };

    /// <summary>"84 FPS (61 low), GPU 74°, 1 h 12"</summary>
    public static string Summary(GameSession s)
    {
        var parts = new List<string>();
        if (s.AverageFps is float fps)
            parts.Add($"{fps:0} FPS ({Number(s.LowFps)} low)");
        if (s.GpuTemp is not null)
            parts.Add($"GPU {Degrees(s.GpuTemp)}");
        if (s.CpuTemp is not null)
            parts.Add($"CPU {Degrees(s.CpuTemp)}");
        parts.Add(Duration(s.Seconds));
        return string.Join(", ", parts);
    }

    private List<GameSession> Selected => _list.SelectedItems.Cast<ListViewItem>().Select(i => (GameSession)i.Tag!).OrderBy(s => s.Started).ToList();

    private void ShowSelected()
    {
        KeepNote();
        var selected = Selected;
        _compared.Text = selected.Count switch
        {
            0 when _sessions.Count == 0 => "Nothing recorded yet. Add a game, and play it.",
            0 => "Select a session to write a note, or two to compare them.",
            1 => $"{selected[0].Game}: {Summary(selected[0])}",
            2 => Compare(selected[0], selected[1]),
            _ => $"{selected.Count} sessions selected.",
        };
        _chart.Show(selected);
        _noted = selected.Count == 1 ? selected[0] : null;
        _note.Text = _noted?.Note ?? "";
        _note.Enabled = _noted is not null;
    }

    /// <summary>What's changed from an older session to a newer one.</summary>
    public static string Compare(GameSession before, GameSession after)
    {
        var parts = new List<string>();
        void Rate(string name, float? a, float? b)
        {
            if (a is float x && b is float y && x > 0)
                parts.Add($"{name} {x:0} → {y:0} ({(y - x) / x * 100:+0;−0;0}%)");
        }
        void Heat(string name, float? a, float? b)
        {
            if (a is not null && b is not null)
                parts.Add($"{name} {Degrees(a)} → {Degrees(b)}");
        }
        Rate("FPS", before.AverageFps, after.AverageFps);
        Rate("1% low", before.LowFps, after.LowFps);
        Rate("lowest", before.LowestFps, after.LowestFps);
        Heat("GPU", before.GpuTemp, after.GpuTemp);
        Heat("CPU", before.CpuTemp, after.CpuTemp);
        if (before.Driver != after.Driver && before.Driver.Length > 0 && after.Driver.Length > 0)
            parts.Add($"driver {before.Driver} → {after.Driver}");
        return parts.Count > 0 ? $"From {before.Started:d MMM HH:mm} to {after.Started:d MMM HH:mm}:  {string.Join("  ·  ", parts)}" : "There's nothing in both of them to compare.";
    }

    private void KeepNote()
    {
        if (_noted is null || _note.Text.Trim() == _noted.Note)
            return;
        int at = _sessions.IndexOf(_noted);
        if (at < 0)
            return;
        var changed = _noted with { Note = _note.Text.Trim() };
        // In the file as it is now, not in what was read when this window opened: a game may have ended since.
        if (!Kept(GameSessions.Note(_noted, changed.Note), "The note"))
            return;
        _sessions[at] = changed;
        if (_list.Items.Cast<ListViewItem>().FirstOrDefault(i => ReferenceEquals(i.Tag, _noted)) is { } item)
        {
            item.Tag = changed;
            item.SubItems[^1].Text = changed.Note;
        }
        _noted = changed;
    }

    private void Delete()
    {
        var selected = Selected;
        if (selected.Count == 0)
            return;
        string what = selected.Count == 1 ? $"the session of {selected[0].Game} from {selected[0].Started:d MMM HH:mm}" : $"{selected.Count} sessions";
        if (MessageBox.Show(this, $"Delete {what}? It can't be undone.", "MiniMon", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        _noted = null;
        Kept(GameSessions.Remove(selected), "That");
        Reload();
    }

    /// <summary>Says so, once, when something couldn't be written. The note stays in its box, and is tried again when the box is left.</summary>
    private bool Kept(bool written, string what)
    {
        if (!written && !_toldNotKept)
        {
            _toldNotKept = true; // before the message: more of these can come while it's open
            MessageBox.Show(this, $"{what} couldn't be saved: MiniMon can't write to its file of sessions just now. Try again in a moment.", "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        _toldNotKept &= !written;
        return written;
    }

    private void Export()
    {
        using var dialog = new SaveFileDialog { Title = "Save sessions as a table", Filter = "Table (*.csv)|*.csv", FileName = "MiniMon game sessions", RestoreDirectory = true };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        string between = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\International", "sList", null) is string { Length: 1 } sign ? sign : ",";
        static string Quoted(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";
        var rows = _sessions.Select(s => string.Join(between, Columns(s).Select(Quoted))).Prepend(string.Join(between, _list.Columns.Cast<ColumnHeader>().Select(c => Quoted(c.Text))));
        try { File.WriteAllLines(dialog.FileName, rows, new System.Text.UTF8Encoding(true)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Couldn't save the table: " + e.Message, "MiniMon", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
