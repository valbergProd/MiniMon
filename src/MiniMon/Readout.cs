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

    /// <summary>The values of "Extra nerdy monitoring".</summary>
    public ExtraDisplays Extra { get; init; }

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
        Extra = ExtraDisplays.From(r.Extra, Formats),
    };

    /// <summary>"144 FPS" for the app in front, or "— FPS" when it isn't drawing frames or FPS can't be read.</summary>
    public static Display FpsOf(float? fps) =>
        fps is float f ? new Display(ValueFormat.FrameRate(f, FormatOf(LookColor.Fps)), Tone.Normal) : new Display(ValueFormat.NoFrameRate(FormatOf(LookColor.Fps)), Tone.Missing);

    /// <summary>What decides how values are written and colored, in place of the window's own (see <see cref="Use"/>).</summary>
    [ThreadStatic] private static Look? _instead;

    /// <summary>Until it's disposed of, on this thread, values are written and colored as another look says: the overlay has its own.</summary>
    public static IDisposable Use(Look look)
    {
        var before = _instead;
        _instead = look;
        return new Until(() => _instead = before);
    }

    private sealed class Until : IDisposable
    {
        private readonly Action _end;
        public Until(Action end) => _end = end;
        public void Dispose() => _end();
    }

    /// <summary>The user's formats (see <see cref="ValueFormat"/>). Replaced as a whole when they change: the sensor thread reads them.</summary>
    public static IReadOnlyDictionary<LookColor, int> Formats
    {
        get => _instead?.Formats ?? _windowFormats;
        set => _windowFormats = value;
    }

    private static IReadOnlyDictionary<LookColor, int> _windowFormats = new Dictionary<LookColor, int>();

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
    public static int WarmFrom
    {
        get => _instead?.WarmFrom ?? _windowWarmFrom;
        set => _windowWarmFrom = value;
    }

    public static int HotAbove
    {
        get => _instead?.HotAbove ?? _windowHotAbove;
        set => _windowHotAbove = value;
    }

    private static int _windowWarmFrom = Look.DefaultWarmFrom, _windowHotAbove = Look.DefaultHotAbove;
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

    // Extra nerdy monitoring (see Extras): off unless chosen.
    GpuHotSpot = 1 << 9, GpuMemTemp = 1 << 10, GpuPower = 1 << 11, GpuClock = 1 << 12, GpuMemClock = 1 << 13, GpuFan = 1 << 14,
    CpuPower = 1 << 15, CpuClock = 1 << 16, SsdTemp = 1 << 17, NetDown = 1 << 18, NetUp = 1 << 19, LowFps = 1 << 20, FrameTime = 1 << 21,
    Extra = (1 << 22) - (1 << 9),

    /// <summary>Only for graphs: whether FPS is shown is a setting of its own.</summary>
    Fps = 1 << 22,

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

    /// <summary>The word that goes with the status message isn't here: it has a window of its own.</summary>
    public bool WordAway { get; init; }

    /// <summary>The status message is that word.</summary>
    public bool IsWord { get; init; }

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
    private readonly Cell[] _extras; // the values of "Extra nerdy monitoring" that are shown
    private readonly List<(string Text, LookColor What, Func<Palette, Color> Color, int X, int Y)> _labels = new();
    private readonly List<(Cell Cell, int Left, int Right, int Y)> _cells = new();
    private readonly List<Rectangle> _dividers = new(); // one line: between the components, 1 px wide
    private readonly List<Rectangle> _boxes = new(); // a frame setup's
    private readonly List<(LookColor What, Rectangle Area)> _graphs = new();
    private readonly List<LookColor> _edgeGraphs = new(); // those to place along an edge, when the rest is laid out
    private TextFormatFlags _valueFlags = Right;
    private Point? _status;

    /// <summary>The room the texts need.</summary>
    public Size Size { get; }

    /// <summary>The room they take: more, if they've been spread (see <see cref="SpreadTo"/>).</summary>
    public Size Extent { get; private set; }

    private Size _extra; // room there is beyond what's needed

    /// <summary>Whether this is the one-line layout.</summary>
    public bool OneLine { get; }

    public Contents Contents { get; }

    /// <summary>The fonts it was laid out with (see <see cref="Look.FontsKey"/>).</summary>
    public string FontsKey { get; }

    /// <summary>The size of all text it was laid out with (see <see cref="Look.TextSize"/>).</summary>
    public int TextSize { get; }

    /// <summary>The space between the texts it was laid out with (see <see cref="Look.Spacing"/>).</summary>
    public int Spacing { get; }

    /// <summary>The same with each component's own (see <see cref="Look.SpacingKey"/>).</summary>
    public string SpacingKey { get; }

    /// <summary>How far the status message was moved (see <see cref="Look.StatusMove"/>).</summary>
    public Point StatusMove { get; }

    /// <summary>The frame setup it was laid out with (see <see cref="FrameSetup.Key"/>).</summary>
    public string GridKey { get; }

    /// <summary>The room of each text in it, for checking that they don't overlap.</summary>
    internal IReadOnlyList<Rectangle> TextAreas => _labels.Select(l => new Rectangle(l.X, l.Y, WidthOf(l.What, l.Text), FaceOf(l.What).Font.Height))
        .Concat(_cells.Select(c => new Rectangle(c.Left, c.Y, c.Right - c.Left, FaceOf(c.Cell.What).Font.Height)))
        .Concat(_status is Point at && _message is not null ? new[] { new Rectangle(at, new Size(WidthOf(StatusText, _message), FaceOf(StatusText).Font.Height)) } : Array.Empty<Rectangle>())
        .Concat(_status is Point from && StatusLabelArea is Rectangle label ? new[] { new Rectangle(from + (Size)label.Location, label.Size) } : Array.Empty<Rectangle>()).ToList();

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
        Spacing = _look.Spacing;
        SpacingKey = _look.SpacingKey;
        StatusMove = _look.StatusMove;
        _grid = arrangement ?? (useGrid && _look.Grid.On ? _look.Grid : null);
        _paintsBoxes = arrangement is null;
        _fps = contents.Fps && contents.Has(GridItem.Fps);
        _message = contents.Has(GridItem.Status) ? contents.StatusMessage : null;

        Cell? If(GridItem item, Reading reading, LookColor what, Func<View, Display> value) =>
            (contents.Readings & reading) != 0 && contents.Has(item) ? new Cell(what, value) : null;
        Cell? Peak(GridItem item, Reading temp, Func<View, Display> value) => contents.Peaks ? If(item, temp, LookColor.TopTemp, value) : null;
        _components = new Component[]
        {
            new(contents.Names.Gpu ?? "GPU", LookColor.GpuLabel, p => p.Gpu, contents.Has(GridItem.GpuName) && !_look.IsHiddenName(GridItem.GpuName),
                If(GridItem.GpuTemp, Reading.GpuTemp, LookColor.GpuTemp, v => v.GpuTemp), Peak(GridItem.GpuTop, Reading.GpuTemp, v => v.GpuPeak),
                If(GridItem.GpuLoad, Reading.GpuLoad, LookColor.GpuLoad, v => v.GpuLoad), If(GridItem.GpuMemory, Reading.GpuMemory, LookColor.GpuMemory, v => v.GpuMemory),
                If(GridItem.GpuFree, Reading.GpuFree, LookColor.GpuFree, v => v.GpuFree)),
            new(contents.Names.Ram ?? "RAM", LookColor.RamLabel, p => p.Ram, contents.Has(GridItem.RamName) && !_look.IsHiddenName(GridItem.RamName),
                If(GridItem.RamTemp, Reading.RamTemp, LookColor.RamTemp, v => v.RamTemp), Peak(GridItem.RamTop, Reading.RamTemp, v => v.RamPeak),
                null, If(GridItem.RamMemory, Reading.RamMemory, LookColor.RamMemory, v => v.RamMemory), If(GridItem.RamFree, Reading.RamFree, LookColor.RamFree, v => v.RamFree)),
            new(contents.Names.Cpu ?? "CPU", LookColor.CpuLabel, p => p.Cpu, contents.Has(GridItem.CpuName) && !_look.IsHiddenName(GridItem.CpuName),
                If(GridItem.CpuTemp, Reading.CpuTemp, LookColor.CpuTemp, v => v.CpuTemp), Peak(GridItem.CpuTop, Reading.CpuTemp, v => v.CpuPeak),
                If(GridItem.CpuLoad, Reading.CpuLoad, LookColor.CpuLoad, v => v.CpuLoad), null, null),
        }.Where(c => !c.IsEmpty).ToArray();
        _extras = Extras.All.Select((extra, i) => If(extra.Box, extra.Flag, extra.What, v => v.Extra[i])).OfType<Cell>().ToArray();

        Extent = Size = LayOut();
    }

    private Size LayOut()
    {
        _labels.Clear();
        _cells.Clear();
        _dividers.Clear();
        _boxes.Clear();
        _graphs.Clear();
        _edgeGraphs.Clear();
        _status = null;
        var size = (_grid is not null ? LayOutGrid(_grid) : null) ?? (OneLine || _components.Length == 0 ? LayOutLine() : LayOutTable());
        return AddEdgeGraphs(MoveStatus(size));
    }

    /// <summary>Moves the status message as far as the user wants it from its place, and makes the room it needs there.</summary>
    private Size MoveStatus(Size size)
    {
        // With nothing but the message, there's nothing to move it from: in a window of its own it's dragged.
        if (_status is not Point at || _message is null || StatusMove.IsEmpty || _components.Length == 0 && _extras.Length == 0 && !_fps)
            return size;
        at.Offset(S(StatusMove.X), S(StatusMove.Y));
        _status = at;
        var room = FrameRoom(StatusText);
        var area = Rectangle.FromLTRB(at.X - room.Left, at.Y - room.Top, at.X + WidthOf(StatusText, _message) + room.Right, at.Y + FaceOf(StatusText).Font.Height + room.Bottom);
        int left = Math.Max(0, -area.Left), top = Math.Max(0, -area.Top);
        if (left > 0 || top > 0)
            Shift(left, top);
        return new Size(Math.Max(size.Width, area.Right) + left, Math.Max(size.Height, area.Bottom) + top);
    }

    /// <summary>
    /// Spreads the texts over an area that has more room than they need: more space between the rows and
    /// the columns, up to a point, so they still belong together; a frame setup's boxes fill all of it.
    /// </summary>
    public void SpreadTo(Size area)
    {
        var extra = new Size(Math.Max(0, area.Width - Size.Width), Math.Max(0, area.Height - Size.Height));
        if (extra == _extra)
            return;
        _extra = extra;
        Extent = LayOut();
    }

    /// <summary>How tall a line of text is, for how far apart texts may be.</summary>
    private int LineHeight => FaceOf(LookColor.GpuTemp).Font.Height;

    /// <summary>The share of extra room each of some gaps gets, at most so many lines of text.</summary>
    private int Share(int extra, float gaps, float mostLines) => Share(extra, gaps, mostLines, Spacing);

    /// <summary>The same for a gap with a spacing of its own: never more than its share, so that all fit.</summary>
    private int Share(int extra, float gaps, float mostLines, int spacing) => gaps <= 0 ? 0 : (int)Math.Min(extra / gaps, mostLines * LineHeight * spacing / 100);

    private int S(int px) => (int)Math.Round(px * _scale);

    /// <summary>The space between two texts side by side, as close as chosen; they never touch.</summary>
    private int Gap(int px) => Gap(px, Spacing);

    private int Gap(int px, int spacing) => Math.Max(S(2), (int)Math.Round(S(px) * spacing / 100f));

    /// <summary>The same between two rows, which may touch: a line of text has some air of its own.</summary>
    private int RowGap(int px) => RowGap(px, Spacing);

    private int RowGap(int px, int spacing) => (int)Math.Round(S(px) * spacing / 100f);

    private int SpacingOf(Component c) => _look.SpacingOf(Look.PartOf(c.What));

    /// <summary>The spacing between two things side by side: that of the part of the PC both are about, or the general one.</summary>
    private int SpacingBetween(Part? a, Part? b) => a is not null && a == b ? _look.SpacingOf(a) : Spacing;

    // ---- fonts -----------------------------------------------------------------------------

    private Face FaceOf(LookColor what)
    {
        var key = what == LookColor.StatusWord ? _look.FontOfWord(Message) : _look.FontOf(what);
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
        var room = frame.IsOn ? Edges.Larger(default, FrameOutside(frame)) : default;
        // The word that goes with the status message, wherever it is around it.
        if (_message is not null && what == StatusText && StatusLabelArea is Rectangle label)
        {
            var its = FrameRoom(LookColor.StatusWord);
            room = Edges.Larger(room, new Edges(its.Left - label.Left, its.Top - label.Top, label.Right + its.Right - WidthOf(what, _message), label.Bottom + its.Bottom - FaceOf(what).Font.Height));
        }
        return room;
    }

    /// <summary>Where the word that goes with the status message is, from the message's corner; null without one.</summary>
    private Rectangle? StatusLabelArea
    {
        get
        {
            var label = _look.StatusLabel;
            if (!label.On || _message is null || Contents.WordAway || Contents.IsWord)
                return null;
            int width = WidthOf(LookColor.StatusWord, label.Text);
            var (face, its, frame) = (FaceOf(LookColor.StatusWord), FaceOf(StatusText), _look.FrameOf(StatusText));
            int between = S(5) + FrameRoom(LookColor.StatusWord).Right + (frame.IsOn ? Math.Max(0, FrameOutside(frame).Left) : 0);
            return new Rectangle(S(label.X) - width - between, S(label.Y) + its.Ascent - face.Ascent, width, face.Font.Height);
        }
    }

    // ---- layout ----------------------------------------------------------------------------

    private LookColor StatusText => Contents.IsWord ? LookColor.StatusWord : Message;

    /// <summary>Which status message it is now, also where only the word that goes with it is shown.</summary>
    private LookColor Message => LookColor.StatusOptimal + Math.Max(0, Contents.Status - Status.Optimal);

    private Color StatusColor(LookColor what, bool minimal, Palette palette) =>
        (what == LookColor.StatusWord ? _look[what] : null) ?? _look.InEffect(Message, minimal) ?? palette.Normal;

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
        // Extra room goes between the columns (not before a top temperature, which belongs to the temperature) and the rows.
        int gaps = new Func<Component, Cell?>[] { c => c.Temp, c => c.Load, c => c.Memory, c => c.Free }.Count(column => _components.Any(c => column(c) is not null)) - (x > 0 ? 0 : 1);
        int rows = _components.Length + (_message is null ? 0 : 1) + ExtraRows, taller = Share(_extra.Height, rows - 1, 1.5f);
        (int Left, int Right, int End)? Column(Func<Component, Cell?> value, int gap)
        {
            var shown = _components.Select(value).OfType<Cell>().ToList();
            if (shown.Count == 0)
                return null;
            int roomLeft = shown.Max(c => FrameRoom(c.What).Left), roomRight = shown.Max(c => FrameRoom(c.What).Right);
            int before = shown.Max(c => GraphRoomBefore(c.What)), left = x + (x > 0 ? gap : 0) + before + roomLeft;
            int right = left + shown.Max(c => SlotFor(c.What, large: true));
            x = right + roomRight + shown.Max(c => GraphRoom(c.What)) - before;
            return (left, right, x);
        }

        // Every column is as wide for all; how far it is from the last one is up to each component.
        int WideGap(int spacing) => Gap(14, spacing) + Share(_extra.Width, gaps, 3, spacing);
        int gap = WideGap(Spacing), names = x;
        var columns = new (Func<Component, Cell?> Value, (int Left, int Right, int End)? Place)[]
        {
            (c => c.Temp, Column(c => c.Temp, gap)),
            (c => c.Peak, Column(c => c.Peak, Gap(6))), // the peak belongs to the temperature: a small gap
            (c => c.Load, Column(c => c.Load, gap)),
            (c => c.Memory, Column(c => c.Memory, gap)),
            (c => c.Free, Column(c => c.Free, gap)),
        };

        // How far each component's columns are from where they'd be with the general spacing.
        int[] ShiftsOf(Component c)
        {
            int spacing = SpacingOf(c), sum = 0;
            var shifts = new int[columns.Length];
            for (int i = 0; i < columns.Length; i++)
            {
                bool first = names == 0 && !columns.Take(i).Any(p => p.Place is not null); // nothing before it
                if (columns[i].Place is not null && !first)
                    sum += i == 1 ? Gap(6, spacing) - Gap(6) : WideGap(spacing) - gap;
                shifts[i] = sum;
            }
            return shifts;
        }
        var moved = _components.Select(ShiftsOf).ToArray();
        x = names;
        for (int i = 0; i < _components.Length; i++)
        {
            for (int j = 0; j < columns.Length; j++)
            {
                if (columns[j].Place is { } place && columns[j].Value(_components[i]) is not null)
                    x = Math.Max(x, place.End + moved[i][j]);
            }
        }

        // FPS goes in the CPU row, in a column the CPU doesn't use if it has room for it; otherwise
        // in one of its own at the end.
        int fpsRow = -1;
        (int Left, int Right) fps = default;
        if (_fps)
        {
            int cpu = Array.FindIndex(_components, c => c.What == LookColor.CpuLabel), room = SlotFor(LookColor.Fps, large: true);
            var fpsFrame = FrameRoom(LookColor.Fps);
            fpsRow = cpu >= 0 ? cpu : _components.Length - 1;
            int unused = columns[3].Place is not null ? 3 : 4;
            var spare = cpu >= 0 ? columns[unused].Place : null;
            if (spare is (int l, int r, int end) && r - l >= room && fpsFrame == default && GraphRoom(LookColor.Fps) == 0)
            {
                fps = (l + moved[cpu][unused], r + moved[cpu][unused]);
                x = Math.Max(x, end + moved[cpu][unused]);
            }
            else
            {
                int before = Gap(14) + fpsFrame.Left + GraphRoomBefore(LookColor.Fps);
                fps = (x + before, x + before + room);
                x = fps.Right + fpsFrame.Right + GraphRoom(LookColor.Fps) - GraphRoomBefore(LookColor.Fps);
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
            for (int j = 0; j < columns.Length; j++)
            {
                if (columns[j].Place is { } place && columns[j].Value(c) is { } shown)
                    Place(shown, place.Left + moved[i][j], place.Right + moved[i][j], row);
            }
            if (i == fpsRow)
                Place(FpsCell, fps.Left, fps.Right, row);
            y += row.Height + RowGap(5) + taller;
        }
        // The extra values have no rows of their own: they go below, side by side as far as there's room.
        var extraRows = ExtraColumns(ref x, gap, out var lefts);
        int[] ExtraShifts(Cell[] some)
        {
            var shifts = new int[some.Length];
            for (int i = 1; i < some.Length; i++)
                shifts[i] = shifts[i - 1] + WideGap(SpacingBetween(Look.PartOf(some[i - 1].What), Look.PartOf(some[i].What))) - gap;
            return shifts;
        }
        foreach (var some in extraRows)
        {
            int last = some.Length - 1;
            x = Math.Max(x, lefts[last] + ExtraShifts(some)[last] + ExtraRoom(some[last]));
        }
        foreach (var some in extraRows)
        {
            var row = BandOf(y, some.Select(c => c.What));
            var shifts = ExtraShifts(some);
            for (int i = 0; i < some.Length; i++)
            {
                int left = lefts[i] + shifts[i] + FrameRoom(some[i].What).Left + GraphRoomBefore(some[i].What);
                Place(some[i], left, left + SlotFor(some[i].What, large: true), row);
            }
            PlaceRowGraphs(some.Select(c => c.What), new Rectangle(0, y, x, row.Height));
            y += row.Height + RowGap(5) + taller;
        }
        if (_message is not null)
        {
            var room = FrameRoom(StatusText);
            _status = new Point(room.Left, y + room.Top);
            x = Math.Max(x, room.Left + WidthOf(StatusText, _message) + room.Right);
            y += room.Top + FaceOf(StatusText).Font.Height + room.Bottom + RowGap(5) + taller;
        }
        return new Size(x, Math.Max(1, y - RowGap(5) - taller));
    }

    /// <summary>How many rows the extra values take at the least, for spreading the rows.</summary>
    private int ExtraRows => (_extras.Length + 2) / 3;

    private int ExtraRoom(Cell c) => FrameRoom(c.What) is var room ? room.Left + SlotFor(c.What, large: true) + room.Right + GraphRoom(c.What) : 0;

    /// <summary>The extra values in rows of as many as there's room for, in columns that start at the same places.</summary>
    /// <param name="width">How wide the table is; it becomes wider if one value needs it.</param>
    private Cell[][] ExtraColumns(ref int width, int gap, out int[] lefts)
    {
        var rooms = _extras.Select(ExtraRoom).ToArray();
        for (int columns = Math.Min(4, _extras.Length); columns > 0; columns--)
        {
            int n = columns;
            var widths = Enumerable.Range(0, n).Select(c => rooms.Where((_, i) => i % n == c).Max()).ToArray();
            int total = widths.Sum() + gap * (n - 1);
            if (total > width && n > 1)
                continue;
            width = Math.Max(width, total);
            lefts = widths.Select((_, i) => widths.Take(i).Sum() + gap * i).ToArray();
            return _extras.Chunk(n).ToArray();
        }
        lefts = Array.Empty<int>();
        return Array.Empty<Cell[]>();
    }

    private Size LayOutLine()
    {
        var all = _components.SelectMany(c => c.Texts).ToList();
        if (_fps)
            all.Add(LookColor.Fps);
        all.AddRange(_extras.Select(c => c.What));
        if (_message is not null)
            all.Add(StatusText);
        if (all.Count == 0)
            return new Size(1, 1);
        var row = BandOf(0, all);

        // Extra room goes between the values, and on both sides of the lines between the components.
        int parts = _components.Length + (_message is null ? 0 : 1);
        int between = _components.Sum(c => c.Cells.Count(v => v != c.Peak) - (c.Named ? 0 : 1)) + (_fps && _components.Length > 0 ? 1 : 0)
            + Math.Max(0, _extras.Length - (_fps || _components.Length > 0 ? 0 : 1));
        int Wider(int spacing) => Share(_extra.Width, between + 2 * (parts - 1), 2.5f, spacing);
        int wider = Wider(Spacing);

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
                _dividers.Add(new Rectangle(x + Gap(14) + wider, 0, 1, row.Height));
                x += Math.Max(Gap(28), 2 * Gap(14)) + 2 * wider;
            }
            int start = x;
            if (c.Named)
            {
                var room = FrameRoom(c.What);
                _labels.Add((c.Label, c.What, c.Color, x + room.Left, TopOf(c.What, row)));
                x += room.Left + RoomFor(c.What, c.Label) + room.Right;
            }
            int First(int gap) => x == start ? 0 : gap; // nothing before it
            int own = SpacingOf(c);
            Add(c.Temp, First(Gap(8, own) + Wider(own)));
            Add(c.Peak, First(Gap(6, own)));
            Add(c.Load, First(Gap(10, own) + Wider(own)));
            Add(c.Memory, First(Gap(10, own) + Wider(own)));
            Add(c.Free, First(Gap(10, own) + Wider(own)));
            PlaceRowGraphs(c.Texts, new Rectangle(start, 0, x - start, row.Height));
        }
        if (_fps)
            Add(FpsCell, x > 0 ? Gap(14) + wider : 0);
        Part? last = null;
        foreach (var extra in _extras)
        {
            int spacing = SpacingBetween(last, last = Look.PartOf(extra.What));
            Add(extra, x > 0 ? Gap(14, spacing) + Wider(spacing) : 0);
        }
        if (_message is not null)
        {
            if (x > 0)
            {
                _dividers.Add(new Rectangle(x + Gap(14) + wider, 0, 1, row.Height));
                x += Math.Max(Gap(28), 2 * Gap(14)) + 2 * wider;
            }
            var room = FrameRoom(StatusText);
            _status = new Point(x + room.Left, TopOf(StatusText, row));
            x += room.Left + WidthOf(StatusText, _message) + room.Right;
        }
        return new Size(x, row.Height);
    }

    /// <summary>One of a box's texts, with the room it needs. Neither a value nor a name: the status message.</summary>
    private sealed record Placed(LookColor What, Cell? Value, Component? Name, int Width)
    {
        /// <summary>The part of the PC it's about.</summary>
        public Part? Part { get; init; }
    }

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
                >= GridItem.GpuHotSpot => Array.Find(_extras, c => Extras.Of(c.What)!.Box == item),
                _ => null,
            };
            int Framed(LookColor what, int width) => FrameRoom(what) is var room ? room.Left + width + room.Right : width;
            if (cell is not null) // a top temperature has a look of its own, but belongs to its component
                return new Placed(cell.What, cell, null, Framed(cell.What, SlotFor(cell.What, Contents.LargeMemory)) + GraphRoom(cell.What)) { Part = Look.PartOf(cell.What == LookColor.TopTemp ? label : cell.What) };
            if (item is GridItem.GpuName or GridItem.RamName or GridItem.CpuName && component is { Named: true })
                return new Placed(component.What, null, component, Framed(component.What, WidthOf(component.What, component.Label))) { Part = Look.PartOf(component.What) };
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

        int edgeX = grid.Line + S(grid.Padding), edgeY = grid.Line + Math.Max(grid.Line > 0 ? 1 : 0, S(grid.Padding) / 2);
        int gap = grid.Loose ? Gap(grid.Gap) : grid.Gap > 0 ? S(grid.Gap) : -grid.Line; // without a gap, two boxes share a line
        int Before(List<Placed> items, int i) => i == 0 ? 0 : Gap(8, SpacingBetween(items[i - 1].Part, items[i].Part));
        int TextWidth(List<Placed> items) => items.Select((item, i) => Before(items, i) + item.Width).Sum();
        // What a whole row or box is about; null if that's more than one part, or something else.
        static Part? About(IEnumerable<Placed> items) => items.Select(i => i.Part).Distinct().ToList() is { Count: 1 } one ? one[0] : null;

        // Column widths: first for the boxes in just one column, then the wider ones get what they lack.
        var widths = columns.ToDictionary(c => c, _ => 2 * edgeX);
        // With only names in the first column, the values stay next to them.
        bool namesFirst = (grid.Loose || grid.Line == 0 && grid.Align == GridAlign.Left && _look[LookColor.GridFill] is null) && filled.Where(b => b.Column == columns[0] && b.Span == 1).All(b => b.Items.All(i => i.Name is not null));
        foreach (var b in filled.OrderBy(b => b.Span))
        {
            var mine = ColumnsOf(b.Column, b.Span);
            int lacking = TextWidth(b.Items) + 2 * edgeX - mine.Sum(c => widths[c]) - gap * (mine.Count - 1);
            if (namesFirst && lacking > 0 && mine.Count > 1)
            {
                widths[mine[^1]] += lacking;
                continue;
            }
            for (int i = 0; i < mine.Count && lacking > 0; i++)
            {
                int share = (int)Math.Ceiling(lacking / (double)(mine.Count - i));
                widths[mine[i]] += share;
                lacking -= share;
            }
        }
        if (grid.Even)
        {
            int widest = widths.Values.Max(), usual = (int)widths.Values.Average();
            foreach (int c in columns)
                widths[c] = Math.Max(widths[c], widest <= usual * 1.7 ? widest : usual); // a long name doesn't make them all that wide
        }
        // Extra room: boxes that can be seen fill all of it; texts that are only arranged are spread.
        bool StartsPart(int r) => grid.Loose && r > 0 && grid.Boxes(r - 1).All(b => b.Items.Count == 0);
        const float part = 2.5f; // the space between components, to that between rows
        int apart = grid.Loose ? RowGap(5) : 0, wider = 0, taller = 0;
        int Taller(int spacing) => Share(_extra.Height, rows.Skip(1).Sum(r => StartsPart(r) ? part : 1), 0.8f, spacing);
        if (grid.Loose)
        {
            wider = Share(_extra.Width, columns.Count - 1, 2.5f);
            taller = Taller(Spacing);
        }
        else
        {
            for (int i = 0; i < columns.Count; i++)
                widths[columns[i]] += _extra.Width * (i + 1) / columns.Count - _extra.Width * i / columns.Count;
        }
        var lefts = new Dictionary<int, int>();
        int x = 0;
        foreach (int c in columns)
        {
            lefts[c] = x;
            x += widths[c] + gap + wider;
        }
        int wide = x - gap - wider;
        // Texts that are only arranged: in a row about one component, that's how far its values are apart.
        var shifts = new Dictionary<(int Row, int Column), int>();
        if (grid.Loose)
        {
            wide = 0;
            foreach (var row in filled.GroupBy(b => b.Row))
            {
                int own = _look.SpacingOf(About(row.SelectMany(b => b.Items)));
                int further = Gap(grid.Gap, own) + Share(_extra.Width, columns.Count - 1, 2.5f, own) - gap - wider;
                foreach (var b in row)
                {
                    // By the column, also with nothing before it in this row: values below each other stay so.
                    var mine = ColumnsOf(b.Column, b.Span);
                    int shift = further * columns.IndexOf(mine[0]);
                    shifts[(b.Row, b.Column)] = shift;
                    wide = Math.Max(wide, lefts[mine[^1]] + widths[mine[^1]] + shift);
                }
            }
        }

        _valueFlags = grid.Align switch
        {
            GridAlign.Left => Left & ~TextFormatFlags.NoClipping,
            GridAlign.Center => Right & ~TextFormatFlags.Right | TextFormatFlags.HorizontalCenter,
            _ => Right,
        };
        // Tiles: rows without wide boxes belong together, and each column of them is one box.
        bool IsTiled(int i) => grid.Tiles && i >= 0 && i < rows.Count && filled.Where(b => b.Row == rows[i]).All(b => b.Span == 1);
        var tiles = new Dictionary<int, (Rectangle Area, List<LookColor> Values)>();
        void FinishTiles()
        {
            foreach (var (area, values) in tiles.Values)
            {
                if (_paintsBoxes)
                    _boxes.Add(area);
                PlaceRowGraphs(values, Rectangle.Inflate(area, -grid.Line, -grid.Line));
            }
            tiles.Clear();
        }
        int y = 0, done = 0, last = -1;
        var bottoms = new Dictionary<Part, int>(); // where each component's last row ends, side by side with the others'
        var tops = new Dictionary<Part, int>();
        foreach (int r in rows)
        {
            tops.Clear();
            if (done > 0)
            {
                // Rows about the same components as the one above: each as close to its own as chosen.
                var (over, here) = (filled.Where(b => b.Row == last).ToList(), filled.Where(b => b.Row == r).ToList());
                if (grid.Loose && !StartsPart(r) && here.All(b => About(b.Items) is Part its && over.Where(o => o.Column < b.Column + b.Span && b.Column < o.Column + o.Span).Select(o => About(o.Items)).ToList() is { Count: > 0 } above && above.All(a => a == its)))
                {
                    foreach (var its in here.Select(b => About(b.Items)!.Value).Distinct())
                        tops[its] = bottoms[its] + RowGap(grid.Gap, _look.SpacingOf(its)) + Taller(_look.SpacingOf(its));
                }
                bool sameTile = IsTiled(done - 1) && IsTiled(done);
                y += (grid.Loose ? RowGap(grid.Gap) : sameTile ? 0 : gap) + (StartsPart(r) ? apart + (int)(taller * part) : taller);
                if (!sameTile)
                    FinishTiles();
            }
            bool tiled = IsTiled(done);
            int end = S(grid.Padding) * 2 / 3 + grid.Line; // above a tile's first line and below its last
            int lead = !tiled ? edgeY : IsTiled(done - 1) ? S(2) : end, tail = !tiled ? edgeY : IsTiled(done + 1) ? S(2) : end;
            last = r;
            int more = grid.Loose ? 0 : _extra.Height * (done + 1) / rows.Count - _extra.Height * done / rows.Count;
            done++;
            var inRow = filled.Where(b => b.Row == r).SelectMany(b => b.Items).Select(i => i.What).ToList();
            int height = BandOf(0, inRow).Height + lead + tail + more, from = y, bottom = tops.Count == 0 ? y + height : 0;
            if (tops.Count == 0)
                bottoms.Clear();
            foreach (var b in boxes.Where(b => b.Row == r))
            {
                var mine = ColumnsOf(b.Column, b.Span);
                if (mine.Count == 0)
                    continue;
                int shift = shifts.GetValueOrDefault((b.Row, b.Column));
                if (About(b.Items) is Part about)
                {
                    y = tops.GetValueOrDefault(about, from);
                    bottoms[about] = y + height;
                    bottom = Math.Max(bottom, y + height);
                }
                var row = BandOf(y + lead + more / 2, inRow);
                var area = Rectangle.FromLTRB(lefts[mine[0]] + shift, y, lefts[mine[^1]] + widths[mine[^1]] + shift, y + height);
                if (tiled)
                {
                    var tile = tiles.GetValueOrDefault(mine[0], (area, new List<LookColor>()));
                    tile.Item2.AddRange(b.Items.Where(i => i.Value is not null).Select(i => i.What));
                    tiles[mine[0]] = (Rectangle.Union(tile.Item1, area), tile.Item2);
                }
                else if (_paintsBoxes)
                {
                    _boxes.Add(area);
                }
                // Behind the row: the box, or where there are none to see, all of it.
                if (!tiled)
                    PlaceRowGraphs(b.Items.Where(i => i.Value is not null).Select(i => i.What), grid.Loose ? new Rectangle(0, y, wide, height) : Rectangle.Inflate(area, -grid.Line, -grid.Line));
                int free = area.Width - 2 * edgeX - TextWidth(b.Items);
                int left = area.Left + edgeX + (grid.Align switch { GridAlign.Left => 0, GridAlign.Center => free / 2, _ => free });
                foreach (var (i, n) in b.Items.Select((item, n) => (item, n)))
                {
                    left += Before(b.Items, n);
                    int before = GraphRoomBefore(i.What), inside = left + FrameRoom(i.What).Left;
                    if (i.Value is not null)
                        Place(i.Value, inside + before, inside + before + SlotFor(i.What, Contents.LargeMemory), row);
                    else if (i.Name is not null)
                        _labels.Add((i.Name.Label, i.What, i.Name.Color, inside, TopOf(i.What, row)));
                    else
                        _status = new Point(inside, TopOf(i.What, row));
                    left += i.Width;
                }
            }
            // The next one is below all of this, also what's still ahead of it in a component without a value here.
            y = bottoms.Values.Append(bottom).Max();
        }
        FinishTiles();
        return new Size(wide, y);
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
            GraphPainter.Paint(g, place, _look.Graphs, _look.GraphStyleOf(what), history, what, colors.Against(behindWindow?.Behind(place)), mark?.TimeOf(what), behind, number: _look.Graphs.Names || _look.Graphs.Place is not (GraphPlace.Above or GraphPlace.Beside));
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
        void Draw(LookColor what, string text, int left, int right, int top, Color color, TextFormatFlags flags, bool framed = true)
        {
            var font = FaceOf(what).Font;
            if (font.Italic)
                flags |= TextFormatFlags.NoClipping; // the last letter leans out of its room
            var (width, outline) = what == LookColor.StatusWord ? _look.OutlineOfWord(Message, minimal) : _look.OutlineOf(what, minimal);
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
            if (!frame.IsOn || !framed)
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
                Draw(cell.What, d.Text, left, right, y, _look.ColorOf(cell.What, d.Tone, palette),
                    _valueFlags == Right && cell.What >= LookColor.GpuHotSpot ? Left : _valueFlags); // it starts with what it is
        }
        if (v.Status != Status.None && _message is not null && _status is Point at)
        {
            Draw(StatusText, _message, at.X, at.X + WidthOf(StatusText, _message), at.Y, StatusColor(StatusText, minimal, palette), Left);
            if (StatusLabelArea is Rectangle label)
            {
                Draw(LookColor.StatusWord, _look.StatusLabel.Text, at.X + label.Left, at.X + label.Right, at.Y + label.Top,
                    StatusColor(LookColor.StatusWord, minimal, palette), Left);
            }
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
