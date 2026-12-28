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
    public static readonly View Empty = new(M, B, M, M, M, M, B, M, M, B, M, M, B) { Drives = PerDrive<DriveDisplay>.Of(_ => DriveDisplay.Unknown) };

    /// <summary>100 GB of memory or more, on the graphics card or in the PC: its numbers need wider columns.</summary>
    public bool LargeMemory { get; init; }

    /// <summary>The graphics card's name; null until it's known.</summary>
    public string? GpuName { get; init; }

    /// <summary>How the whole PC is doing; None until it's known.</summary>
    public Status Status { get; init; }

    /// <summary>The values of "Extra nerdy monitoring".</summary>
    public ExtraDisplays Extra { get; init; }

    /// <summary>The drives' values.</summary>
    public PerDrive<DriveDisplay> Drives { get; init; }

    /// <summary>What the pictures of the hardware show.</summary>
    public Levels Levels { get; init; }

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
        Drives = PerDrive<DriveDisplay>.Of(i => DriveOf(r.Drives[i], i)),
        Levels = Levels.Of(r),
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

    private static DriveDisplay DriveOf(DriveReading r, int drive)
    {
        LookColor Of(LookColor first) => MiniMon.Drives.At(first, drive);
        var (used, free) = (M, M);
        if (r is { UsedMB: double u, TotalMB: double t, Full: float full })
        {
            var tone = Fullness((int)MathF.Round(full));
            used = new Display(ValueFormat.DriveSpace(u / 1024, t / 1024, full, FormatOf(Of(LookColor.Drive1Used))), tone);
            free = new Display(ValueFormat.DriveFree(Math.Max(0, t - u) / 1024, Math.Max(0, 100 - full), FormatOf(Of(LookColor.Drive1Free))), tone);
        }
        return new DriveDisplay(Temp(r.Temp, Of(LookColor.Drive1Temp)), Load(r.Load, Of(LookColor.Drive1Load)), used, free);
    }

    /// <summary>
    /// How a drive's fullness is colored: other than memory, one that's four fifths full is fine. It's yellow from
    /// where the rest is red, and red halfway from there to full: by default at 90%, as in Windows' own windows.
    /// </summary>
    public static Tone Fullness(int percent) => percent < HotAbove ? Tone.Cool : percent < FullFrom(HotAbove) ? Tone.Warm : Tone.Hot;
    public static int FullFrom(int hotAbove) => (hotAbove + 100) / 2;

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

/// <summary>A drive's values: its temperature, how busy it is, and what's on it.</summary>
internal readonly record struct DriveDisplay(Display Temp, Display Load, Display Used, Display Free)
{
    private static readonly Display M = new(View.Missing, Tone.Missing);
    public static readonly DriveDisplay Unknown = new(M, M, M, M);
}

/// <summary>Colors for one design: the window background, the parts' names, and each <see cref="Tone"/>.</summary>
internal sealed record Palette(
    Color Background, Color Gpu, Color Cpu, Color Ram, Color Drive, Color Board,
    Color Normal, Color Cool, Color Warm, Color Hot, Color Missing, Color Peak)
{
    /// <summary>Classic gray: the label colors come from the 16-color palette; values keep the thresholds.</summary>
    public static readonly Palette Classic = new(
        Background: Color.FromArgb(0xC0, 0xC0, 0xC0),
        Gpu: Color.FromArgb(0x00, 0x00, 0x80),   // navy
        Cpu: Color.FromArgb(0x80, 0x00, 0x80),   // purple
        Ram: Color.FromArgb(0x00, 0x6A, 0x6A),   // teal
        Drive: Color.FromArgb(0x70, 0x38, 0x00), // brown
        Board: Color.FromArgb(0x3A, 0x44, 0x50), // slate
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
        Drive: Color.FromArgb(0xDC, 0xB4, 0x90),
        Board: Color.FromArgb(0xB2, 0xBC, 0xCC),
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
/// What the parts are called: null is just "GPU", "RAM" or "CPU". A drive or a motherboard that's null
/// isn't there. Those are only in boxes (see <see cref="GridItem.Drive1Name"/>), so nothing else has room for them.
/// </summary>
internal readonly record struct PartNames(string? Gpu, string? Ram, string? Cpu)
{
    public PerDrive<string?> Drives { get; init; }
    public string? Board { get; init; }

    public static implicit operator PartNames((string? Gpu, string? Ram, string? Cpu) names) => new(names.Gpu, names.Ram, names.Cpu);
}

/// <summary>
/// What a readout has room for: the readings, peak ("top") temperatures beside the temperatures,
/// FPS, whether memory sizes can reach 100 GB (which only the one-line layout saves room on), and
/// the status message, if it's shown, and which it is.
/// </summary>
internal readonly record struct Contents(Reading Readings, bool Peaks, bool Fps, bool LargeMemory, string? StatusMessage, Status Status)
{
    public PartNames Names { get; init; }

    public GraphLayout Graphs { get; init; }

    /// <summary>The word that goes with the status message isn't here: it has a window of its own.</summary>
    public bool WordAway { get; init; }

    /// <summary>The status message is that word.</summary>
    public bool IsWord { get; init; }

    /// <summary>The formats of the values (see <see cref="Look.FormatsKey"/>).</summary>
    public string? Formats { get; init; }

    /// <summary>What's left out even so, a bit per <see cref="GridItem"/>: it's in another window (see <see cref="Modules"/>).</summary>
    public long Without { get; init; }

    public bool Has(GridItem item) => (Without >> (int)item & 1) == 0;

    /// <summary>The pictures of the hardware, for a frame setup that has them in its boxes.</summary>
    public PictureSet? Pictures { get; init; }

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

    /// <summary>How large it's drawn: how many pixels on the screen one at the standard size is.</summary>
    public float Scale => _scale;
    private readonly Look _look;
    private readonly FrameSetup? _grid;
    private readonly bool _paintsBoxes;
    private readonly bool _fps;
    private readonly string? _message;
    private readonly Dictionary<(string Font, bool Bold, bool Italic, int Size), Face> _faces = new();
    private readonly Component[] _components;
    private readonly Component[] _others; // the drives and the motherboard that are there: only boxes have them
    private readonly Cell[] _extras; // the values of "Extra nerdy monitoring" that are shown
    private readonly List<(string Text, LookColor What, Func<Palette, Color> Color, int X, int Y)> _labels = new();
    private readonly List<(Cell Cell, int Left, int Right, int Y)> _cells = new();
    private readonly List<Rectangle> _dividers = new(); // one line: between the components, 1 px wide
    private readonly List<Rectangle> _boxes = new(); // a frame setup's
    private readonly List<Rectangle> _rules = new(); // and the thin lines between those (see GridRules)
    private readonly List<(PicturePart Part, Rectangle Area)> _pictures = new();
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

    /// <summary>What was asked for.</summary>
    public Contents Contents { get; }

    private readonly Contents _shown; // what's there of it (see Sparing)
    private readonly float _leastText; // no text gets smaller than at this scale

    /// <summary>The fonts it was laid out with (see <see cref="Look.FontsKey"/>).</summary>
    public string FontsKey { get; }

    /// <summary>The size of all text it was laid out with (see <see cref="Look.TextSize"/>).</summary>
    public int TextSize { get; }

    /// <summary>The space between the texts it was laid out with (see <see cref="Look.Spacing"/>).</summary>
    public int Spacing { get; }

    /// <summary>The width of the dividers it was laid out with (see <see cref="DividerLook.Space"/>).</summary>
    public int DividerSpace { get; }

    /// <summary>Which dividers it was made for (see <see cref="Look.DividersKey"/>).</summary>
    public string DividersKey { get; }

    /// <summary>What was moved from its place, and how far (see <see cref="Look.MovesKey"/>).</summary>
    public string MovesKey { get; }

    /// <summary>How much further right and down everything is than it would be, to make room for what was moved left or up.</summary>
    public Point MadeRoom { get; private set; }
    private Point _madeRoom;

    /// <summary>The frame setup it was laid out with (see <see cref="FrameSetup.Key"/>).</summary>
    public string GridKey { get; }

    /// <summary>The room of each text in it, for checking that they don't overlap.</summary>
    internal IReadOnlyList<Rectangle> TextAreas => _labels.Select(l => new Rectangle(l.X, l.Y, WidthOf(l.What, l.Text), FaceOf(l.What).Font.Height))
        .Concat(_cells.Select(c => new Rectangle(c.Left, c.Y, c.Right - c.Left, FaceOf(c.Cell.What).Font.Height)))
        .Concat(_status is Point at && _message is not null ? new[] { new Rectangle(at, new Size(WidthOf(StatusText, _message), FaceOf(StatusText).Font.Height)) } : Array.Empty<Rectangle>())
        .Concat(_status is Point from && StatusLabelArea is Rectangle label ? new[] { new Rectangle(from + (Size)label.Location, label.Size) } : Array.Empty<Rectangle>()).ToList();

    /// <summary>The same, and the graphs that go with them, with what each is moved with.</summary>
    internal IReadOnlyList<(Part? Part, Rectangle Area)> PlacesByPart => _labels.Select(l => Look.MovedWith(l.What)).Concat(_cells.Select(c => Look.MovedWith(c.Cell.What)))
        .Concat(new Part?[] { Part.Status, Part.Status }).Zip(TextAreas)
        .Concat(_graphs.Where(_ => _shown.Graphs.Place is GraphPlace.Behind or GraphPlace.Beside or GraphPlace.Before or GraphPlace.Above or GraphPlace.Below).Select(g => (Look.MovedWith(g.What), g.Area))).ToList();

    /// <summary>Where the pictures of the hardware are.</summary>
    internal IReadOnlyList<(PicturePart Part, Rectangle Area)> PictureAreas => _pictures;

    /// <summary>Whether a point is at one of a component's texts, or at its picture.</summary>
    /// <param name="label">Its name.</param>
    public bool IsAt(Point p, LookColor label, PicturePart picture) => _labels.Select(l => l.What).Concat(_cells.Select(c => c.Cell.What)).Zip(TextAreas).Any(t => t.Second.Contains(p) && Modules.ComponentOf(t.First) == label)
        || _pictures.Any(i => i.Part == picture && i.Area.Contains(p));

    /// <summary>Whether there's nothing in it.</summary>
    public bool IsEmpty => _labels.Count == 0 && _cells.Count == 0 && _pictures.Count == 0 && _status is null;

    /// <param name="arrangement">Boxes to place the texts by, instead of the user's frame setup. They're only drawn if they're those of the user's (see <see cref="FrameSetup.Flow"/>).</param>
    /// <param name="useGrid">Whether the user's frame setup is used, where no arrangement is given: the MiniMon window's is, a module's not.</param>
    /// <param name="less">What it makes do with in a small window.</param>
    public Readout(float scale, bool oneLine, Contents contents, Look? look = null, FrameSetup? arrangement = null, bool useGrid = true, Sparing? less = null)
    {
        _scale = scale;
        _look = look ?? Plain;
        OneLine = oneLine;
        Contents = contents;
        _shown = contents = less?.Of(contents) ?? contents;
        _leastText = less?.LeastText ?? 0;
        FontsKey = _look.FontsKey;
        GridKey = _look.Grid.Key;
        TextSize = _look.TextSize;
        Spacing = _look.Spacing;
        DividerSpace = _look.Divider.Space;
        DividersKey = _look.DividersKey;
        MovesKey = _look.MovesKey;
        _grid = arrangement ?? (useGrid && _look.Grid.On ? _look.Grid : null);
        _paintsBoxes = arrangement is null or { Loose: false };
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
        _others = Enumerable.Range(0, Drives.Most).Select(i =>
        {
            Cell? Value(GridItem item, LookColor what, Func<DriveDisplay, Display> value) => contents.Has(Drives.At(item, i)) ? new Cell(Drives.At(what, i), v => value(v.Drives[i])) : null;
            GridItem name = Drives.At(GridItem.Drive1Name, i);
            return new Component(contents.Names.Drives[i] ?? "", Drives.At(LookColor.Drive1Label, i), p => p.Drive, contents.Has(name) && !_look.IsHiddenName(name),
                Value(GridItem.Drive1Temp, LookColor.Drive1Temp, d => d.Temp), null, Value(GridItem.Drive1Load, LookColor.Drive1Load, d => d.Load),
                Value(GridItem.Drive1Used, LookColor.Drive1Used, d => d.Used), Value(GridItem.Drive1Free, LookColor.Drive1Free, d => d.Free));
        }).Append(new(contents.Names.Board ?? "", LookColor.BoardLabel, p => p.Board, contents.Has(GridItem.BoardName) && !_look.IsHiddenName(GridItem.BoardName), null, null, null, null, null))
            .Where(c => c.Label.Length > 0).ToArray();
        _extras = Extras.All.Select((extra, i) => If(extra.Box, extra.Flag, extra.What, v => v.Extra[i])).OfType<Cell>().ToArray();

        Extent = Size = LayOut();
        MadeRoom = _madeRoom;
    }

    private Size LayOut()
    {
        _labels.Clear();
        _cells.Clear();
        _dividers.Clear();
        _boxes.Clear();
        _rules.Clear();
        _pictures.Clear();
        _graphs.Clear();
        _edgeGraphs.Clear();
        _status = null;
        _madeRoom = Point.Empty;
        // On one line the download and the upload are laid out as far apart as the user wants; elsewhere they're moved there.
        Size size = _grid is not null && LayOutGrid(_grid) is Size inGrid ? SetApart(inGrid) : OneLine || _components.Length == 0 ? LayOutLine() : SetApart(LayOutTable());
        return AddEdgeGraphs(MoveParts(size));
    }

    /// <summary>Where a value is, or null if it isn't shown.</summary>
    internal Rectangle? AreaOf(LookColor what) => _cells.FindIndex(c => c.Cell.What == what) is >= 0 and var i ? Rectangle.FromLTRB(_cells[i].Left, _cells[i].Y, _cells[i].Right, _cells[i].Y + FaceOf(what).Font.Height) : null;

    /// <summary>How much further apart than usual the download and the upload are, px (see <see cref="Look.NetworkApart"/>).</summary>
    private int Apart => (int)Math.Round(_look.NetworkApart * _scale);

    /// <summary>
    /// Moves the second of the download and the upload further from the first or closer to it: to the
    /// side if they're side by side, else down or up. What comes after it goes along, unless it's in
    /// boxes: those stay as they are. They can't change places.
    /// </summary>
    private Size SetApart(Size size)
    {
        int down = _cells.FindIndex(c => c.Cell.What == LookColor.NetDown), up = _cells.FindIndex(c => c.Cell.What == LookColor.NetUp);
        if (Apart == 0 || down < 0 || up < 0)
            return size;

        int Middle(int cell) => _cells[cell].Y + FaceOf(_cells[cell].Cell.What).Font.Height / 2;
        bool SameRow(int top, LookColor what, int cell) => Math.Abs(top + FaceOf(what).Font.Height / 2 - Middle(cell)) < LineHeight / 2;
        bool aside = SameRow(_cells[down].Y, LookColor.NetDown, up);
        var (first, second) = (aside ? _cells[down].Left <= _cells[up].Left : _cells[down].Y <= _cells[up].Y) ? (down, up) : (up, down);
        int by = Math.Max(Apart, aside ? _cells[first].Right - _cells[second].Right : _cells[first].Y - _cells[second].Y);
        var from = _cells[second];
        bool alone = _boxes.Count > 0 || _rules.Count > 0;
        bool Goes(LookColor what, int left, int top) => what == from.Cell.What || !alone && (aside ? left > from.Left && SameRow(top, what, second) : top > from.Y && !SameRow(top, what, second));

        // First what goes, then the moving: it's decided by where everything was.
        var cells = _cells.Select(c => Goes(c.Cell.What, c.Left, c.Y)).ToList();
        var labels = _labels.Select(l => Goes(l.What, l.X, l.Y)).ToList();
        var graphs = _graphs.Select(g => _shown.Graphs.Place == GraphPlace.Row ? !aside && !alone && g.Area.Top > from.Y : _cells.FindIndex(c => c.Cell.What == g.What) is >= 0 and var owner && cells[owner]).ToList();
        bool message = _status is Point s && Goes(StatusText, s.X, s.Y);
        int right = aside ? by : 0, lower = aside ? 0 : by, widest = size.Width, lowest = size.Height;
        for (int i = 0; i < cells.Count; i++)
        {
            if (!cells[i])
                continue;
            var cell = _cells[i] = _cells[i] with { Left = _cells[i].Left + right, Right = _cells[i].Right + right, Y = _cells[i].Y + lower };
            var room = FrameRoom(cell.Cell.What);
            widest = Math.Max(widest, cell.Right + room.Right);
            lowest = Math.Max(lowest, cell.Y + FaceOf(cell.Cell.What).Font.Height + room.Bottom);
        }
        for (int i = 0; i < labels.Count; i++)
        {
            if (!labels[i])
                continue;
            var label = _labels[i] = _labels[i] with { X = _labels[i].X + right, Y = _labels[i].Y + lower };
            widest = Math.Max(widest, label.X + WidthOf(label.What, label.Text) + FrameRoom(label.What).Right);
            lowest = Math.Max(lowest, label.Y + FaceOf(label.What).Font.Height + FrameRoom(label.What).Bottom);
        }
        for (int i = 0; i < graphs.Count; i++)
        {
            if (!graphs[i])
                continue;
            var area = _graphs[i].Area;
            area.Offset(right, lower);
            _graphs[i] = _graphs[i] with { Area = area };
            (widest, lowest) = (Math.Max(widest, area.Right), Math.Max(lowest, area.Bottom));
        }
        if (message)
        {
            var at = _status!.Value + new Size(right, lower);
            _status = at;
            widest = Math.Max(widest, at.X + WidthOf(StatusText, _message!) + FrameRoom(StatusText).Right);
            lowest = Math.Max(lowest, at.Y + FaceOf(StatusText).Font.Height + FrameRoom(StatusText).Bottom);
        }
        return new Size(widest, lowest);
    }

    /// <summary>Moves the names and the status message as far as the user wants them from their places (see <see cref="Look.MovedWith"/>), and makes the room they need there. Nothing else moves.</summary>
    private Size MoveParts(Size size)
    {
        // On its own there's nothing to move it from: in a window of its own it's dragged. The extra values' window is one, too.
        bool onlyMessage = _cells.Count == 0 && _labels.Count == 0, onlyExtras = _components.Length == 0 && _message is null && !_fps && !_labels.Any(l => Look.IsName(l.What));
        if (MovesKey.Length == 0 || onlyMessage || onlyExtras)
            return size;

        var area = new Rectangle(Point.Empty, size);
        Size By(Part? part) => part is Part its && _look.MoveOf(its) is var move ? new Size((int)Math.Round(move.X * _scale), (int)Math.Round(move.Y * _scale)) : Size.Empty;
        void Needs(LookColor what, int left, int right, int top)
        {
            var room = FrameRoom(what);
            area = Rectangle.Union(area, Rectangle.FromLTRB(left - room.Left, top - room.Top, right + room.Right, top + FaceOf(what).Font.Height + room.Bottom));
        }
        for (int i = 0; i < _labels.Count; i++)
        {
            var label = _labels[i];
            if (By(Look.MovedWith(label.What)) is var by && by.IsEmpty)
                continue;
            _labels[i] = label = label with { X = label.X + by.Width, Y = label.Y + by.Height };
            Needs(label.What, label.X, label.X + WidthOf(label.What, label.Text), label.Y);
        }
        for (int i = 0; i < _cells.Count; i++)
        {
            var cell = _cells[i];
            if (By(Look.MovedWith(cell.Cell.What)) is var by && by.IsEmpty)
                continue;
            _cells[i] = cell = cell with { Left = cell.Left + by.Width, Right = cell.Right + by.Width, Y = cell.Y + by.Height };
            Needs(cell.Cell.What, cell.Left, cell.Right, cell.Y);
        }
        // A graph that goes with its number goes along; those behind a whole row or box stay with that.
        for (int i = 0; i < _graphs.Count && _shown.Graphs.Place != GraphPlace.Row; i++)
        {
            if (By(Look.MovedWith(_graphs[i].What)) is var by && by.IsEmpty)
                continue;
            var graph = _graphs[i].Area;
            graph.Offset(by.Width, by.Height);
            _graphs[i] = _graphs[i] with { Area = graph };
            area = Rectangle.Union(area, graph);
        }
        if (_status is Point at && _message is not null && By(Part.Status) is { IsEmpty: false } moved)
        {
            _status = at += moved;
            Needs(StatusText, at.X, at.X + WidthOf(StatusText, _message), at.Y);
        }
        _madeRoom = new Point(-area.Left, -area.Top);
        if (!_madeRoom.IsEmpty)
            Shift(_madeRoom.X, _madeRoom.Y);
        return area.Size;
    }

    /// <summary>
    /// Spreads the texts over an area that has more room than they need: more space between the rows and
    /// the columns, up to a point, so they still belong together; a frame setup's boxes fill all of it.
    /// </summary>
    public void SpreadTo(Size area)
    {
        SpreadBy(new Size(Math.Max(0, area.Width - Size.Width), Math.Max(0, area.Height - Size.Height)));
    }

    /// <summary>How much more room than it needs it was spread over.</summary>
    public Size Extra => _extra;

    public void SpreadBy(Size extra)
    {
        if (extra == _extra)
            return;
        _extra = extra;
        Extent = LayOut();
        MadeRoom = _madeRoom;
    }

    /// <summary>How tall a line of text is, for how far apart texts may be.</summary>
    private int LineHeight => FaceOf(LookColor.GpuTemp).Font.Height;

    /// <summary>The share of extra room each of some gaps gets, at most so many lines of text.</summary>
    private int Share(int extra, float gaps, float mostLines) => gaps <= 0 ? 0 : (int)Math.Min(extra / gaps, mostLines * LineHeight * Spacing / 100);

    private int S(int px) => (int)Math.Round(px * _scale);

    /// <summary>The space between two texts side by side, as close as chosen; they never touch.</summary>
    private int Gap(int px) => Math.Max(S(2), (int)Math.Round(S(px) * Spacing / 100f));

    /// <summary>The same between two rows, which may touch: a line of text has some air of its own.</summary>
    private int RowGap(int px) => (int)Math.Round(S(px) * Spacing / 100f);

    // ---- fonts -----------------------------------------------------------------------------

    private Face FaceOf(LookColor what)
    {
        var key = what == LookColor.StatusWord ? _look.FontOfWord(Message) : _look.FontOf(what);
        if (_faces.TryGetValue(key, out var face))
            return face;
        // 12px bold Tahoma, the standard, reads well on the gray.
        float px = 12f * _scale * key.Size / 100;
        if (_leastText > _scale)
            px = Math.Max(px, 12f * _leastText * Math.Min(key.Size, _look.TextSize) / 100);
        var font = MakeFont(new TextStyle(key.Font, key.Bold), key.Italic, px);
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
        return _shown.Graphs is { Place: GraphPlace.Above or GraphPlace.Below } graphs && graphs.Has(what) ? Math.Max(room, S(graphs.Width)) : room;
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
        if (!all.Any(_shown.Graphs.Has))
            return new Band(top, 0, height, 0, ascent);
        int tall = _shown.Graphs.Height, extra = Math.Max(0, S(tall) - height);
        return _shown.Graphs.Place switch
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
            if (!label.On || _message is null || _shown.WordAway || _shown.IsWord)
                return null;
            int width = WidthOf(LookColor.StatusWord, label.Text);
            var (face, its, frame) = (FaceOf(LookColor.StatusWord), FaceOf(StatusText), _look.FrameOf(StatusText));
            int between = S(5) + FrameRoom(LookColor.StatusWord).Right + (frame.IsOn ? Math.Max(0, FrameOutside(frame).Left) : 0);
            return new Rectangle(S(label.X) - width - between, S(label.Y) + its.Ascent - face.Ascent, width, face.Font.Height);
        }
    }

    // ---- layout ----------------------------------------------------------------------------

    private LookColor StatusText => _shown.IsWord ? LookColor.StatusWord : Message;

    /// <summary>Which status message it is now, also where only the word that goes with it is shown.</summary>
    private LookColor Message => LookColor.StatusOptimal + Math.Max(0, _shown.Status - Status.Optimal);

    private Color StatusColor(LookColor what, bool minimal, Palette palette) =>
        (what == LookColor.StatusWord ? _look[what] : null) ?? _look.InEffect(Message, minimal) ?? palette.Normal;

    /// <summary>The room a value needs for a graph beside it.</summary>
    private int GraphRoom(LookColor what) =>
        _shown.Graphs is { Place: GraphPlace.Beside or GraphPlace.Before } graphs && graphs.Has(what) ? S(6) + S(graphs.Width) : 0;

    /// <summary>The part of that before the value.</summary>
    private int GraphRoomBefore(LookColor what) => _shown.Graphs.Place == GraphPlace.Before ? GraphRoom(what) : 0;

    /// <summary>Places a value, and its graph if it has one.</summary>
    private void Place(Cell cell, int left, int right, Band row)
    {
        int top = TopOf(cell.What, row);
        _cells.Add((cell, left, right, top));
        if (!_shown.Graphs.Has(cell.What))
            return;
        int width = S(_shown.Graphs.Width), height = _shown.Graphs.Height > 0 ? S(_shown.Graphs.Height) : row.Text - 2;
        switch (_shown.Graphs.Place)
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
        if (_shown.Graphs.Place == GraphPlace.Row)
            _graphs.AddRange(values.Where(_shown.Graphs.Has).Select(what => (what, area)));
    }

    /// <summary>Graphs along an edge: they get room of their own there.</summary>
    private Size AddEdgeGraphs(Size size)
    {
        int count = _edgeGraphs.Count, gap = S(4);
        if (count == 0)
            return size;
        var place = _shown.Graphs.Place;
        int width = S(_shown.Graphs.Width), height = S(_shown.Graphs.Height);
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
        foreach (var rectangles in new[] { _dividers, _boxes, _rules })
        {
            for (int i = 0; i < rectangles.Count; i++)
                rectangles[i] = new Rectangle(rectangles[i].X + x, rectangles[i].Y + y, rectangles[i].Width, rectangles[i].Height);
        }
        for (int i = 0; i < _pictures.Count; i++)
            _pictures[i] = _pictures[i] with { Area = new Rectangle(_pictures[i].Area.Location + new Size(x, y), _pictures[i].Area.Size) };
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

        int gap = Gap(14) + Share(_extra.Width, gaps, 3);
        var columns = new (Func<Component, Cell?> Value, (int Left, int Right)? Place)[]
        {
            (c => c.Temp, Column(c => c.Temp, gap)),
            (c => c.Peak, Column(c => c.Peak, Gap(6))), // the peak belongs to the temperature: a small gap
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
            if (spare is (int l, int r) && r - l >= room && fpsFrame == default && GraphRoom(LookColor.Fps) == 0)
            {
                fps = (l, r);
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
            foreach (var (value, place) in columns)
            {
                if (place is (int left, int right) && value(c) is { } shown)
                    Place(shown, left, right, row);
            }
            if (i == fpsRow)
                Place(FpsCell, fps.Left, fps.Right, row);
            y += row.Height + RowGap(5) + taller;
        }
        // The extra values have no rows of their own: they go below, side by side as far as there's room.
        foreach (var some in ExtraColumns(ref x, gap, out var lefts))
        {
            var row = BandOf(y, some.Select(c => c.What));
            for (int i = 0; i < some.Length; i++)
            {
                int left = lefts[i] + FrameRoom(some[i].What).Left + GraphRoomBefore(some[i].What);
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
        // A top temperature stays close to the temperature it belongs to.
        int wider = Share(_extra.Width, OnLine().Skip(1).Sum(t => t.Divided ? 2 : t.IsPeak ? 0 : 1), 2.5f);

        int x = 0;
        // A divider wider than a hairline has a little air on both sides, however close the rest is.
        void Divide()
        {
            int between = Math.Max(Gap(28), 2 * Gap(14)) + 2 * wider, wide = DividerSpace > 1 ? Math.Max(1, S(DividerSpace)) : 1, before = Gap(14) + wider;
            if (wide > 1)
            {
                between = Math.Max(between, wide + 2 * Gap(5));
                before = (between - wide + 1) / 2;
            }
            _dividers.Add(new Rectangle(x + before, 0, wide, row.Height));
            x += between;
        }
        void Add(Cell? cell, int gap)
        {
            if (cell is null)
                return;
            var room = FrameRoom(cell.What);
            int left = x + gap + GraphRoomBefore(cell.What) + room.Left;
            x = left + SlotFor(cell.What, _shown.LargeMemory);
            Place(cell, left, x, row);
            x += room.Right + GraphRoom(cell.What) - GraphRoomBefore(cell.What);
        }

        // Before a text: the divider if there is one, else the gap; nothing before the first.
        int Before(LookColor what, bool standard, int gap)
        {
            if (x == 0)
                return 0;
            if (!IsDivided(what, standard))
                return gap;
            Divide();
            return 0;
        }

        foreach (var c in _components)
        {
            int gapBefore = Before(c.What, true, Gap(14) + wider); // moves x itself for a divider
            x += gapBefore;
            int start = x;
            if (c.Named)
            {
                var room = FrameRoom(c.What);
                _labels.Add((c.Label, c.What, c.Color, x + room.Left, TopOf(c.What, row)));
                x += room.Left + RoomFor(c.What, c.Label) + room.Right;
            }
            void Value(Cell? cell, int gap)
            {
                if (cell is not null)
                    Add(cell, x == start ? 0 : Before(cell.What, false, gap));
            }
            Value(c.Temp, Gap(8) + wider);
            Value(c.Peak, Gap(6));
            Value(c.Load, Gap(10) + wider);
            Value(c.Memory, Gap(10) + wider);
            Value(c.Free, Gap(10) + wider);
            PlaceRowGraphs(c.Texts, new Rectangle(start, 0, x - start, row.Height));
        }
        if (_fps)
            Add(FpsCell, Before(LookColor.Fps, false, Gap(14) + wider));
        for (int i = 0; i < _extras.Length; i++)
        {
            var what = _extras[i].What;
            bool divided = IsDivided(what, StartsGroup(i));
            int gap = Gap(14) + wider, apart = 0;
            if (what == LookColor.NetUp && i > 0 && _extras[i - 1].What == LookColor.NetDown)
                apart = Math.Max(Apart, -(divided ? 0 : gap) - SlotFor(what, _shown.LargeMemory)); // they can't change places
            if (divided)
                x += apart / 2; // a divider stays in the middle
            int before = Before(what, StartsGroup(i), gap);
            Add(_extras[i], before + (divided ? apart - apart / 2 : apart));
        }
        if (_message is not null)
        {
            int gapBefore = Before(StatusText, true, Gap(14) + wider);
            x += gapBefore;
            var room = FrameRoom(StatusText);
            _status = new Point(x + room.Left, TopOf(StatusText, row));
            x += room.Left + WidthOf(StatusText, _message) + room.Right;
        }
        return new Size(x, row.Height);
    }

    private bool IsDivided(LookColor what, bool standard) => _look.DividerBefore(what) ?? standard;

    /// <summary>
    /// The texts in the order they have on one line, and which have a divider before them; the first never does. A
    /// component's first text goes by the component's name, shown or not.
    /// </summary>
    public IEnumerable<(LookColor What, bool Divided, bool IsPeak)> OnLine()
    {
        foreach (var c in _components)
        {
            yield return (c.What, IsDivided(c.What, true), false);
            foreach (var cell in new[] { c.Temp, c.Peak, c.Load, c.Memory, c.Free }.OfType<Cell>().Skip(c.Named ? 0 : 1))
                yield return (cell.What, IsDivided(cell.What, false), cell == c.Peak);
        }
        if (_fps)
            yield return (LookColor.Fps, IsDivided(LookColor.Fps, false), false);
        for (int i = 0; i < _extras.Length; i++)
            yield return (_extras[i].What, IsDivided(_extras[i].What, StartsGroup(i)), false);
        if (_message is not null)
            yield return (LookColor.StatusOptimal, IsDivided(StatusText, true), false);
    }

    /// <summary>Whether an extra value, on one line, is about something else than what's before it. 1% low and frame time go with the FPS.</summary>
    private bool StartsGroup(int extra)
    {
        var part = Look.PartOf(_extras[extra].What);
        return extra > 0 ? part != Look.PartOf(_extras[extra - 1].What) : _components.Length > 0 && !_fps || _fps && part is not null;
    }

    /// <summary>One of a box's texts, with the room it needs. Neither a value nor a name: the status message, or a picture.</summary>
    private sealed record Placed(LookColor What, Cell? Value, Component? Name, int Width)
    {
        public (PicturePart Part, Size Size)? Picture { get; init; }
    }

    /// <summary>A frame setup: the texts in boxes. Null if nothing that's shown is in any of them.</summary>
    private Size? LayOutGrid(FrameSetup grid)
    {
        Placed? Find(GridItem item)
        {
            var label = item switch
            {
                <= GridItem.GpuFree or GridItem.GpuPicture => LookColor.GpuLabel,
                <= GridItem.RamFree or GridItem.RamPicture => LookColor.RamLabel,
                GridItem.BoardName or GridItem.BoardPicture => LookColor.BoardLabel,
                _ when Drives.Has(item) => Drives.At(LookColor.Drive1Label, Drives.Of(item)),
                _ => LookColor.CpuLabel,
            };
            var component = Array.Find(_components, c => c.What == label) ?? Array.Find(_others, c => c.What == label);
            if (PictureSet.PartOf(item) is PicturePart part)
            {
                // It goes with its values: without any, it would show nothing.
                var its = component is null || !_shown.Has(item) || _shown.Pictures is not { } pictures ? Size.Empty : pictures.RoomFor(part, PictureScale);
                return its.IsEmpty ? null : new Placed(default, null, null, its.Width) { Picture = (part, its) };
            }
            var cell = Drives.Kind(item) switch
            {
                GridItem.GpuTemp or GridItem.RamTemp or GridItem.CpuTemp or GridItem.Drive1Temp => component?.Temp,
                GridItem.GpuTop or GridItem.RamTop or GridItem.CpuTop => component?.Peak,
                GridItem.GpuLoad or GridItem.CpuLoad or GridItem.Drive1Load => component?.Load,
                GridItem.GpuMemory or GridItem.RamMemory or GridItem.Drive1Used => component?.Memory,
                GridItem.GpuFree or GridItem.RamFree or GridItem.Drive1Free => component?.Free,
                GridItem.Fps when _fps => FpsCell,
                _ when Extras.Has(item) => Array.Find(_extras, c => Extras.Of(c.What)!.Box == item),
                _ => null,
            };
            int Framed(LookColor what, int width) => FrameRoom(what) is var room ? room.Left + width + room.Right : width;
            if (cell is not null)
                return new Placed(cell.What, cell, null, Framed(cell.What, SlotFor(cell.What, _shown.LargeMemory)) + GraphRoom(cell.What));
            if (Look.NameIn(item) is not null && component is { Named: true })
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
        // With pictures the rows may be divided differently, three parts above two: then each of the columns counts.
        bool pictured = filled.Any(b => b.Items.Any(i => i.Picture is not null));
        if (pictured && grid.Even)
            needed.UnionWith(filled.Where(b => b.Items.Any(i => i.Picture is not null || i.Name is not null)).SelectMany(b => Enumerable.Range(b.Column, b.Span)));
        var columns = needed.Order().ToList();
        List<int> ColumnsOf(int column, int span) => columns.Where(c => c >= column && c < column + span).ToList();

        int edgeX = grid.Line + S(grid.Padding), edgeY = grid.Line + Math.Max(grid.Line > 0 ? 1 : 0, S(grid.Padding) / 2), spacing = Gap(8);
        int gap = grid.Loose ? Gap(grid.Gap) : grid.Gap > 0 ? S(grid.Gap) : -grid.Line; // without a gap, two boxes share a line
        int TextWidth(List<Placed> items) => items.Sum(i => i.Width) + spacing * Math.Max(0, items.Count - 1);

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
        if (grid.Loose)
        {
            wider = Share(_extra.Width, columns.Count - 1, 2.5f);
            taller = Share(_extra.Height, rows.Skip(1).Sum(r => StartsPart(r) ? part : 1), 0.8f);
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
        // A picture with nothing below it, where the parts beside it have their values: it's in the middle of the room it has.
        var ends = new Dictionary<int, int>(); // where each row ends
        var alone = new List<(int Picture, int From, int Last)>();
        int LastBelow(int from, List<int> mine)
        {
            int last = from;
            foreach (int r in rows.Where(r => r > from))
            {
                var below = filled.Where(b => b.Row == r && ColumnsOf(b.Column, b.Span).Intersect(mine).Any()).ToList();
                if (below.Exists(b => ColumnsOf(b.Column, b.Span).Count <= mine.Count && !b.Items.Exists(i => i.Picture is not null)))
                    return from; // that's its own
                if (below.Count > 0)
                    break;
                last = r;
            }
            return last;
        }
        int y = 0, done = 0, hair = Math.Max(1, (int)_scale);
        var open = new int?[Math.Max(0, columns.Count - 1)]; // the rule after each column, if it goes on in the next row
        foreach (int r in rows)
        {
            int above = y;
            if (done > 0)
            {
                bool sameTile = IsTiled(done - 1) && IsTiled(done);
                y += (grid.Loose ? RowGap(grid.Gap) : sameTile ? 0 : gap) + (StartsPart(r) ? apart + (int)(taller * part) : taller);
                if (!grid.Loose && !sameTile && filled.Any(b => b.Row == r && b.Items.Any(i => i.Picture is not null)) && !filled.Any(b => b.Row == r && b.Items.Any(i => i.Picture is null)))
                    y += Gap(8); // a line of pictures begins, and what's above it belongs to others
                if (!sameTile)
                    FinishTiles();
            }
            bool tiled = IsTiled(done);
            int end = S(grid.Padding) * 2 / 3 + grid.Line; // above a tile's first line and below its last
            int lead = !tiled ? edgeY : IsTiled(done - 1) ? S(2) : end, tail = !tiled ? edgeY : IsTiled(done + 1) ? S(2) : end;
            int more = grid.Loose ? 0 : _extra.Height * (done + 1) / rows.Count - _extra.Height * done / rows.Count;
            done++;
            var inRow = filled.Where(b => b.Row == r).SelectMany(b => b.Items).ToList();
            var texts = inRow.Where(i => i.Picture is null).Select(i => i.What).ToList();
            // A picture may be higher than the texts beside it: then those are in the middle. On their own, pictures all stand on the same line.
            int high = BandOf(0, texts).Height, tall = Math.Max(high, inRow.Max(i => i.Picture?.Size.Height ?? 0));
            int height = tall + lead + tail + more;
            var row = BandOf(y + lead + more / 2 + (tall - high) / 2, texts);
            // A box below all the columns. With pictures a part may be alone in its row: that's no such box.
            bool under = done > 1 && filled.Count(b => b.Row == r) == 1 && open.Any(o => o is not null)
                && (!pictured || filled.Any(b => b.Row == r && b.Column <= columns[0] && b.Column + b.Span > columns[^1]));
            if (done > 1 && (grid.Rules == GridRules.Rows || grid.Rules == GridRules.Columns && under))
                _rules.Add(new Rectangle(edgeX, (above + y - hair + 1) / 2, wide - 2 * edgeX, hair));
            for (int c = 0; c < open.Length; c++)
            {
                bool parted = grid.Rules == GridRules.Columns && !(pictured ? boxes : filled).Any(b => b.Row == r && b.Column <= columns[c] && b.Column + b.Span > columns[c + 1]) && !under;
                if (parted && open[c] is int rule)
                    _rules[rule] = Rectangle.FromLTRB(_rules[rule].Left, _rules[rule].Top, _rules[rule].Right, y + height - tail);
                else if (parted)
                    _rules.Add(new Rectangle(lefts[columns[c + 1]] - (gap + hair) / 2, y + lead, hair, height - lead - tail));
                open[c] = !parted ? null : open[c] ?? _rules.Count - 1;
            }
            foreach (var b in boxes.Where(b => b.Row == r))
            {
                var mine = ColumnsOf(b.Column, b.Span);
                if (mine.Count == 0)
                    continue;
                var area = Rectangle.FromLTRB(lefts[mine[0]], y, lefts[mine[^1]] + widths[mine[^1]], y + height);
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
                if (b.Items is [{ Picture: not null }] && LastBelow(r, mine) is var last && last > r)
                    alone.Add((_pictures.Count, y + lead + more / 2, last));
                foreach (var i in b.Items)
                {
                    int before = GraphRoomBefore(i.What), inside = left + FrameRoom(i.What).Left;
                    if (i.Picture is var (its, size))
                        _pictures.Add((its, new Rectangle(new Point(left, y + lead + more / 2 + (tall - size.Height) / (high > 0 ? 2 : 1)), size)));
                    else if (i.Value is not null)
                        Place(i.Value, inside + before, inside + before + SlotFor(i.What, _shown.LargeMemory), row);
                    else if (i.Name is not null)
                        _labels.Add((i.Name.Label, i.What, i.Name.Color, inside, TopOf(i.What, row)));
                    else
                        _status = new Point(inside, TopOf(i.What, row));
                    left += i.Width + spacing;
                }
            }
            y += height;
            ends[r] = y - tail;
        }
        foreach (var (picture, from, last) in alone)
        {
            var (its, area) = _pictures[picture];
            _pictures[picture] = (its, area with { Y = Math.Max(area.Y, from + (ends[last] - from - area.Height) / 2) });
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

    /// <summary>The pictures get larger with the text.</summary>
    private float PictureScale => _scale * _look.TextSize / 100;

    /// <summary>The pictures of the hardware, each with where it is. Not a live motherboard.</summary>
    public IEnumerable<PictureNow> Pictured(Point origin, View v, Palette palette)
    {
        if (_shown.Pictures is not { } pictures)
            yield break;
        foreach (var (part, area) in _pictures)
        {
            if (part == PicturePart.Board && pictures.IsLive)
                continue;
            var its = new Rectangle(area.Location + (Size)origin, area.Size);
            its.Inflate(-pictures.AroundOf(part, PictureScale), -pictures.AroundOf(part, PictureScale));
            yield return new PictureNow(part, its, pictures[part], _look.PictureOf(part), v.Levels.Of(part, pictures[part].IsModel), PictureScale, _look.WarmFrom, _look.HotAbove, palette) { Busy = v.Levels.Busy(part) };
        }
    }

    /// <summary>Draws the pictures of the hardware, in the colors of what they show.</summary>
    /// <param name="moving">Those that something else draws.</param>
    public void PaintPictures(Graphics g, Point origin, View v, Palette palette, IPicturePainter painter, Func<PictureNow, bool>? moving = null)
    {
        if (_pictures.Count == 0)
            return;
        var all = Pictured(origin, v, palette).Where(p => moving?.Invoke(p) != true).ToList();
        foreach (var picture in all.Where(p => !p.Shown.IsModel)) // first what shines on the others
            painter.PaintAround(g, picture);
        foreach (var picture in all)
        {
            if (picture.Shown.IsModel)
                painter.PaintModel(g, picture);
            else
                painter.Paint(g, picture.Area, picture.Shown, picture.Look, picture.Level, picture.WarmFrom, picture.HotAbove, palette);
        }
    }

    /// <summary>Draws the graphs, which go below the readings.</summary>
    public void PaintGraphs(Graphics g, Point origin, GraphHistory history, Palette palette, bool minimal, GraphMark? mark, Backdrop? behindWindow = null)
    {
        var colors = _look.GraphColors(palette, minimal);
        bool behind = _shown.Graphs.Place is GraphPlace.Behind or GraphPlace.Row;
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
        bool wide = _shown.Graphs.Place is GraphPlace.Beside or GraphPlace.Before or GraphPlace.Above or GraphPlace.Below or GraphPlace.LeftSide or GraphPlace.RightSide;
        bool tall = _shown.Graphs.Place is GraphPlace.Beside or GraphPlace.Before or GraphPlace.Above or GraphPlace.Below or GraphPlace.Top or GraphPlace.Bottom;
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
    /// <param name="room">What the dividers' height goes by; without it they're as tall as the texts.</param>
    public void Paint(Graphics g, Point origin, View v, Palette palette, double background = 1, bool seeThrough = false, Backdrop? behind = null, DividerRoom? room = null)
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
            var divider = _look.Divider;
            bool own = _look[LookColor.Divider] is not null;
            var color = _look[LookColor.Divider] ?? DividerLook.About(divider.Style).Color ?? palette.Peak;
            if (behind is not null && divider.Style == DividerStyle.Line)
                color = Backdrop.Readable(color, behind.Average);
            var state = g.Save();
            if (room is DividerRoom within)
                g.SetClip(within.Limit, System.Drawing.Drawing2D.CombineMode.Intersect);
            for (int i = 0; i < _dividers.Count; i++)
            {
                var line = _dividers[i];
                line.Offset(origin);
                DividerPainter.Paint(g, room is DividerRoom its ? divider.Place(line, its) : line, divider.Style, color, own, i);
            }
            g.Restore(state);
        }
        if (_rules.Count > 0)
        {
            var color = _look[LookColor.Divider] ?? Color.FromArgb(0x60, palette.Peak);
            using var rule = new SolidBrush(behind is null ? color : Backdrop.Readable(color, behind.Average));
            foreach (var area in _rules)
                g.FillRectangle(rule, area with { X = area.X + origin.X, Y = area.Y + origin.Y });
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
