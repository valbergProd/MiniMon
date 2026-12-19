using System.Diagnostics;

namespace MiniMon;

internal enum ProcessSort { Memory, Cpu, Name, Vram }

/// <summary>
/// The process list that opens below the readout: column headers that sort when clicked (Name,
/// CPU, VRAM, Memory) and rows that scroll with the mouse wheel or the thin scroll bar. Its search field
/// is a tab of its own below the window (<see cref="SearchTab"/>), which sets <see cref="Filter"/>. Each row is an app with its helper processes, as in Task Manager. Right-click a row to end it;
/// critical Windows processes and MiniMon itself are protected. Painted by hand in the active design's palette, like the rest of MiniMon. The rows come
/// from <see cref="ProcessSampler"/> on the sensor thread through <see cref="SetRows"/>.
/// </summary>
internal sealed class ProcessPanel : Control
{
    // Ending these would crash or lock up Windows (or close MiniMon itself).
    private static readonly HashSet<string> ProtectedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "Secure System", "Memory Compression", "smss.exe", "csrss.exe", "wininit.exe",
        "winlogon.exe", "services.exe", "lsass.exe", "LsaIso.exe", "dwm.exe", "fontdrvhost.exe",
    };

    // PreserveGraphicsTranslateTransform: the window draws the list in its own place when it's see-through.
    private const TextFormatFlags AlignLeft = TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
    private const TextFormatFlags AlignRight = TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    private readonly float _scale;
    private readonly Font _font;
    private readonly ContextMenuStrip _menu;
    private readonly int _cpuWidth, _memoryWidth, _vramWidth;

    private List<ProcessRow> _all = new();
    private List<ProcessRow> _shown = new();
    private bool _hasData;
    private int _top;       // index of the first visible row
    private int _hover = -1;
    private bool _dragging;
    private int _dragOffset;

    private string _filter = "";
    private Palette _palette = Palette.Dark;
    private bool _minimal = true; // dark colors
    private bool _darkMenu = true;
    private string? _status;
    private bool _statusIsError;
    private long _statusUntil;

    public ProcessSort Sort { get; private set; }
    public bool Descending { get; private set; }

    /// <summary>The sort column or direction changed (so it can be saved).</summary>
    public event Action? SortChanged;

    /// <summary>A process was ended: a fresh sample would show it gone.</summary>
    public event Action? RefreshRequested;

    /// <summary>The right-click menu, so the window can style it with the design's menu look.</summary>
    public ContextMenuStrip Menu => _menu;

    public ProcessPanel(float scale, ProcessSort sort, bool descending)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        _scale = scale;
        Sort = sort;
        Descending = descending;
        _font = new Font("Tahoma", 11f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
        _cpuWidth = Math.Max(Measure("100.0%"), Measure("CPU ↓"));
        _memoryWidth = Math.Max(Measure("1023 MB"), Measure("Memory ↓"));

        _vramWidth = Math.Max(Measure("1023 MB"), Measure("VRAM ↓"));

        _menu = new ContextMenuStrip { ShowImageMargin = false, Font = _font };
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    private int Measure(string text) => TextRenderer.MeasureText(text, _font, Size.Empty, TextFormatFlags.NoPadding).Width;

    // ---- geometry --------------------------------------------------------------------------

    private int Pad => S(12);
    private bool _above;

    /// <summary>Whether it's above the readout, which the line is then towards.</summary>
    public void SetAbove(bool above)
    {
        if (above == _above)
            return;
        _above = above;
        Invalidate();
    }

    private int HeaderTop => S(_above ? 4 : 8);
    private int HeaderHeight => S(16);
    private int ListTop => HeaderTop + HeaderHeight + S(2);
    private int RowHeight => S(17);
    private int VisibleRows => Math.Max(1, (Height - ListTop - S(6)) / RowHeight);
    private int MaxTop => Math.Max(0, _shown.Count - VisibleRows);
    private int MemoryRight => Width - Pad - S(6); // leaves room for the scroll bar
    private int MemoryLeft => MemoryRight - _memoryWidth;
    // In a narrow window the names come first.
    private bool ShowsVram => MemoryLeft - 2 * S(14) - _vramWidth - _cpuWidth - S(14) - Pad >= S(60);
    private int VramLeft => ShowsVram ? MemoryLeft - S(14) - _vramWidth : MemoryLeft;
    private int CpuRight => VramLeft - S(14);
    private int CpuLeft => CpuRight - _cpuWidth;
    private int NameRight => CpuLeft - S(14);
    private Rectangle ScrollTrack => new(Width - S(9), ListTop, S(4), VisibleRows * RowHeight);

    private Rectangle ScrollThumb
    {
        get
        {
            var track = ScrollTrack;
            if (_shown.Count <= VisibleRows)
                return Rectangle.Empty;
            int h = Math.Max(S(16), track.Height * VisibleRows / _shown.Count);
            int y = track.Top + (track.Height - h) * _top / Math.Max(1, MaxTop);
            return new Rectangle(track.Left, y, track.Width, h);
        }
    }

    // ---- data ------------------------------------------------------------------------------

    /// <summary>The colors in effect: the list follows the background, the menu the design.</summary>
    public void SetTheme(Palette palette, bool darkMenu)
    {
        _palette = palette;
        _minimal = !Look.IsLight(palette.Background);
        _darkMenu = darkMenu;
        BackColor = palette.Background;
        Invalidate();
    }

    /// <summary>Shows only rows with a process whose name contains this text (from the search tab).</summary>
    public string Filter
    {
        get => _filter;
        set
        {
            if (value == _filter)
                return;
            _filter = value;
            _top = 0;
            ApplyFilterAndSort();
        }
    }

    public void SetRows(List<ProcessRow> rows)
    {
        _all = rows;
        _hasData = true;
        ApplyFilterAndSort();
    }

    /// <summary>The list was closed: forget the rows, so reopening never shows stale numbers.</summary>
    public void Clear()
    {
        _all = new();
        _shown = new();
        _hasData = false;
        _hover = -1;
        Invalidate();
    }

    private static string Bare(string name) =>
        name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    private static string DisplayName(ProcessRow row) => Bare(row.Name);

    private static string ListName(ProcessRow row) => row.Count > 1 ? $"{Bare(row.Name)} ({row.Count})" : Bare(row.Name);

    private void ApplyFilterAndSort()
    {
        string filter = _filter.Trim();
        var list = filter.Length == 0
            ? new List<ProcessRow>(_all)
            : _all.Where(r => r.Members.Any(m => m.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))).ToList();

        int direction = Descending ? -1 : 1;
        list.Sort((a, b) =>
        {
            int c = Sort switch
            {
                ProcessSort.Cpu => (a.Cpu ?? -1f).CompareTo(b.Cpu ?? -1f),
                ProcessSort.Name => string.Compare(DisplayName(a), DisplayName(b), StringComparison.OrdinalIgnoreCase),
                ProcessSort.Vram => (a.VramBytes ?? -1).CompareTo(b.VramBytes ?? -1),
                _ => a.MemoryBytes.CompareTo(b.MemoryBytes),
            } * direction;
            if (c == 0)
                c = string.Compare(DisplayName(a), DisplayName(b), StringComparison.OrdinalIgnoreCase);
            return c != 0 ? c : a.Members[0].Pid.CompareTo(b.Members[0].Pid);
        });

        _shown = list;
        _top = Math.Clamp(_top, 0, MaxTop);
        Invalidate();
    }

    private void SortBy(ProcessSort column)
    {
        if (column == Sort)
        {
            Descending = !Descending;
        }
        else
        {
            Sort = column;
            Descending = column != ProcessSort.Name; // biggest first for numbers, A–Z for names
        }
        ApplyFilterAndSort();
        SortChanged?.Invoke();
    }

    // ---- mouse -----------------------------------------------------------------------------

    private int RowAt(int y)
    {
        if (y < ListTop)
            return -1;
        int i = _top + (y - ListTop) / RowHeight;
        return i < _shown.Count && (y - ListTop) / RowHeight < VisibleRows ? i : -1;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        ScrollTo(_top - e.Delta / 120 * 3);
    }

    private void ScrollTo(int top)
    {
        top = Math.Clamp(top, 0, MaxTop);
        if (top == _top)
            return;
        _top = top;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;

        if (e.Y >= HeaderTop && e.Y < HeaderTop + HeaderHeight)
        {
            SortBy(e.X >= MemoryLeft - S(7) ? ProcessSort.Memory : ShowsVram && e.X >= VramLeft - S(7) ? ProcessSort.Vram : e.X >= CpuLeft - S(7) ? ProcessSort.Cpu : ProcessSort.Name);
            return;
        }

        var thumb = ScrollThumb;
        var track = ScrollTrack;
        if (thumb != Rectangle.Empty && e.X >= track.Left - S(4) && e.Y >= track.Top && e.Y < track.Bottom)
        {
            if (e.Y >= thumb.Top && e.Y < thumb.Bottom)
            {
                _dragging = true;
                _dragOffset = e.Y - thumb.Top;
                Capture = true;
            }
            else
            {
                ScrollTo(_top + (e.Y < thumb.Top ? -VisibleRows : VisibleRows)); // page up / down
            }
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            var track = ScrollTrack;
            int range = track.Height - ScrollThumb.Height;
            if (range > 0)
                ScrollTo((int)Math.Round((e.Y - _dragOffset - track.Top) * (double)MaxTop / range));
            return;
        }
        int row = RowAt(e.Y);
        if (row != _hover)
        {
            _hover = row;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_dragging)
        {
            _dragging = false;
            Capture = false;
            return;
        }
        if (e.Button == MouseButtons.Right && RowAt(e.Y) is int row and >= 0)
            ShowEndMenu(_shown[row], e.Location);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover != -1)
        {
            _hover = -1;
            Invalidate();
        }
    }

    protected override void WndProc(ref Message m)
    {
        // Right-click is handled above; don't let it bubble up to the window's Settings menu.
        if (m.Msg == 0x007B /* WM_CONTEXTMENU */)
            return;
        base.WndProc(ref m);
    }

    // ---- ending a process ------------------------------------------------------------------

    private static bool IsProtected(ProcessRow row) =>
        row.Members.Any(m => m.Pid is 0 or 4 || m.Pid == Environment.ProcessId || ProtectedNames.Contains(m.Name));

    private void ShowEndMenu(ProcessRow row, Point at)
    {
        _menu.Items.Clear();
        var item = IsProtected(row)
            ? new ToolStripMenuItem($"{DisplayName(row)} is protected") { Enabled = false }
            : new ToolStripMenuItem(row.Count > 1 ? $"End {DisplayName(row)} ({row.Count} processes)" : $"End {DisplayName(row)}");
        item.ForeColor = _darkMenu ? Palette.Dark.Normal : Color.Black;
        if (item.Enabled)
            item.Click += (_, _) => EndProcess(row);
        _menu.Items.Add(item);
        _menu.Show(this, at);
    }

    /// <summary>Ends every process in the row, the main one first (like Task Manager's End task).</summary>
    private void EndProcess(ProcessRow row)
    {
        string name = DisplayName(row);
        int ended = 0;
        string? error = null;
        foreach (var member in row.Members)
        {
            try
            {
                using var process = Process.GetProcessById(member.Pid);
                // The PID could have been reused by another program since the list was sampled.
                if (!string.Equals(process.ProcessName, Bare(member.Name), StringComparison.OrdinalIgnoreCase))
                {
                    continue; // already ended
                }
                process.Kill();
                ended++;
            }
            catch (ArgumentException)
            {
                // Already ended (helpers often close with their app).
            }
            catch (Exception ex)
            {
                error ??= ex.Message.TrimEnd('.');
            }
        }

        if (error is not null)
            SetStatus(ended > 0 ? $"Ended part of {name}: {error}" : $"Couldn't end {name}: {error}", isError: true);
        else if (ended == 0)
            SetStatus($"{name} has already ended", isError: false);
        else
            SetStatus($"Ended {name}", isError: false);
        RefreshRequested?.Invoke();
    }

    private void SetStatus(string text, bool isError)
    {
        _status = text;
        _statusIsError = isError;
        _statusUntil = Environment.TickCount64 + 6000;
        Invalidate();
    }

    // ---- painting --------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(_palette.Background);
        PaintOn(e.Graphics);
    }

    /// <summary>Draws the list, without its background.</summary>
    public void PaintOn(Graphics g)
    {
        var p = _palette;

        // Divider from the readout above.
        using (var line = new Pen(_minimal ? Color.FromArgb(0x33, 0x33, 0x38) : Color.Gray))
        {
            int y = _above ? Height - 1 : 0;
            g.DrawLine(line, Pad, y, Width - Pad, y);
        }

        // "Ended …" and errors: on the header line, between Name and CPU, for a few seconds.
        if (_status is not null && Environment.TickCount64 < _statusUntil)
        {
            var area = Rectangle.FromLTRB(Pad + Measure("Name ↓") + S(12), HeaderTop, CpuLeft - S(14), HeaderTop + HeaderHeight);
            TextRenderer.DrawText(g, _status, _font, area, _statusIsError ? p.Hot : p.Peak, AlignRight | TextFormatFlags.EndEllipsis);
        }

        // Column headers; the active one is brighter and shows the direction.
        string Arrow(ProcessSort c) => c == Sort ? (Descending ? " ↓" : " ↑") : "";
        Color HeaderColor(ProcessSort c) => c == Sort ? p.Normal : p.Peak;
        var header = new Rectangle(0, HeaderTop, 0, HeaderHeight);
        TextRenderer.DrawText(g, "Name" + Arrow(ProcessSort.Name), _font, header with { X = Pad, Width = NameRight - Pad }, HeaderColor(ProcessSort.Name), AlignLeft);
        TextRenderer.DrawText(g, "CPU" + Arrow(ProcessSort.Cpu), _font, header with { X = CpuLeft - S(10), Width = _cpuWidth + S(10) }, HeaderColor(ProcessSort.Cpu), AlignRight);
        if (ShowsVram)
            TextRenderer.DrawText(g, "VRAM" + Arrow(ProcessSort.Vram), _font, header with { X = VramLeft - S(10), Width = _vramWidth + S(10) }, HeaderColor(ProcessSort.Vram), AlignRight);
        TextRenderer.DrawText(g, "Memory" + Arrow(ProcessSort.Memory), _font, header with { X = MemoryLeft - S(10), Width = _memoryWidth + S(10) }, HeaderColor(ProcessSort.Memory), AlignRight);

        if (_shown.Count == 0)
        {
            string text = !_hasData ? "…" : _filter.Trim().Length > 0 ? "No matches" : "No processes";
            TextRenderer.DrawText(g, text, _font, new Rectangle(0, ListTop, Width, RowHeight * 2), p.Peak,
                TextFormatFlags.PreserveGraphicsTranslateTransform | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            return;
        }

        using var hoverBrush = new SolidBrush(_minimal ? Color.FromArgb(0x2A, 0x2A, 0x30) : Color.FromArgb(0xD2, 0xD2, 0xD2));
        for (int i = 0; i < VisibleRows && _top + i < _shown.Count; i++)
        {
            var row = _shown[_top + i];
            int y = ListTop + i * RowHeight;
            if (_top + i == _hover)
                g.FillRectangle(hoverBrush, Pad - S(4), y, MemoryRight - Pad + S(8), RowHeight);

            var cell = new Rectangle(0, y, 0, RowHeight);
            TextRenderer.DrawText(g, ListName(row), _font, cell with { X = Pad, Width = NameRight - Pad }, p.Normal, AlignLeft);
            var (cpuText, cpuColor) = row.Cpu is float cpu
                ? ($"{cpu:0.0}%", cpu < 0.05f ? p.Peak : p.Normal)
                : (View.Missing, p.Missing);
            TextRenderer.DrawText(g, cpuText, _font, cell with { X = CpuLeft, Width = _cpuWidth }, cpuColor, AlignRight);
            if (ShowsVram)
            {
                var (vramText, vramColor) = row.VramBytes is long vram ? (FormatMemory(vram), vram < 1 << 19 ? p.Peak : p.Normal) : (View.Missing, p.Missing);
                TextRenderer.DrawText(g, vramText, _font, cell with { X = VramLeft, Width = _vramWidth }, vramColor, AlignRight);
            }
            TextRenderer.DrawText(g, FormatMemory(row.MemoryBytes), _font, cell with { X = MemoryLeft, Width = _memoryWidth }, p.Normal, AlignRight);
        }

        var thumb = ScrollThumb;
        if (thumb != Rectangle.Empty)
        {
            using var track = new SolidBrush(_minimal ? Color.FromArgb(0x26, 0x26, 0x2A) : Color.FromArgb(0xB0, 0xB0, 0xB0));
            using var bar = new SolidBrush(_minimal ? Color.FromArgb(0x5A, 0x5A, 0x60) : Color.Gray);
            g.FillRectangle(track, ScrollTrack);
            g.FillRectangle(bar, thumb);
        }
    }

    private static string FormatMemory(long bytes)
    {
        double mb = bytes / (1024.0 * 1024.0);
        return mb < 1024 ? $"{mb:0} MB" : $"{mb / 1024:0.0} GB";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _menu.Dispose();
            _font.Dispose();
        }
        base.Dispose(disposing);
    }
}
