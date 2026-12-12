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
        GpuTemp: Temp(r.GpuTemp, LookColor.GpuTemp),
        GpuPeak: Peak(p.Gpu),
        GpuLoad: Load(r.GpuLoad, LookColor.GpuLoad),
        GpuMemory: Memory(r.VramUsedMB, r.VramTotalMB, r.VramLoad, LookColor.GpuMemory),
        GpuFree: Free(r.VramUsedMB, r.VramTotalMB, r.VramLoad, LookColor.GpuFree),
        CpuTemp: Temp(r.CpuTemp, LookColor.CpuTemp),
        CpuPeak: Peak(p.Cpu),
        CpuLoad: Load(r.CpuLoad, LookColor.CpuLoad),
        RamTemp: Temp(r.RamTemp, LookColor.RamTemp),
        RamPeak: Peak(p.Ram),
        RamMemory: Memory(r.RamUsedMB, r.RamTotalMB, r.RamLoad, LookColor.RamMemory),
        RamFree: Free(r.RamUsedMB, r.RamTotalMB, r.RamLoad, LookColor.RamFree),
        Fps: B) // filled in by the window, which tracks the app in front
    {
        LargeMemory = Math.Max(r.VramTotalMB ?? 0, r.RamTotalMB ?? 0) >= 99.95 * 1024, // shown as "100.0"
    };

    /// <summary>"144 FPS" for the app in front, or "— FPS" when it isn't drawing frames or FPS can't be read.</summary>
    public static Display FpsOf(float? fps) =>
        fps is float f ? new Display(ValueFormat.FrameRate(f, FormatOf(LookColor.Fps)), Tone.Normal) : new Display(ValueFormat.NoFrameRate(FormatOf(LookColor.Fps)), Tone.Missing);

    /// <summary>The user's formats (see <see cref="ValueFormat"/>). Replaced as a whole when they change: the sensor thread reads them.</summary>
    public static IReadOnlyDictionary<LookColor, int> Formats { get; set; } = new Dictionary<LookColor, int>();

    private static int FormatOf(LookColor what) => Formats.TryGetValue(what, out int format) ? format : 0;

    /// <summary>Temperatures in °F instead of °C.</summary>
    public static bool Fahrenheit { get; set; }

    /// <summary>"60°C", or the same in °F.</summary>
    public static string Degrees(float celsius) =>
        Fahrenheit ? $"{(int)MathF.Round(celsius * 9 / 5 + 32)}°F" : $"{(int)MathF.Round(celsius)}°C";

    /// <summary>Colored by its °C, whichever it's shown in.</summary>
    private static Display Temp(float? celsius, LookColor what) =>
        celsius is float c ? new Display(ValueFormat.Temperature(c, FormatOf(what)), Threshold((int)MathF.Round(c))) : M;

    /// <summary>Same thresholds for °C and %, by default under 50 green, 50–80 yellow, over 80 red.</summary>
    private static Display Load(float? percent, LookColor what) =>
        percent is float p ? new Display(ValueFormat.Load(p, FormatOf(what)), Threshold((int)MathF.Round(p))) : M;

    /// <summary>"(91°C top)": highest temperature in the last 24 h; blank until there is one.</summary>
    private static Display Peak(float? peak) =>
        peak is float v ? new Display(ValueFormat.Top(v, FormatOf(LookColor.TopTemp)), Tone.Peak) : B;

    /// <summary>"used / total GB (percent)", colored by how full it is.</summary>
    private static Display Memory(double? usedMB, double? totalMB, float? percent, LookColor what)
    {
        if (usedMB is not double used || totalMB is not double total || percent is not float p)
            return M;
        return new Display(ValueFormat.Memory(used / 1024, total / 1024, p, FormatOf(what)), Threshold((int)MathF.Round(p)));
    }

    /// <summary>
    /// "12.0 GB free": total minus used, from the same reading as the memory cell so the numbers add
    /// up, and colored the same way (it turns red as memory runs out).
    /// </summary>
    private static Display Free(double? usedMB, double? totalMB, float? percent, LookColor what)
    {
        if (usedMB is not double used || totalMB is not double total || percent is not float p)
            return M;
        return new Display(ValueFormat.Free(Math.Max(0, total - used) / 1024, Math.Max(0, 100 - p), FormatOf(what)), Threshold((int)MathF.Round(p)));
    }

    public static Tone Threshold(int value) => value < WarmFrom ? Tone.Cool : value <= HotAbove ? Tone.Warm : Tone.Hot;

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

    public GraphLayout Graphs { get; init; }

    /// <summary>The formats of the values (see <see cref="Look.FormatsKey"/>).</summary>
    public string? Formats { get; init; }

    /// <summary>What's left out even so, a bit per <see cref="GridItem"/>: it's in another window (see <see cref="Modules"/>).</summary>
    public int Without { get; init; }

    public bool Has(GridItem item) => (Without >> (int)item & 1) == 0;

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
    private const TextFormatFlags Left = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoClipping;
    private const TextFormatFlags Right = TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    /// <summary>A value, and what it's called when the user changes how it looks.</summary>
    private sealed record Cell(LookColor What, Func<View, Display> Value);

    /// <summary>One component's shown values, left to right; null for those it doesn't have or that are hidden.</summary>
    /// <param name="Named">Whether its name is shown.</param>
    private sealed record Component(string Label, LookColor What, Func<Palette, Color> Color, bool Named, Cell? Temp, Cell? Peak, Cell? Load, Cell? Memory, Cell? Free)
    {
        public bool IsEmpty => Temp is null && Peak is null && Load is null && Memory is null && Free is null;

        public IEnumerable<Cell> Cells => new[] { Temp, Peak, Load, Memory, Free }.OfType<Cell>();

        /// <summary>All its texts.</summary>
        public IEnumerable<LookColor> Texts => Named ? Cells.Select(c => c.What).Prepend(What) : Cells.Select(c => c.What);
    }

    /// <summary>A font with what's needed to place text in it.</summary>
    private sealed record Face(Font Font, char WidestDigit, int Ascent)
    {
        public int Below => Font.Height - Ascent;
    }

    /// <summary>A row of texts: where it starts, and its height, of which some is for graphs above and below the texts.</summary>
    private readonly record struct Band(int Top, int Above, int Text, int Below, int Ascent)
    {
        public int Height => Above + Text + Below;
        public int TextTop => Top + Above;
    }

    private static readonly Cell FpsCell = new(LookColor.Fps, v => v.Fps);

    private readonly float _scale;
    private readonly Look _look;
    private readonly FrameSetup? _grid;
    private readonly bool _paintsBoxes;
    private readonly bool _fps;
    private readonly string? _message;
    private readonly Dictionary<(string Font, bool Bold, bool Italic, int Size), Face> _faces = new();
    private readonly Component[] _components;
    private readonly List<(string Text, LookColor What, Func<Palette, Color> Color, int X, int Y)> _labels = new();
    private readonly List<(Cell Cell, int Left, int Right, int Y)> _cells = new();
    private readonly List<Rectangle> _dividers = new(); // one line: between the components, 1 px wide
    private readonly List<Rectangle> _boxes = new(); // a frame setup's
    private readonly List<(LookColor What, Rectangle Area)> _graphs = new();
    private readonly List<LookColor> _edgeGraphs = new(); // those to place along an edge, when the rest is laid out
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

    /// <summary>Whether there's nothing in it.</summary>
    public bool IsEmpty => _labels.Count == 0 && _cells.Count == 0 && _status is null;

    /// <param name="arrangement">Boxes to place the texts by, instead of the user's frame setup; they aren't drawn.</param>
    /// <param name="useGrid">Whether the user's frame setup is used, where no arrangement is given: the MiniMon window's is, a module's not.</param>
    public Readout(float scale, bool oneLine, Contents contents, Look? look = null, FrameSetup? arrangement = null, bool useGrid = true)
    {
        _scale = scale;
        _look = look ?? Plain;
        OneLine = oneLine;
        Contents = contents;
        FontsKey = _look.FontsKey;
        GridKey = _look.Grid.Key;
        TextSize = _look.TextSize;
        _grid = arrangement ?? (useGrid && _look.Grid.On ? _look.Grid : null);
        _paintsBoxes = arrangement is null;
        _fps = contents.Fps && contents.Has(GridItem.Fps);
        _message = contents.Has(GridItem.Status) ? contents.StatusMessage : null;

        Cell? If(GridItem item, Reading reading, LookColor what, Func<View, Display> value) =>
            (contents.Readings & reading) != 0 && contents.Has(item) ? new Cell(what, value) : null;
        Cell? Peak(GridItem item, Reading temp, Func<View, Display> value) => contents.Peaks ? If(item, temp, LookColor.TopTemp, value) : null;
        _components = new Component[]
        {
            new(contents.Names.Gpu ?? "GPU", LookColor.GpuLabel, p => p.Gpu, contents.Has(GridItem.GpuName),
                If(GridItem.GpuTemp, Reading.GpuTemp, LookColor.GpuTemp, v => v.GpuTemp), Peak(GridItem.GpuTop, Reading.GpuTemp, v => v.GpuPeak),
                If(GridItem.GpuLoad, Reading.GpuLoad, LookColor.GpuLoad, v => v.GpuLoad), If(GridItem.GpuMemory, Reading.GpuMemory, LookColor.GpuMemory, v => v.GpuMemory),
                If(GridItem.GpuFree, Reading.GpuFree, LookColor.GpuFree, v => v.GpuFree)),
            new(contents.Names.Ram ?? "RAM", LookColor.RamLabel, p => p.Ram, contents.Has(GridItem.RamName),
                If(GridItem.RamTemp, Reading.RamTemp, LookColor.RamTemp, v => v.RamTemp), Peak(GridItem.RamTop, Reading.RamTemp, v => v.RamPeak),
                null, If(GridItem.RamMemory, Reading.RamMemory, LookColor.RamMemory, v => v.RamMemory), If(GridItem.RamFree, Reading.RamFree, LookColor.RamFree, v => v.RamFree)),
            new(contents.Names.Cpu ?? "CPU", LookColor.CpuLabel, p => p.Cpu, contents.Has(GridItem.CpuName),
                If(GridItem.CpuTemp, Reading.CpuTemp, LookColor.CpuTemp, v => v.CpuTemp), Peak(GridItem.CpuTop, Reading.CpuTemp, v => v.CpuPeak),
                If(GridItem.CpuLoad, Reading.CpuLoad, LookColor.CpuLoad, v => v.CpuLoad), null, null),
        }.Where(c => !c.IsEmpty).ToArray();

        var size = (_grid is not null ? LayOutGrid(_grid) : null) ?? (oneLine || _components.Length == 0 ? LayOutLine() : LayOutTable());
        Size = AddEdgeGraphs(size);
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
    public static Font MakeFont(TextStyle style, bool italic, float px)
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

    /// <summary>The room for a value: for its widest text, and for a graph that's as wide as that, above or below it.</summary>
    /// <param name="large">For memory of 100 GB or more, even if there's less: the table has the room.</param>
    private int SlotFor(LookColor what, bool large)
    {
        int room = RoomFor(what, ValueFormat.Widest(what, _look.FormatOf(what), large));
        return Contents.Graphs is { Place: GraphPlace.Above or GraphPlace.Below } graphs && graphs.Has(what) ? Math.Max(room, S(graphs.Width)) : room;
    }

    /// <summary>A row of texts, possibly of different sizes, standing on one line, with the room their graphs need above and below.</summary>
    private Band BandOf(int top, IEnumerable<LookColor> texts)
    {
        var all = texts.ToList();
        if (all.Count == 0)
            return new Band(top, 0, 0, 0, 0);
        var faces = all.Select(FaceOf).ToList();
        // Texts with a frame of their own need the room for it above and below.
        int above = all.Max(t => FrameRoom(t).Top), below = all.Max(t => FrameRoom(t).Bottom);
        int ascent = above + faces.Max(f => f.Ascent), height = ascent + faces.Max(f => f.Below) + below;
        if (!all.Any(Contents.Graphs.Has))
            return new Band(top, 0, height, 0, ascent);
        int tall = Contents.Graphs.Height, extra = Math.Max(0, S(tall) - height);
        return Contents.Graphs.Place switch
        {
            GraphPlace.Above => new Band(top, S(tall > 0 ? tall : 10) + S(2), height, 0, ascent),
            GraphPlace.Below => new Band(top, 0, height, S(tall > 0 ? tall : 10) + S(2), ascent),
            GraphPlace.Beside or GraphPlace.Before => new Band(top, extra / 2, height, extra - extra / 2, ascent),
            _ => new Band(top, 0, height, 0, ascent),
        };
    }

    private int TopOf(LookColor what, Band row) => row.TextTop + row.Ascent - FaceOf(what).Ascent;

    // ---- a text's own frame ----------------------------------------------------------------

    /// <summary>How thick a frame's line is, px.</summary>
    private int FrameLine(TextFrame frame) => Math.Max(1, S(frame.Width));

    /// <summary>How far a frame's outer edge is from its text on each side, px; below 0 it's inside the text's room.</summary>
    private Edges FrameOutside(TextFrame frame)
    {
        int line = FrameLine(frame), across = S(4), down = S(1);
        var more = frame.Edges.Scaled(_scale);
        return new Edges(line + across + more.Left, line + down + more.Top, line + across + more.Right, line + down + more.Bottom);
    }

    /// <summary>The room a text's own frame takes around it, px.</summary>
    private Edges FrameRoom(LookColor what)
    {
        var frame = _look.FrameOf(what);
        if (!frame.IsOn)
            return default;
        var outside = FrameOutside(frame);
        return new Edges(Math.Max(0, outside.Left), Math.Max(0, outside.Top), Math.Max(0, outside.Right), Math.Max(0, outside.Bottom));
    }

    // ---- layout ----------------------------------------------------------------------------

    private LookColor StatusText => LookColor.StatusOptimal + Math.Max(0, Contents.Status - Status.Optimal);

    /// <summary>The room a value needs for a graph beside it.</summary>
    private int GraphRoom(LookColor what) =>
        Contents.Graphs is { Place: GraphPlace.Beside or GraphPlace.Before } graphs && graphs.Has(what) ? S(6) + S(graphs.Width) : 0;

    /// <summary>The part of that before the value.</summary>
    private int GraphRoomBefore(LookColor what) => Contents.Graphs.Place == GraphPlace.Before ? GraphRoom(what) : 0;

    /// <summary>Places a value, and its graph if it has one.</summary>
    private void Place(Cell cell, int left, int right, Band row)
    {
        int top = TopOf(cell.What, row);
        _cells.Add((cell, left, right, top));
        if (!Contents.Graphs.Has(cell.What))
            return;
        int width = S(Contents.Graphs.Width), height = Contents.Graphs.Height > 0 ? S(Contents.Graphs.Height) : row.Text - 2;
        switch (Contents.Graphs.Place)
        {
            case GraphPlace.Behind:
                _graphs.Add((cell.What, new Rectangle(left, top, right - left, FaceOf(cell.What).Font.Height)));
                break;
            case GraphPlace.Beside:
                _graphs.Add((cell.What, new Rectangle(right + FrameRoom(cell.What).Right + S(6), row.TextTop + (row.Text - height) / 2, width, height)));
                break;
            case GraphPlace.Before:
                _graphs.Add((cell.What, new Rectangle(left - FrameRoom(cell.What).Left - S(6) - width, row.TextTop + (row.Text - height) / 2, width, height)));
                break;
            case GraphPlace.Above:
                _graphs.Add((cell.What, new Rectangle(left, row.Top, right - left, row.Above - S(2))));
                break;
            case GraphPlace.Below:
                _graphs.Add((cell.What, new Rectangle(left, row.TextTop + row.Text + S(2), right - left, row.Below - S(2))));
                break;
            case GraphPlace.Top or GraphPlace.Bottom or GraphPlace.LeftSide or GraphPlace.RightSide:
                _edgeGraphs.Add(cell.What);
                break;
        }
    }

    /// <summary>The graphs behind a whole row, if that's where they are.</summary>
    private void PlaceRowGraphs(IEnumerable<LookColor> values, Rectangle area)
    {
        if (Contents.Graphs.Place == GraphPlace.Row)
            _graphs.AddRange(values.Where(Contents.Graphs.Has).Select(what => (what, area)));
    }

    /// <summary>Graphs along an edge: they get room of their own there.</summary>
    private Size AddEdgeGraphs(Size size)
    {
        int count = _edgeGraphs.Count, gap = S(4);
        if (count == 0)
            return size;
        var place = Contents.Graphs.Place;
        int width = S(Contents.Graphs.Width), height = S(Contents.Graphs.Height);
        if (place is GraphPlace.Top or GraphPlace.Bottom)
        {
            if (height == 0)
                height = S(24);
            size.Width = Math.Max(size.Width, count * S(GraphLook.MinWidth) + (count - 1) * gap);
            int top = place == GraphPlace.Top ? 0 : size.Height + gap;
            if (place == GraphPlace.Top)
                Shift(0, height + gap);
            for (int i = 0; i < count; i++)
            {
                int left = (size.Width + gap) * i / count, right = (size.Width + gap) * (i + 1) / count - gap;
                _graphs.Add((_edgeGraphs[i], new Rectangle(left, top, right - left, height)));
            }
            return new Size(size.Width, size.Height + height + gap);
        }

        // Below each other, or side by side where that's too low.
        bool stacked = size.Height >= count * S(10) + (count - 1) * gap;
        int across = stacked ? width : count * width + (count - 1) * gap, start = place == GraphPlace.LeftSide ? 0 : size.Width + S(8);
        if (place == GraphPlace.LeftSide)
            Shift(across + S(8), 0);
        for (int i = 0; i < count; i++)
        {
            int top = (size.Height + gap) * i / count, bottom = (size.Height + gap) * (i + 1) / count - gap;
            _graphs.Add((_edgeGraphs[i], stacked ? new Rectangle(start, top, width, bottom - top) : new Rectangle(start + i * (width + gap), 0, width, size.Height)));
        }
        return new Size(size.Width + across + S(8), size.Height);
    }

    /// <summary>Moves everything that's been placed.</summary>
    private void Shift(int x, int y)
    {
        for (int i = 0; i < _labels.Count; i++)
            _labels[i] = _labels[i] with { X = _labels[i].X + x, Y = _labels[i].Y + y };
        for (int i = 0; i < _cells.Count; i++)
            _cells[i] = _cells[i] with { Left = _cells[i].Left + x, Right = _cells[i].Right + x, Y = _cells[i].Y + y };
        foreach (var rectangles in new[] { _dividers, _boxes })
        {
            for (int i = 0; i < rectangles.Count; i++)
                rectangles[i] = new Rectangle(rectangles[i].X + x, rectangles[i].Y + y, rectangles[i].Width, rectangles[i].Height);
        }
        for (int i = 0; i < _graphs.Count; i++)
            _graphs[i] = _graphs[i] with { Area = new Rectangle(_graphs[i].Area.X + x, _graphs[i].Area.Y + y, _graphs[i].Area.Width, _graphs[i].Area.Height) };
        if (_status is Point p)
            _status = new Point(p.X + x, p.Y + y);
    }

    private Size LayOutTable()
    {
        // The names, in a column of their own, with room for their frames.
        var named = _components.Where(c => c.Named).ToList();
        int labelLeft = named.Select(c => FrameRoom(c.What).Left).DefaultIfEmpty(0).Max();
        int x = named.Count == 0 ? 0 : labelLeft + named.Max(c => RoomFor(c.What, c.Label)) + named.Max(c => FrameRoom(c.What).Right);
        (int Left, int Right)? Column(Func<Component, Cell?> value, int gap)
        {
            var shown = _components.Select(value).OfType<Cell>().ToList();
            if (shown.Count == 0)
                return null;
            int roomLeft = shown.Max(c => FrameRoom(c.What).Left), roomRight = shown.Max(c => FrameRoom(c.What).Right);
            int before = shown.Max(c => GraphRoomBefore(c.What)), left = x + (x > 0 ? gap : 0) + before + roomLeft;
            int right = left + shown.Max(c => SlotFor(c.What, large: true));
            x = right + roomRight + shown.Max(c => GraphRoom(c.What)) - before;
            return (left, right);
        }

        int gap = S(14);
        var columns = new (Func<Component, Cell?> Value, (int Left, int Right)? Place)[]
        {
            (c => c.Temp, Column(c => c.Temp, gap)),
            (c => c.Peak, Column(c => c.Peak, S(6))), // the peak belongs to the temperature: a small gap
            (c => c.Load, Column(c => c.Load, gap)),
            (c => c.Memory, Column(c => c.Memory, gap)),
            (c => c.Free, Column(c => c.Free, gap)),
        };

        // FPS goes in the CPU row, in a column the CPU doesn't use if it has room for it; otherwise
        // in one of its own at the end.
        int fpsRow = -1;
        (int Left, int Right) fps = default;
        if (_fps)
        {
            int cpu = Array.FindIndex(_components, c => c.What == LookColor.CpuLabel), room = SlotFor(LookColor.Fps, large: true);
            var fpsFrame = FrameRoom(LookColor.Fps);
            fpsRow = cpu >= 0 ? cpu : _components.Length - 1;
            var spare = cpu >= 0 ? columns[3].Place ?? columns[4].Place : null;
            if (spare is (int l, int r) && r - l >= room && fpsFrame == default)
            {
                fps = (l, r);
            }
            else
            {
                fps = (x + gap + fpsFrame.Left, x + gap + fpsFrame.Left + room);
                x = fps.Right + fpsFrame.Right;
            }
        }

        int y = 0;
        for (int i = 0; i < _components.Length; i++)
        {
            var c = _components[i];
            var row = BandOf(y, c.Texts.Concat(i == fpsRow ? new[] { LookColor.Fps } : Array.Empty<LookColor>()));
            if (c.Named)
                _labels.Add((c.Label, c.What, c.Color, labelLeft, TopOf(c.What, row)));
            PlaceRowGraphs(c.Texts, new Rectangle(0, y, x, row.Height));
            foreach (var (value, place) in columns)
            {
                if (place is (int left, int right) && value(c) is { } shown)
                    Place(shown, left, right, row);
            }
            if (i == fpsRow)
                _cells.Add((FpsCell, fps.Left, fps.Right, TopOf(LookColor.Fps, row)));
            y += row.Height + S(5);
        }
        if (_message is not null)
        {
            var room = FrameRoom(StatusText);
            _status = new Point(room.Left, y + room.Top);
            x = Math.Max(x, room.Left + WidthOf(StatusText, _message) + room.Right);
            y += room.Top + FaceOf(StatusText).Font.Height + room.Bottom + S(5);
        }
        return new Size(x, Math.Max(1, y - S(5)));
    }

    private Size LayOutLine()
    {
        var all = _components.SelectMany(c => c.Texts).ToList();
        if (_fps)
            all.Add(LookColor.Fps);
        if (_message is not null)
            all.Add(StatusText);
        if (all.Count == 0)
            return new Size(1, 1);
        var row = BandOf(0, all);

        int x = 0;
        void Add(Cell? cell, int gap)
        {
            if (cell is null)
                return;
            var room = FrameRoom(cell.What);
            int left = x + gap + GraphRoomBefore(cell.What) + room.Left;
            x = left + SlotFor(cell.What, Contents.LargeMemory);
            Place(cell, left, x, row);
            x += room.Right + GraphRoom(cell.What) - GraphRoomBefore(cell.What);
        }

        foreach (var c in _components)
        {
            if (x > 0)
            {
                _dividers.Add(new Rectangle(x + S(14), 0, 1, row.Height));
                x += S(28);
            }
            int start = x;
            if (c.Named)
            {
                var room = FrameRoom(c.What);
                _labels.Add((c.Label, c.What, c.Color, x + room.Left, TopOf(c.What, row)));
                x += room.Left + RoomFor(c.What, c.Label) + room.Right;
            }
            int First(int gap) => x == start ? 0 : gap; // nothing before it
            Add(c.Temp, First(S(8)));
            Add(c.Peak, First(S(6)));
            Add(c.Load, First(S(10)));
            Add(c.Memory, First(S(10)));
            Add(c.Free, First(S(10)));
            PlaceRowGraphs(c.Texts, new Rectangle(start, 0, x - start, row.Height));
        }
        if (_fps)
            Add(FpsCell, x > 0 ? S(14) : 0);
        if (_message is not null)
        {
            if (x > 0)
            {
                _dividers.Add(new Rectangle(x + S(14), 0, 1, row.Height));
                x += S(28);
            }
            var room = FrameRoom(StatusText);
            _status = new Point(x + room.Left, TopOf(StatusText, row));
            x += room.Left + WidthOf(StatusText, _message) + room.Right;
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
            var cell = item switch
            {
                GridItem.GpuTemp or GridItem.RamTemp or GridItem.CpuTemp => component?.Temp,
                GridItem.GpuTop or GridItem.RamTop or GridItem.CpuTop => component?.Peak,
                GridItem.GpuLoad or GridItem.CpuLoad => component?.Load,
                GridItem.GpuMemory or GridItem.RamMemory => component?.Memory,
                GridItem.GpuFree or GridItem.RamFree => component?.Free,
                GridItem.Fps when _fps => FpsCell,
                _ => null,
            };
            int Framed(LookColor what, int width) => FrameRoom(what) is var room ? room.Left + width + room.Right : width;
            if (cell is not null)
                return new Placed(cell.What, cell, null, Framed(cell.What, SlotFor(cell.What, Contents.LargeMemory)) + GraphRoom(cell.What));
            if (item is GridItem.GpuName or GridItem.RamName or GridItem.CpuName && component is { Named: true })
                return new Placed(component.What, null, component, Framed(component.What, WidthOf(component.What, component.Label)));
            if (item == GridItem.Status && _message is not null)
                return new Placed(StatusText, null, null, Framed(StatusText, WidthOf(StatusText, _message)));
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
            var row = BandOf(y + edgeY, filled.Where(b => b.Row == r).SelectMany(b => b.Items).Select(i => i.What));
            int height = row.Height + 2 * edgeY;
            foreach (var b in boxes.Where(b => b.Row == r))
            {
                var mine = ColumnsOf(b.Column, b.Span);
                if (mine.Count == 0)
                    continue;
                var area = Rectangle.FromLTRB(lefts[mine[0]], y, lefts[mine[^1]] + widths[mine[^1]], y + height);
                if (_paintsBoxes)
                    _boxes.Add(area);
                PlaceRowGraphs(b.Items.Where(i => i.Value is not null).Select(i => i.What), Rectangle.Inflate(area, -grid.Line, -grid.Line));
                int free = area.Width - 2 * edgeX - TextWidth(b.Items);
                int left = area.Left + edgeX + (grid.Align switch { GridAlign.Left => 0, GridAlign.Center => free / 2, _ => free });
                foreach (var i in b.Items)
                {
                    int before = GraphRoomBefore(i.What), inside = left + FrameRoom(i.What).Left;
                    if (i.Value is not null)
                        Place(i.Value, inside + before, inside + before + SlotFor(i.What, Contents.LargeMemory), row);
                    else if (i.Name is not null)
                        _labels.Add((i.Name.Label, i.What, i.Name.Color, inside, TopOf(i.What, row)));
                    else
                        _status = new Point(inside, TopOf(i.What, row));
                    left += i.Width + spacing;
                }
            }
            y += height + gap;
        }
        return new Size(x - gap, y - gap);
    }

    // ---- painting --------------------------------------------------------------------------

    /// <summary>Draws a frame setup's boxes, which go below the readings.</summary>
    /// <param name="behind">What's behind the window, if the colors should be told apart from that.</param>
    public void PaintBoxes(Graphics g, Point origin, bool minimal, Backdrop? behind = null)
    {
        if (_boxes.Count == 0)
            return;
        var grid = _look.Grid;
        var state = g.Save();
        bool filled = _look[LookColor.GridFill] is not null;
        using var fill = new SolidBrush(Color.FromArgb(grid.Fill * 255 / 100, _look.InEffect(LookColor.GridFill, minimal)!.Value));
        using var line = new Pen(_look.InEffect(LookColor.GridLine, minimal)!.Value, Math.Max(1, grid.Line));
        foreach (var box in _boxes)
        {
            var area = new Rectangle(box.X + origin.X, box.Y + origin.Y, box.Width, box.Height);
            int corner = Math.Min(S(grid.Corner), Math.Min(area.Width, area.Height) / 2);
            if (behind is not null && !filled)
                line.Color = Backdrop.Readable(_look.InEffect(LookColor.GridLine, minimal)!.Value, behind.Behind(area), 3);
            if (corner == 0)
            {
                if (filled)
                    g.FillRectangle(fill, area);
                Chrome.PaintFrame(g, area, grid.Line, line.Color, 0);
                continue;
            }
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float half = grid.Line / 2f;
            using var path = Chrome.Rounded(new RectangleF(area.X + half, area.Y + half, area.Width - grid.Line - 1, area.Height - grid.Line - 1), corner - half);
            if (filled)
                g.FillPath(fill, path);
            if (grid.Line > 0)
                g.DrawPath(line, path);
        }
        g.Restore(state);
    }

    /// <summary>Draws the graphs, which go below the readings.</summary>
    public void PaintGraphs(Graphics g, Point origin, GraphHistory history, Palette palette, bool minimal, GraphMark? mark, Backdrop? behindWindow = null)
    {
        var colors = _look.GraphColors(palette, minimal);
        bool behind = Contents.Graphs.Place is GraphPlace.Behind or GraphPlace.Row;
        foreach (var (what, area) in _graphs)
        {
            var place = new Rectangle(area.X + origin.X, area.Y + origin.Y, area.Width, area.Height);
            GraphPainter.Paint(g, place, _look.Graphs, _look.GraphStyleOf(what), history, what, colors.Against(behindWindow?.Behind(place)), mark?.TimeOf(what), behind);
        }
    }

    /// <summary>The graphs at a point, relative to the readout's corner.</summary>
    public IReadOnlyList<(LookColor What, Rectangle Area)> GraphsAt(Point p) => _graphs.Where(graph => graph.Area.Contains(p)).ToList();

    /// <summary>Whether a point is at the edge of a graph by which it can be made wider or taller.</summary>
    public (bool Wider, bool Taller) GraphEdgeAt(Point p)
    {
        int near = Math.Max(3, S(3));
        bool wide = Contents.Graphs.Place is GraphPlace.Beside or GraphPlace.Before or GraphPlace.Above or GraphPlace.Below or GraphPlace.LeftSide or GraphPlace.RightSide;
        bool tall = Contents.Graphs.Place is GraphPlace.Beside or GraphPlace.Before or GraphPlace.Above or GraphPlace.Below or GraphPlace.Top or GraphPlace.Bottom;
        foreach (var (_, r) in _graphs)
        {
            bool atRight = wide && Math.Abs(p.X - r.Right) <= near && p.Y >= r.Top - near && p.Y <= r.Bottom + near;
            bool atBottom = tall && Math.Abs(p.Y - r.Bottom) <= near && p.X >= r.Left && p.X <= r.Right + near;
            if (atRight || atBottom)
                return (atRight, atBottom);
        }
        return default;
    }

    /// <summary>How tall the graphs are, px.</summary>
    public int GraphHeight => _graphs.Count > 0 ? _graphs[0].Area.Height : 0;

    /// <summary>
    /// The color that keeps text apart from what's behind it: the background's, or if that's hardly
    /// there black or white, as it would otherwise only color the text's edges.
    /// </summary>
    public static Color RimColor(Palette palette, double background) =>
        background >= 0.5 ? palette.Background : Look.IsLight(palette.Background) ? Color.White : Palette.Dark.Background;

    /// <summary>
    /// Draws the readings with their top-left corner at <paramref name="origin"/>, without a
    /// background, in <paramref name="palette"/>'s colors and the user's own.
    /// </summary>
    /// <param name="background">How solid the background is, 0 to 1.</param>
    /// <param name="seeThrough">It's drawn where there's nothing to smooth the text against (see <see cref="LayeredSurface"/>).</param>
    /// <param name="behind">What's behind the window, if the colors should be told apart from that.</param>
    public void Paint(Graphics g, Point origin, View v, Palette palette, double background = 1, bool seeThrough = false, Backdrop? behind = null)
    {
        bool minimal = !Look.IsLight(palette.Background);
        var rim = RimColor(palette, background);

        // Collected first: every outline goes below every text, also its neighbors', and every frame below those.
        var texts = new List<(string Text, Font Font, Rectangle Area, Color Color, TextFormatFlags Flags, int Outline, Color OutlineColor, bool Edge, Color Rim)>();
        var frames = new List<(Rectangle Area, int Line, Color Color, int Radius)>();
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
            // as itself: something dark (or light) goes around it.
            edge |= width == 0 && background < 0.5;
            var area = Rectangle.FromLTRB(origin.X + left, origin.Y + top, origin.X + right, origin.Y + top + font.Height);
            var ownRim = rim;
            if (behind is not null)
            {
                var there = behind.Behind(area);
                color = Backdrop.Readable(color, there);
                ownRim = Backdrop.RimOf(color, there);
                edge &= width == 0;
                if (width > 0 && Look.Contrast(outline, color) < 4)
                    outline = ownRim; // dark text in a dark outline
            }
            texts.Add((text, font, area, color, flags, width, outline, edge, ownRim));

            var frame = _look.FrameOf(what);
            if (!frame.IsOn)
                return;
            var o = FrameOutside(frame);
            var around = Rectangle.FromLTRB(area.Left - o.Left, area.Top - o.Top, area.Right + o.Right, area.Bottom + o.Bottom);
            var line = frame.Color ?? Look.StandardFrame; // not the window frame's: that's the window's own
            if (behind is not null)
                line = Backdrop.Readable(line, behind.Behind(around), 3);
            frames.Add((around, FrameLine(frame), line, frame.Rounded ? Math.Min(S(6), Math.Min(around.Width, around.Height) / 2) : 0));
        }

        if (_dividers.Count > 0)
        {
            using var brush = new SolidBrush(Color.FromArgb(0x60, behind is null ? palette.Peak : Backdrop.Readable(palette.Peak, behind.Average)));
            foreach (var d in _dividers)
                g.FillRectangle(brush, origin.X + d.X, origin.Y + d.Y, d.Width, d.Height);
        }
        foreach (var (text, what, color, x, y) in _labels)
            Draw(what, text, x, x + WidthOf(what, text), y, color(palette), Left);
        foreach (var (cell, left, right, y) in _cells)
        {
            var d = cell.Value(v);
            if (d.Text.Length > 0)
                Draw(cell.What, d.Text, left, right, y, _look.ColorOf(cell.What, d.Tone, palette), _valueFlags);
        }
        if (v.Status != Status.None && _message is not null && _status is Point at)
        {
            Draw(StatusText, _message, at.X, at.X + WidthOf(StatusText, _message), at.Y,
                _look.InEffect(StatusText, minimal) ?? palette.Normal, Left);
        }

        foreach (var f in frames)
            Chrome.PaintFrame(g, f.Area, f.Line, f.Color, f.Radius);
        if (_look.Shadow)
        {
            foreach (var t in texts)
            {
                int d = Math.Max(1, t.Font.Height / 14) + t.Outline + (t.Edge ? 1 : 0);
                TextRenderer.DrawText(g, t.Text, t.Font, new Rectangle(t.Area.X + d, t.Area.Y + d, t.Area.Width, t.Area.Height), behind is null ? Color.Black : t.Rim, t.Flags);
            }
        }
        foreach (var t in texts.Where(t => t.Outline > 0))
            OutlinedText.DrawAround(g, t.Text, t.Font, t.Area, t.Flags, t.OutlineColor, t.Outline + (t.Edge ? 1 : 0));
        foreach (var t in texts.Where(t => t.Edge))
            OutlinedText.DrawAround(g, t.Text, t.Font, t.Area, t.Flags, t.Rim, 1);
        foreach (var t in texts)
        {
            if (seeThrough)
                OutlinedText.Draw(g, t.Text, t.Font, t.Area, t.Flags, t.Color);
            else
                TextRenderer.DrawText(g, t.Text, t.Font, t.Area, t.Color, t.Flags);
        }
    }

    private static readonly Look Plain = new();

    public void Dispose()
    {
        foreach (var face in _faces.Values)
            face.Font.Dispose();
    }
}
