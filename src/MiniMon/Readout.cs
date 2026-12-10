namespace MiniMon;

/// <summary>What a value's color means; the active <see cref="Palette"/> turns it into a color.</summary>
internal enum Tone { Normal, Cool, Warm, Hot, Missing, Peak }

/// <summary>A displayed value and its tone.</summary>
internal readonly record struct Display(string Text, Tone Tone)
{
    public static readonly Display Blank = new("", Tone.Normal);
}

/// <summary>Everything in the readout; compared as a whole so the window only repaints on a visible change.</summary>
internal readonly record struct View(
    Display GpuTemp, Display GpuPeak, Display GpuLoad, Display GpuMemory, Display GpuFree,
    Display CpuTemp, Display CpuPeak, Display CpuLoad,
    Display RamTemp, Display RamPeak, Display RamMemory, Display RamFree,
    Display Fps)
{
    /// <summary>Shown for a supported reading that is unavailable; never a made-up zero.</summary>
    public const string Missing = "—";

    private static readonly Display M = new(Missing, Tone.Missing);
    private static readonly Display B = Display.Blank;
    public static readonly View Empty = new(M, B, M, M, M, M, B, M, M, B, M, M, B);

    /// <summary>100 GB of memory or more, on the graphics card or in the PC: its numbers need wider columns.</summary>
    public bool LargeMemory { get; init; }

    /// <summary>The graphics card's name; null until it's known.</summary>
    public string? GpuName { get; init; }

    /// <summary>How the whole PC is doing; None until it's known.</summary>
    public Status Status { get; init; }

    public static View From(Readings r, Peaks p) => new(
        GpuTemp: Temp(r.GpuTemp),
        GpuPeak: Peak(p.Gpu),
        GpuLoad: Value(r.GpuLoad, "%"),
        GpuMemory: Memory(r.VramUsedMB, r.VramTotalMB, r.VramLoad),
        GpuFree: Free(r.VramUsedMB, r.VramTotalMB, r.VramLoad),
        CpuTemp: Temp(r.CpuTemp),
        CpuPeak: Peak(p.Cpu),
        CpuLoad: Value(r.CpuLoad, "%"),
        RamTemp: Temp(r.RamTemp),
        RamPeak: Peak(p.Ram),
        RamMemory: Memory(r.RamUsedMB, r.RamTotalMB, r.RamLoad),
        RamFree: Free(r.RamUsedMB, r.RamTotalMB, r.RamLoad),
        Fps: B) // filled in by the window, which tracks the app in front
    {
        LargeMemory = Math.Max(r.VramTotalMB ?? 0, r.RamTotalMB ?? 0) >= 99.95 * 1024, // shown as "100.0"
    };

    /// <summary>"144 FPS" for the app in front, or "— FPS" when it isn't drawing frames or FPS can't be read.</summary>
    public static Display FpsOf(float? fps) =>
        fps is float f ? new Display($"{(int)MathF.Round(f)} FPS", Tone.Normal) : new Display($"{Missing} FPS", Tone.Missing);

    /// <summary>Temperatures in °F instead of °C.</summary>
    public static bool Fahrenheit { get; set; }

    /// <summary>"60°C", or the same in °F.</summary>
    public static string Degrees(float celsius) =>
        Fahrenheit ? $"{(int)MathF.Round(celsius * 9 / 5 + 32)}°F" : $"{(int)MathF.Round(celsius)}°C";

    /// <summary>Colored by its °C, whichever it's shown in.</summary>
    private static Display Temp(float? celsius) =>
        celsius is float c ? new Display(Degrees(c), Threshold((int)MathF.Round(c))) : M;

    /// <summary>Same thresholds for °C and %, by default under 50 green, 50–80 yellow, over 80 red.</summary>
    private static Display Value(float? value, string unit)
    {
        if (value is not float v)
            return M;
        int rounded = (int)MathF.Round(v); // classify the number actually shown
        return new Display($"{rounded}{unit}", Threshold(rounded));
    }

    /// <summary>"(91°C top)": highest temperature in the last 24 h; blank until there is one.</summary>
    private static Display Peak(float? peak) =>
        peak is float v ? new Display($"({Degrees(v)} top)", Tone.Peak) : B;

    /// <summary>"used / total GB (percent)", colored by how full it is.</summary>
    private static Display Memory(double? usedMB, double? totalMB, float? percent)
    {
        if (usedMB is not double used || totalMB is not double total || percent is not float p)
            return M;
        int rounded = (int)MathF.Round(p);
        return new Display($"{used / 1024:0.0} / {total / 1024:0.0} GB ({rounded}%)", Threshold(rounded));
    }

    /// <summary>
    /// "12.0 GB free": total minus used, from the same reading as the memory cell so the numbers add
    /// up, and colored the same way (it turns red as memory runs out).
    /// </summary>
    private static Display Free(double? usedMB, double? totalMB, float? percent)
    {
        if (usedMB is not double used || totalMB is not double total || percent is not float p)
            return M;
        double free = Math.Max(0, total - used);
        return new Display($"{free / 1024:0.0} GB free", Threshold((int)MathF.Round(p)));
    }

    private static Tone Threshold(int value) => value < WarmFrom ? Tone.Cool : value <= HotAbove ? Tone.Warm : Tone.Hot;

    /// <summary>The limits between the automatic colors (Settings → Appearance).</summary>
    public static int WarmFrom { get; set; } = Look.DefaultWarmFrom;
    public static int HotAbove { get; set; } = Look.DefaultHotAbove;
}

/// <summary>Colors for one design: the window background, the three row labels, and each <see cref="Tone"/>.</summary>
internal sealed record Palette(
    Color Background, Color Gpu, Color Cpu, Color Ram,
    Color Normal, Color Cool, Color Warm, Color Hot, Color Missing, Color Peak)
{
    /// <summary>Classic gray: the label colors come from the 16-color palette; values keep the thresholds.</summary>
    public static readonly Palette Classic = new(
        Background: Color.FromArgb(0xC0, 0xC0, 0xC0),
        Gpu: Color.FromArgb(0x00, 0x00, 0x80),   // navy
        Cpu: Color.FromArgb(0x80, 0x00, 0x80),   // purple
        Ram: Color.FromArgb(0x00, 0x6A, 0x6A),   // teal
        Normal: Color.Black,
        Cool: Color.FromArgb(0x00, 0x80, 0x00),
        Warm: Color.FromArgb(0xA8, 0x84, 0x00),  // dark gold: pure yellow is unreadable on #C0C0C0
        Hot: Color.FromArgb(0xC0, 0x00, 0x00),
        Missing: Color.Black,
        Peak: Color.FromArgb(0x50, 0x50, 0x50)); // dark gray

    /// <summary>Minimal dark: the same hues lightened so they read on near-black.</summary>
    public static readonly Palette Dark = new(
        Background: Color.FromArgb(0x1C, 0x1C, 0x1E),
        Gpu: Color.FromArgb(0x7A, 0xA8, 0xFF),
        Cpu: Color.FromArgb(0xD0, 0x8C, 0xE0),
        Ram: Color.FromArgb(0x4F, 0xC8, 0xB8),
        Normal: Color.FromArgb(0xE6, 0xE6, 0xE6),
        Cool: Color.FromArgb(0x6B, 0xD3, 0x6B),
        Warm: Color.FromArgb(0xE8, 0xC1, 0x5A),
        Hot: Color.FromArgb(0xFF, 0x6B, 0x6B),
        Missing: Color.FromArgb(0x9A, 0x9A, 0x9A),
        Peak: Color.FromArgb(0x80, 0x80, 0x80)); // dark gray, still readable on the dark background

    public Color Of(Tone tone) => tone switch
    {
        Tone.Cool => Cool,
        Tone.Warm => Warm,
        Tone.Hot => Hot,
        Tone.Missing => Missing,
        Tone.Peak => Peak,
        _ => Normal,
    };
}

/// <summary>How the whole PC is doing (see <see cref="StatusTracker"/>).</summary>
internal enum Status { None, Optimal, Medium, Heavy, Warning }

/// <summary>The readings that can be shown or hidden one by one (Settings → Readings).</summary>
[Flags]
internal enum Reading
{
    None = 0,
    GpuTemp = 1, GpuLoad = 2, GpuMemory = 4, GpuFree = 8,
    RamTemp = 16, RamMemory = 32, RamFree = 64,
    CpuTemp = 128, CpuLoad = 256,
    All = GpuTemp | GpuLoad | GpuMemory | GpuFree | RamTemp | RamMemory | RamFree | CpuTemp | CpuLoad,
}

/// <summary>
/// What a readout has room for: the readings, peak ("top") temperatures beside the temperatures,
/// FPS, whether memory sizes can reach 100 GB (which only the one-line layout saves room on), and
/// the status message, if it's shown, and which it is.
/// </summary>
internal readonly record struct Contents(Reading Readings, bool Peaks, bool Fps, bool LargeMemory, string? StatusMessage, Status Status)
{
    /// <summary>What the GPU, RAM and CPU are called, if not just that.</summary>
    public (string? Gpu, string? Ram, string? Cpu) Names { get; init; }

    /// <summary>Which values have a graph and where, and how wide it is if it needs room of its own.</summary>
    public (GraphPlace Place, Reading Readings, int Width) Graphs { get; init; }

    public static readonly Contents Everything = new(Reading.All, Peaks: true, Fps: true, LargeMemory: true, new Look().Messages[^1], Status.Warning);
}

/// <summary>
/// The readings, in one of two layouts: the table (rows GPU, RAM, CPU; columns temperature, peak,
/// load, memory, free memory; FPS in the CPU row's memory column), or one long line with the same
/// values, for a wide, low window. Rows and columns with nothing to show are left out. Either way
/// the positions are fixed: each value has room for the widest text it can hold, measured in the
/// actual font at the actual scale, so values never shift as they change and always fit at any
/// display scaling.
/// </summary>
internal sealed class Readout : IDisposable
{
    // Widest text per column: these cover every reading.
    private const string WidestTemp = "100°C";
    private const string WidestPeak = "(100°C top)";
    private const string WidestLoad = "100%";
    private const string WidestMemory = "999.9 / 999.9 GB (100%)";
    private const string WidestFree = "999.9 GB free";
    private const string WidestFps = "999 FPS";
    // For the one-line layout, where width matters most, on a PC with less than 100 GB of memory.
    private const string WidestSmallMemory = "99.9 / 99.9 GB (100%)";
    private const string WidestSmallFree = "99.9 GB free";

    private const TextFormatFlags Left = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoClipping;
    private const TextFormatFlags Right = TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    /// <summary>A value, and what it's called when the user changes how it looks.</summary>
    private sealed record Cell(LookColor What, Func<View, Display> Value);

    /// <summary>One component's shown values, left to right; null for those it doesn't have or that are hidden.</summary>
    private sealed record Component(string Label, LookColor What, Func<Palette, Color> Color, Cell? Temp, Cell? Peak, Cell? Load, Cell? Memory, Cell? Free)
    {
        public bool IsEmpty => Temp is null && Load is null && Memory is null && Free is null;

        public IEnumerable<Cell> Cells => new[] { Temp, Peak, Load, Memory, Free }.OfType<Cell>();
    }

    /// <summary>A font with what's needed to place text in it.</summary>
    private sealed record Face(Font Font, char WidestDigit, int Ascent)
    {
        public int Below => Font.Height - Ascent;
    }

    private static readonly Cell FpsCell = new(LookColor.Fps, v => v.Fps);

    private readonly float _scale;
    private readonly Look _look;
    private readonly Dictionary<(string Font, bool Bold, bool Italic, int Size), Face> _faces = new();
    private readonly Component[] _components;
    private readonly List<(string Text, LookColor What, Func<Palette, Color> Color, int X, int Y)> _labels = new();
    private readonly List<(Cell Cell, int Left, int Right, int Y)> _cells = new();
    private readonly List<int> _dividers = new(); // one line: between the components
    private readonly List<Rectangle> _boxes = new(); // a frame setup's
    private readonly List<(LookColor What, Rectangle Area)> _graphs = new();
    private TextFormatFlags _valueFlags = Right;
    private Point? _status;

    public Size Size { get; }

    /// <summary>Whether this is the one-line layout.</summary>
    public bool OneLine { get; }

    public Contents Contents { get; }

    /// <summary>The fonts it was laid out with (see <see cref="Look.FontsKey"/>).</summary>
    public string FontsKey { get; }

    /// <summary>The size of all text it was laid out with (see <see cref="Look.TextSize"/>).</summary>
    public int TextSize { get; }

    /// <summary>The frame setup it was laid out with (see <see cref="FrameSetup.Key"/>).</summary>
    public string GridKey { get; }

    public Readout(float scale, bool oneLine, Contents contents, Look? look = null)
    {
        _scale = scale;
        _look = look ?? Plain;
        OneLine = oneLine;
        Contents = contents;
        FontsKey = _look.FontsKey;
        GridKey = _look.Grid.Key;
        TextSize = _look.TextSize;

        Cell? If(Reading reading, LookColor what, Func<View, Display> value) => (contents.Readings & reading) != 0 ? new Cell(what, value) : null;
        Cell? Peak(Reading temp, Func<View, Display> value) => contents.Peaks ? If(temp, LookColor.TopTemp, value) : null;
        _components = new Component[]
        {
            new(contents.Names.Gpu ?? "GPU", LookColor.GpuLabel, p => p.Gpu, If(Reading.GpuTemp, LookColor.GpuTemp, v => v.GpuTemp), Peak(Reading.GpuTemp, v => v.GpuPeak),
                If(Reading.GpuLoad, LookColor.GpuLoad, v => v.GpuLoad), If(Reading.GpuMemory, LookColor.GpuMemory, v => v.GpuMemory),
                If(Reading.GpuFree, LookColor.GpuFree, v => v.GpuFree)),
            new(contents.Names.Ram ?? "RAM", LookColor.RamLabel, p => p.Ram, If(Reading.RamTemp, LookColor.RamTemp, v => v.RamTemp), Peak(Reading.RamTemp, v => v.RamPeak),
                null, If(Reading.RamMemory, LookColor.RamMemory, v => v.RamMemory), If(Reading.RamFree, LookColor.RamFree, v => v.RamFree)),
            new(contents.Names.Cpu ?? "CPU", LookColor.CpuLabel, p => p.Cpu, If(Reading.CpuTemp, LookColor.CpuTemp, v => v.CpuTemp), Peak(Reading.CpuTemp, v => v.CpuPeak),
                If(Reading.CpuLoad, LookColor.CpuLoad, v => v.CpuLoad), null, null),
        }.Where(c => !c.IsEmpty).ToArray();

        Size = (_look.Grid.On ? LayOutGrid(_look.Grid) : null) ?? (oneLine ? LayOutLine() : LayOutTable());
    }

    private int S(int px) => (int)Math.Round(px * _scale);

    // ---- fonts -----------------------------------------------------------------------------

    private Face FaceOf(LookColor what)
    {
        var key = _look.FontOf(what);
        if (_faces.TryGetValue(key, out var face))
            return face;
        // 12px bold Tahoma, the standard, reads well on the gray.
        var font = MakeFont(new TextStyle(key.Font, key.Bold), key.Italic, 12f * _scale * key.Size / 100);
        char widest = "0123456789".MaxBy(d => TextRenderer.MeasureText(new string(d, 8), font, Size.Empty, TextFormatFlags.NoPadding).Width);
        int ascent = (int)Math.Round(font.Size * font.FontFamily.GetCellAscent(font.Style) / font.FontFamily.GetEmHeight(font.Style));
        return _faces[key] = new Face(font, widest, ascent);
    }

    /// <summary>The chosen font, or the standard one if it's gone or doesn't come in that weight.</summary>
    private static Font MakeFont(TextStyle style, bool italic, float px)
    {
        foreach (var s in new[] { style, style with { Bold = !style.Bold }, TextStyle.Default })
        {
            try
            {
                using var family = new FontFamily(s.Font);
                var weight = s.Bold ? FontStyle.Bold : FontStyle.Regular;
                if (italic && family.IsStyleAvailable(weight | FontStyle.Italic))
                    return new Font(family, px, weight | FontStyle.Italic, GraphicsUnit.Pixel);
                if (family.IsStyleAvailable(weight))
                    return new Font(family, px, weight, GraphicsUnit.Pixel);
            }
            catch (ArgumentException) { /* not installed */ }
        }
        return new Font(FontFamily.GenericSansSerif, px, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    private int WidthOf(LookColor what, string s) =>
        TextRenderer.MeasureText(s, FaceOf(what).Font, Size.Empty, TextFormatFlags.NoPadding).Width;

    /// <summary>Width of a text whose digits can be any: in some fonts they differ in width, so it's measured with the widest one.</summary>
    private int RoomFor(LookColor what, string widest) =>
        WidthOf(what, string.Concat(widest.Select(c => char.IsAsciiDigit(c) ? FaceOf(what).WidestDigit : c)));

    /// <summary>A row of texts, possibly of different sizes, standing on one line: how far that is down, and the row's height.</summary>
    private (int Ascent, int Height) RowOf(IEnumerable<LookColor> texts)
    {
        var faces = texts.Select(FaceOf).ToList();
        int ascent = faces.Max(f => f.Ascent);
        return (ascent, ascent + faces.Max(f => f.Below));
    }

    // ---- layout ----------------------------------------------------------------------------

    private LookColor StatusText => LookColor.StatusOptimal + Math.Max(0, Contents.Status - Status.Optimal);

    /// <summary>The room a value needs for a graph beside it.</summary>
    private int GraphRoom(LookColor what) =>
        _look.Graphs is { Place: GraphPlace.Beside } graphs && graphs.Has(what) ? S(6) + S(graphs.Width) : 0;

    /// <summary>Places a value, and its graph if it has one: behind it, or beside it in the room for that.</summary>
    private void Place(Cell cell, int left, int right, int top)
    {
        _cells.Add((cell, left, right, top));
        if (!_look.Graphs.Has(cell.What))
            return;
        int height = FaceOf(cell.What).Font.Height;
        _graphs.Add((cell.What, _look.Graphs.Place == GraphPlace.Behind ? new Rectangle(left, top, right - left, height)
            : new Rectangle(right + S(6), top + 1, S(_look.Graphs.Width), height - 2)));
    }

    private Size LayOutTable()
    {
        int x = _components.Select(c => RoomFor(c.What, c.Label)).DefaultIfEmpty(0).Max();
        (int Left, int Right)? Column(Func<Component, Cell?> value, string widest, int gap)
        {
            var shown = _components.Select(value).OfType<Cell>().ToList();
            if (shown.Count == 0)
                return null;
            int left = x + gap;
            int right = left + shown.Max(c => RoomFor(c.What, widest));
            x = right + shown.Max(c => GraphRoom(c.What));
            return (left, right);
        }

        int gap = S(14);
        var columns = new (Func<Component, Cell?> Value, (int Left, int Right)? Place)[]
        {
            (c => c.Temp, Column(c => c.Temp, WidestTemp, gap)),
            (c => c.Peak, Column(c => c.Peak, WidestPeak, S(6))), // the peak belongs to the temperature: a small gap
            (c => c.Load, Column(c => c.Load, WidestLoad, gap)),
            (c => c.Memory, Column(c => c.Memory, WidestMemory, gap)),
            (c => c.Free, Column(c => c.Free, WidestFree, gap)),
        };

        // FPS goes in the CPU row, in a column the CPU doesn't use if it has room for it; otherwise
        // in one of its own at the end.
        int fpsRow = -1;
        (int Left, int Right) fps = default;
        if (Contents.Fps)
        {
            int cpu = Array.FindIndex(_components, c => c.What == LookColor.CpuLabel), room = RoomFor(LookColor.Fps, WidestFps);
            fpsRow = cpu >= 0 ? cpu : Math.Max(0, _components.Length - 1);
            var spare = cpu >= 0 ? columns[3].Place ?? columns[4].Place : null;
            if (spare is (int l, int r) && r - l >= room)
            {
                fps = (l, r);
            }
            else
            {
                fps = (x + gap, x + gap + room);
                x = fps.Right;
            }
        }

        int y = 0;
        for (int i = 0; i < _components.Length; i++)
        {
            var c = _components[i];
            var row = RowOf(c.Cells.Select(v => v.What).Append(c.What).Concat(i == fpsRow ? new[] { LookColor.Fps } : Array.Empty<LookColor>()));
            int Top(LookColor what) => y + row.Ascent - FaceOf(what).Ascent;
            _labels.Add((c.Label, c.What, c.Color, 0, Top(c.What)));
            foreach (var (value, place) in columns)
            {
                if (place is (int left, int right) && value(c) is { } shown)
                    Place(shown, left, right, Top(shown.What));
            }
            if (i == fpsRow)
                _cells.Add((FpsCell, fps.Left, fps.Right, Top(LookColor.Fps)));
            y += row.Height + S(5);
        }
        if (Contents.StatusMessage is string message)
        {
            _status = new Point(0, y);
            x = Math.Max(x, WidthOf(StatusText, message));
            y += FaceOf(StatusText).Font.Height + S(5);
        }
        return new Size(x, Math.Max(1, y - S(5)));
    }

    private Size LayOutLine()
    {
        var all = _components.SelectMany(c => c.Cells.Select(v => v.What).Append(c.What)).ToList();
        if (Contents.Fps)
            all.Add(LookColor.Fps);
        if (Contents.StatusMessage is not null)
            all.Add(StatusText);
        var row = RowOf(all);
        int Top(LookColor what) => row.Ascent - FaceOf(what).Ascent;

        int x = 0;
        void Add(Cell? cell, string widest, int gap)
        {
            if (cell is null)
                return;
            int left = x + gap;
            x = left + RoomFor(cell.What, widest);
            Place(cell, left, x, Top(cell.What));
            x += GraphRoom(cell.What);
        }

        foreach (var c in _components)
        {
            if (x > 0)
            {
                _dividers.Add(x + S(14));
                x += S(28);
            }
            _labels.Add((c.Label, c.What, c.Color, x, Top(c.What)));
            x += RoomFor(c.What, c.Label);
            Add(c.Temp, WidestTemp, S(8));
            Add(c.Peak, WidestPeak, S(6));
            Add(c.Load, WidestLoad, S(10));
            Add(c.Memory, Contents.LargeMemory ? WidestMemory : WidestSmallMemory, S(10));
            Add(c.Free, Contents.LargeMemory ? WidestFree : WidestSmallFree, S(10));
        }
        if (Contents.Fps)
            Add(FpsCell, WidestFps, S(14));
        if (Contents.StatusMessage is string message)
        {
            _dividers.Add(x + S(14));
            _status = new Point(x + S(28), Top(StatusText));
            x = _status.Value.X + WidthOf(StatusText, message);
        }
        return new Size(x, row.Height);
    }

    /// <summary>One of a box's texts, with the room it needs. Neither a value nor a name: the status message.</summary>
    private sealed record Placed(LookColor What, Cell? Value, Component? Name, int Width);

    /// <summary>A frame setup: the texts in boxes. Null if nothing that's shown is in any of them.</summary>
    private Size? LayOutGrid(FrameSetup grid)
    {
        Placed? Find(GridItem item)
        {
            var label = item switch
            {
                <= GridItem.GpuFree => LookColor.GpuLabel,
                <= GridItem.RamFree => LookColor.RamLabel,
                _ => LookColor.CpuLabel,
            };
            var component = Array.Find(_components, c => c.What == label);
            var (cell, widest) = item switch
            {
                GridItem.GpuTemp or GridItem.RamTemp or GridItem.CpuTemp => (component?.Temp, WidestTemp),
                GridItem.GpuTop or GridItem.RamTop or GridItem.CpuTop => (component?.Peak, WidestPeak),
                GridItem.GpuLoad or GridItem.CpuLoad => (component?.Load, WidestLoad),
                GridItem.GpuMemory or GridItem.RamMemory => (component?.Memory, Contents.LargeMemory ? WidestMemory : WidestSmallMemory),
                GridItem.GpuFree or GridItem.RamFree => (component?.Free, Contents.LargeMemory ? WidestFree : WidestSmallFree),
                GridItem.Fps when Contents.Fps => (FpsCell, WidestFps),
                _ => ((Cell?)null, ""),
            };
            if (cell is not null)
                return new Placed(cell.What, cell, null, RoomFor(cell.What, widest) + GraphRoom(cell.What));
            if (item is GridItem.GpuName or GridItem.RamName or GridItem.CpuName && component is not null)
                return new Placed(component.What, null, component, WidthOf(component.What, component.Label));
            if (item == GridItem.Status && Contents.StatusMessage is string message)
                return new Placed(StatusText, null, null, WidthOf(StatusText, message));
            return null; // hidden
        }

        var boxes = new List<(int Row, int Column, int Span, List<Placed> Items)>();
        for (int r = 0; r < grid.Rows; r++)
        {
            foreach (var (c, span, items) in grid.Boxes(r))
                boxes.Add((r, c, span, items.Select(Find).OfType<Placed>().ToList()));
        }
        // Rows and columns with nothing in them are left out.
        var filled = boxes.Where(b => b.Items.Count > 0).ToList();
        if (filled.Count == 0)
            return null;
        var rows = filled.Select(b => b.Row).Distinct().Order().ToList();
        // A wide box only needs a column of its own if it has none of the others'.
        var needed = filled.Where(b => b.Span == 1).Select(b => b.Column).ToHashSet();
        foreach (var b in filled.OrderBy(b => b.Span))
        {
            if (!Enumerable.Range(b.Column, b.Span).Any(needed.Contains))
                needed.Add(b.Column);
        }
        var columns = needed.Order().ToList();
        List<int> ColumnsOf(int column, int span) => columns.Where(c => c >= column && c < column + span).ToList();

        int edgeX = grid.Line + S(grid.Padding), edgeY = grid.Line + Math.Max(grid.Line > 0 ? 1 : 0, S(grid.Padding) / 2), spacing = S(8);
        int gap = grid.Gap > 0 ? S(grid.Gap) : -grid.Line; // without a gap, two boxes share a line
        int TextWidth(List<Placed> items) => items.Sum(i => i.Width) + spacing * Math.Max(0, items.Count - 1);

        // Column widths: first for the boxes in just one column, then the wider ones get what they lack.
        var widths = columns.ToDictionary(c => c, _ => 2 * edgeX);
        foreach (var b in filled.OrderBy(b => b.Span))
        {
            var mine = ColumnsOf(b.Column, b.Span);
            int lacking = TextWidth(b.Items) + 2 * edgeX - mine.Sum(c => widths[c]) - gap * (mine.Count - 1);
            for (int i = 0; i < mine.Count && lacking > 0; i++)
            {
                int share = (int)Math.Ceiling(lacking / (double)(mine.Count - i));
                widths[mine[i]] += share;
                lacking -= share;
            }
        }
        var lefts = new Dictionary<int, int>();
        int x = 0;
        foreach (int c in columns)
        {
            lefts[c] = x;
            x += widths[c] + gap;
        }

        _valueFlags = grid.Align switch
        {
            GridAlign.Left => Left & ~TextFormatFlags.NoClipping,
            GridAlign.Center => Right & ~TextFormatFlags.Right | TextFormatFlags.HorizontalCenter,
            _ => Right,
        };
        int y = 0;
        foreach (int r in rows)
        {
            var row = RowOf(filled.Where(b => b.Row == r).SelectMany(b => b.Items).Select(i => i.What));
            int height = row.Height + 2 * edgeY;
            foreach (var b in boxes.Where(b => b.Row == r))
            {
                var mine = ColumnsOf(b.Column, b.Span);
                if (mine.Count == 0)
                    continue;
                var area = Rectangle.FromLTRB(lefts[mine[0]], y, lefts[mine[^1]] + widths[mine[^1]], y + height);
                _boxes.Add(area);
                int free = area.Width - 2 * edgeX - TextWidth(b.Items);
                int left = area.Left + edgeX + (grid.Align switch { GridAlign.Left => 0, GridAlign.Center => free / 2, _ => free });
                foreach (var i in b.Items)
                {
                    int top = y + edgeY + row.Ascent - FaceOf(i.What).Ascent;
                    if (i.Value is not null)
                        Place(i.Value, left, left + i.Width - GraphRoom(i.What), top);
                    else if (i.Name is not null)
                        _labels.Add((i.Name.Label, i.What, i.Name.Color, left, top));
                    else
                        _status = new Point(left, top);
                    left += i.Width + spacing;
                }
            }
            y += height + gap;
        }
        return new Size(x - gap, y - gap);
    }

    // ---- painting --------------------------------------------------------------------------

    /// <summary>Draws a frame setup's boxes, which go below the readings.</summary>
    public void PaintBoxes(Graphics g, Point origin, bool minimal)
    {
        if (_boxes.Count == 0)
            return;
        var grid = _look.Grid;
        var state = g.Save();
        bool filled = _look[LookColor.GridFill] is not null;
        using var fill = new SolidBrush(Color.FromArgb(grid.Fill * 255 / 100, _look.InEffect(LookColor.GridFill, minimal)!.Value));
        using var line = new Pen(_look.InEffect(LookColor.GridLine, minimal)!.Value, Math.Max(1, grid.Line));
        using var lineBrush = new SolidBrush(line.Color);
        foreach (var box in _boxes)
        {
            var area = new Rectangle(box.X + origin.X, box.Y + origin.Y, box.Width, box.Height);
            int corner = Math.Min(S(grid.Corner), Math.Min(area.Width, area.Height) / 2);
            if (corner == 0)
            {
                if (filled)
                    g.FillRectangle(fill, area);
                if (grid.Line > 0)
                {
                    // Four solid bars: sharp at any thickness.
                    int t = grid.Line;
                    g.FillRectangle(lineBrush, area.X, area.Y, area.Width, t);
                    g.FillRectangle(lineBrush, area.X, area.Bottom - t, area.Width, t);
                    g.FillRectangle(lineBrush, area.X, area.Y + t, t, area.Height - 2 * t);
                    g.FillRectangle(lineBrush, area.Right - t, area.Y + t, t, area.Height - 2 * t);
                }
                continue;
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float half = grid.Line / 2f, x = area.X + half, y = area.Y + half, w = area.Width - grid.Line - 1, h = area.Height - grid.Line - 1;
            float d = Math.Max(1, 2 * corner - grid.Line);
            using var path = new System.Drawing.Drawing2D.GraphicsPath();
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            if (filled)
                g.FillPath(fill, path);
            if (grid.Line > 0)
                g.DrawPath(line, path);
        }
        g.Restore(state);
    }

    /// <summary>Draws the graphs, which go below the readings.</summary>
    /// <param name="marked">The value the mouse is at: whose graph, and when it was.</param>
    public void PaintGraphs(Graphics g, Point origin, GraphHistory history, Palette palette, bool minimal, (LookColor What, long Time)? marked)
    {
        Color cool = _look.InEffect(LookColor.GraphCool, minimal)!.Value, hot = _look.InEffect(LookColor.GraphHot, minimal)!.Value;
        bool own = _look[LookColor.GraphCool] is not null || _look[LookColor.GraphHot] is not null;
        foreach (var (what, area) in _graphs)
        {
            GraphPainter.Paint(g, new Rectangle(area.X + origin.X, area.Y + origin.Y, area.Width, area.Height), _look.Graphs, history, what, cool, hot, own,
                marked is { } m && m.What == what ? m.Time : null, palette.Normal);
        }
    }

    /// <summary>The graph at a point, relative to the readout's corner.</summary>
    public (LookColor What, Rectangle Area)? GraphAt(Point p)
    {
        foreach (var graph in _graphs)
        {
            if (graph.Area.Contains(p))
                return graph;
        }
        return null;
    }

    /// <summary>
    /// Draws the readings with their top-left corner at <paramref name="origin"/>, without a
    /// background, in <paramref name="palette"/>'s colors and the user's own.
    /// </summary>
    /// <param name="background">How solid the background is, 0 to 1.</param>
    public void Paint(Graphics g, Point origin, View v, Palette palette, double background = 1)
    {
        bool minimal = !Look.IsLight(palette.Background);

        // Collected first: every outline goes below every text, also its neighbors'.
        var texts = new List<(string Text, Font Font, Rectangle Area, Color Color, TextFormatFlags Flags, int Outline, Color OutlineColor, bool Edge)>();
        void Draw(LookColor what, string text, int left, int right, int top, Color color, TextFormatFlags flags)
        {
            var font = FaceOf(what).Font;
            if (font.Italic)
                flags |= TextFormatFlags.NoClipping; // the last letter leans out of its room
            var (width, outline) = _look.OutlineOf(what, minimal);
            // In small text an outline fills the gaps in and between the letters, so a color close to
            // the text's own would swallow it. Then an edge of the background goes in between, filling
            // the gaps instead. Decided by every color a value can get, or it would come and go with them.
            var colors = Look.IsReading(what) && _look[what] is null ? new[] { palette.Cool, palette.Warm, palette.Hot } : new[] { color };
            bool edge = width > 0 && colors.Any(c => Look.Contrast(c, outline) < 4);
            // With hardly any background the text can be over anything, also what's as light or dark
            // as itself: some of the background's color goes around it.
            edge |= width == 0 && background < 0.5;
            texts.Add((text, font, Rectangle.FromLTRB(origin.X + left, origin.Y + top, origin.X + right, origin.Y + top + font.Height), color, flags, width, outline, edge));
        }

        if (_dividers.Count > 0)
        {
            using var pen = new Pen(Color.FromArgb(0x60, palette.Peak));
            foreach (int x in _dividers)
                g.DrawLine(pen, origin.X + x, origin.Y, origin.X + x, origin.Y + Size.Height - 1);
        }
        foreach (var (text, what, color, x, y) in _labels)
            Draw(what, text, x, x + WidthOf(what, text), y, color(palette), Left);
        foreach (var (cell, left, right, y) in _cells)
        {
            var d = cell.Value(v);
            if (d.Text.Length > 0)
                Draw(cell.What, d.Text, left, right, y, _look.ColorOf(cell.What, d.Tone, palette), _valueFlags);
        }
        if (v.Status != Status.None && Contents.StatusMessage is string message && _status is Point at)
        {
            Draw(StatusText, message, at.X, at.X + WidthOf(StatusText, message), at.Y,
                _look.InEffect(StatusText, minimal) ?? palette.Normal, Left);
        }

        if (_look.Shadow)
        {
            foreach (var t in texts)
            {
                int d = Math.Max(1, t.Font.Height / 14) + t.Outline + (t.Edge ? 1 : 0);
                TextRenderer.DrawText(g, t.Text, t.Font, new Rectangle(t.Area.X + d, t.Area.Y + d, t.Area.Width, t.Area.Height), Color.Black, t.Flags);
            }
        }
        foreach (var t in texts.Where(t => t.Outline > 0))
            OutlinedText.DrawAround(g, t.Text, t.Font, t.Area, t.Flags, t.OutlineColor, t.Outline + (t.Edge ? 1 : 0));
        foreach (var t in texts.Where(t => t.Edge))
            OutlinedText.DrawAround(g, t.Text, t.Font, t.Area, t.Flags, palette.Background, 1);
        foreach (var t in texts)
            TextRenderer.DrawText(g, t.Text, t.Font, t.Area, t.Color, t.Flags);
    }

    private static readonly Look Plain = new();

    public void Dispose()
    {
        foreach (var face in _faces.Values)
            face.Font.Dispose();
    }
}
