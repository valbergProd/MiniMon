using System.Globalization;

namespace MiniMon;

/// <summary>Everything that can be given a color of its own in Settings → Appearance.</summary>
internal enum LookColor
{
    GpuLabel, GpuTemp, GpuLoad, GpuMemory, GpuFree,
    RamLabel, RamTemp, RamMemory, RamFree,
    CpuLabel, CpuTemp, CpuLoad,
    TopTemp, Fps,
    Low, Medium, High,
    Background, Outline, Border, Arrow, Gear,
    StatusOptimal, StatusMedium, StatusHeavy, StatusWarning,
    GridLine, GridFill, GraphCool, GraphHot, Divider,
    StatusWord,
    // the drives, with the same texts for each (see Drives), and the motherboard
    Drive1Label, Drive1Temp, Drive1Load, Drive1Used, Drive1Free,
    Drive2Label, Drive2Temp, Drive2Load, Drive2Used, Drive2Free,
    Drive3Label, Drive3Temp, Drive3Load, Drive3Used, Drive3Free,
    Drive4Label, Drive4Temp, Drive4Load, Drive4Used, Drive4Free,
    BoardLabel,
    GpuHotSpot, GpuMemTemp, GpuPower, GpuClock, GpuMemClock, GpuFan, CpuPower, CpuClock, SsdTemp, NetDown, NetUp, LowFps, FrameTime,
}

/// <summary>A word that goes with the status message, whichever it is; it looks as the message does, but for what <see cref="LookColor.StatusWord"/> has of its own.</summary>
/// <param name="X">How far it's moved to the right from just before the message, px; below 0 is to the left.</param>
/// <param name="Y">The same downward.</param>
internal readonly record struct StatusLabel(bool On, string Text, int X, int Y)
{
    /// <summary>It stays beside the message, instead of in a window of its own; in an overlay it always does.</summary>
    public bool Beside { get; init; }

    public const string Standard = "Status:";
    public const int MaxLength = 30, MaxMove = 300;
    public static readonly StatusLabel Default = new(false, Standard, 0, 0);
}

/// <summary>The parts of the PC that are watched, whose texts can be changed together.</summary>
internal enum Part { Gpu, Ram, Cpu, Ssd, Network, Status, Drive1, Drive2, Drive3, Drive4, Board }

/// <summary>
/// How one text differs from the rest; null (or size 100) is like the rest. Size is in percent of
/// the size that fits the window.
/// </summary>
internal readonly record struct TextLook(string? Font, bool? Bold, int Size, int? OutlineWidth, Color? OutlineColor, bool? Italic = null)
{
    public static readonly TextLook Default = new(null, null, 100, null, null);
    public const int MinSize = 50, MaxSize = 200;
}

/// <summary>
/// What's shown as the GPU's, RAM's or CPU's name, or another part's: just that, the name of the hardware itself (in
/// full or short), or the user's own words for it.
/// </summary>
internal readonly record struct NameLook(bool Hardware, bool Short, string Own)
{
    /// <summary>It isn't shown at all, only the values.</summary>
    public bool Hidden { get; init; }

    public static readonly NameLook Default = new(false, false, "");
    public const int MaxLength = 40;

    public string Save() => $"{(Hidden ? "Hidden," : "")}{Hardware}|{Short}|{Own}";

    public static NameLook? Parse(string value) => value.Split('|', 3) is [var first, var brief, var own]
        ? new NameLook(first is "True" or "Hidden,True", brief == "True", Look.Cut(own, MaxLength)) { Hidden = first.StartsWith("Hidden", StringComparison.Ordinal) } : null;
}

/// <summary>
/// A frame around one text: its thickness, px (0 is none), color (null is the window frame's), rounded
/// corners, and how much larger than the text it is on each side, px (below 0 is smaller).
/// </summary>
internal readonly record struct TextFrame(int Width, Color? Color, bool Rounded, Edges Edges)
{
    public bool IsOn => Width > 0;

    public string Save() => $"{Width}|{(Color is Color c ? Look.ToHex(c) : "")}|{Rounded}|{Edges.Save()}";

    public static TextFrame? Parse(string value) =>
        value.Split('|', 4) is [var width, var color, var rounded, var edges] && int.TryParse(width, out int w) && bool.TryParse(rounded, out bool r) // the edges have | in them too
            ? new TextFrame(Math.Clamp(w, 0, Look.MaxBorder), Look.ParseColor(color), r, Edges.Parse(edges))
            : null;
}

/// <summary>What the process list's arrow looks like.</summary>
internal enum ArrowType
{
    Triangle, Hollow, Chevron, DoubleChevron, Tab, Line, Dots, Dot,
    Arrow, TripleChevron, Rounded, Arc, Wave, Bracket, TwoLines, Diamond, Star, Heart, PlusMinus, Lightning, CatEars,
}

/// <summary>The process list's arrow: its type, and its size in px at 100% scaling.</summary>
internal readonly record struct ArrowShape(ArrowType Type, int Width, int Height)
{
    public static readonly ArrowShape Default = new(ArrowType.Triangle, 64, 5);
    public const int MinWidth = 10, MaxWidth = 160, MinHeight = 3, MaxHeight = 20;
}

/// <summary>The readout's font.</summary>
internal readonly record struct TextStyle(string Font, bool Bold)
{
    /// <summary>Tahoma is the Windows 98/2000 UI font; 12px bold reads well on the gray.</summary>
    public static readonly TextStyle Default = new("Tahoma", Bold: true);
}

/// <summary>
/// The user's own appearance: colors, font, outline and so on, on top of the Minimal or Classic
/// design. Whatever isn't set keeps the design's look. Stored in settings.ini as "Color.…=#RRGGBB"
/// and "Look.…" lines.
/// </summary>
internal sealed class Look
{
    public const int MaxOutline = 12, MaxBorder = 50;
    public const int DefaultWarmFrom = 50, DefaultHotAbove = 80;

    private readonly Dictionary<LookColor, Color> _colors = new();
    private readonly Dictionary<LookColor, TextLook> _texts = new();
    private readonly Dictionary<Part, TextLook> _parts = new();
    private readonly Dictionary<LookColor, NameLook> _names = new();
    private readonly Dictionary<LookColor, NameLook> _namesBefore = new(); // see TakeNames

    // Parts of MiniMon in windows of their own, and where those are or were last.
    private readonly HashSet<ModuleId> _released = new();
    private readonly Dictionary<ModuleId, ModulePlace> _places = new();

    // Graphs in another style than the rest.
    private readonly Dictionary<LookColor, GraphStyle> _graphStyles = new();

    // Texts with a frame of their own, and modules.
    private readonly Dictionary<LookColor, TextFrame> _frames = new();
    private readonly Dictionary<ModuleId, TextFrame> _moduleFrames = new();

    /// <summary>The color of a frame that hasn't been given one: a text's or a module's (the window's own is under Window → Frame).</summary>
    public static readonly Color StandardFrame = Color.FromArgb(0x70, 0x70, 0x78);

    private readonly HashSet<ModuleId> _framedAlone = new(); // modules framed on their own, not with those they're snapped to

    /// <summary>Whether a module has a frame of its own, also when it's snapped to others; otherwise they share one frame around them.</summary>
    public bool IsFramedAlone(ModuleId id) => _framedAlone.Contains(id);

    public void SetFramedAlone(ModuleId id, bool alone)
    {
        if (alone)
            _framedAlone.Add(id);
        else
            _framedAlone.Remove(id);
    }

    /// <summary>A released module's frame: its own, not the MiniMon window's.</summary>
    public TextFrame ModuleFrameOf(ModuleId id) => _moduleFrames.TryGetValue(id, out var frame) ? frame : default;

    public void SetModuleFrame(ModuleId id, TextFrame frame)
    {
        if (frame == default)
            _moduleFrames.Remove(id);
        else
            _moduleFrames[id] = frame;
    }

    public TextFrame FrameOf(LookColor what) => _frames.TryGetValue(what, out var frame) ? frame : default;

    public void SetFrame(LookColor what, TextFrame frame)
    {
        if (frame == default)
            _frames.Remove(what);
        else
            _frames[what] = frame;
    }

    /// <summary>Everything one text has of its own back to how it was: color, font, frame and so on. Not whether it's released.</summary>
    public void ResetText(LookColor what)
    {
        this[what] = null;
        _texts.Remove(what);
        _names.Remove(what);
        _formats.Remove(what);
        _fixed.Remove(what);
        _frames.Remove(what);
        if (GraphLook.ReadingOf(what) != Reading.None)
            _graphStyles.Remove(OneOf(what));
        if (IsStatus(what))
            SetMessage(what, "");
        if (what == LookColor.StatusWord)
            StatusLabel = StatusLabel with { Text = "" };
    }

    /// <summary>Gives a value a graph. Where graphs were off, it's the only one.</summary>
    public void ShowGraph(Reading reading) => Graphs = Graphs.Place == GraphPlace.Off
        ? Graphs with { Place = GraphPlace.Beside, Readings = reading }
        : Graphs with { Readings = Graphs.Readings | reading };

    /// <summary>The graphs as they were: style, time, size and colors, but where they are and which readings have one stay.</summary>
    public void ResetGraphs()
    {
        Graphs = GraphLook.Default with { Place = Graphs.Place, Readings = Graphs.Readings };
        _graphStyles.Clear();
        this[LookColor.GraphCool] = null;
        this[LookColor.GraphHot] = null;
    }

    public TextStyle Text { get; set; } = TextStyle.Default;

    public ArrowShape Arrow { get; set; } = ArrowShape.Default;

    public GearShape Gear { get; set; } = GearShape.Default;

    /// <summary>How far the gear is from where it usually is, px to the right and down.</summary>
    public Point GearMove { get; set; }

    public const int MaxGearMove = 2000;

    /// <summary>Text and frames get lighter or darker by what's behind a see-through window (see <see cref="Backdrop"/>).</summary>
    public bool Adaptive { get; set; }

    /// <summary>Size of all text, in percent; the window's size follows it. A text's own size comes on top.</summary>
    public int TextSize { get; set; } = 100;

    /// <summary>The space between the texts, in percent of the usual: at 0 they're as close as they can be read.</summary>
    public int Spacing { get; set; } = 100;
    public const int MaxSpacing = 200;

    /// <summary>The dividers between the components; their color is <see cref="LookColor.Divider"/>.</summary>
    public DividerLook Divider { get; set; } = DividerLook.Default;

    private readonly Dictionary<LookColor, bool> _dividersAt = new();

    /// <summary>The user's own choice of whether there's a divider before a text on one line; null for the standard: before each component, and so on.</summary>
    public bool? DividerBefore(LookColor what) => _dividersAt.TryGetValue(DividerPlace(what), out bool on) ? on : null;
    public void SetDividerBefore(LookColor what, bool? on)
    {
        if (on is bool set)
            _dividersAt[DividerPlace(what)] = set;
        else
            _dividersAt.Remove(DividerPlace(what));
    }
    public void ResetDividers()
    {
        Divider = DividerLook.Default;
        this[LookColor.Divider] = null;
        _dividersAt.Clear();
    }

    /// <summary>The status messages are one place, whichever is shown.</summary>
    public static LookColor DividerPlace(LookColor what) => PartOf(what) == Part.Status || what == LookColor.StatusWord ? LookColor.StatusOptimal : what;

    /// <summary>What the dividers take room for, and where they are.</summary>
    public string DividersKey => $"{Divider.Space} {DividersAt}";
    private string DividersAt => string.Join(',', _dividersAt.OrderBy(d => d.Key).Select(d => $"{(d.Value ? '+' : '-')}{d.Key}"));

    private readonly Dictionary<Part, PointF> _moves = new();
    public const int MaxMoveX = 1000, MaxMoveY = 400;

    /// <summary>What a text is moved with: the name of the GPU, RAM or CPU or another part on its own, without its values; the SSD's and the network's values, which have no name; and the status message.</summary>
    public static Part? MovedWith(LookColor what) => PartOf(what) is Part part && (IsName(what) || part is Part.Ssd or Part.Network or Part.Status) ? part : null;

    /// <summary>How far that is moved right and down from its place, in pixels at the standard size: not whole ones, so that it can be moved by one pixel on the screen at any size. Everything else stays where it is.</summary>
    public PointF MoveOf(Part part) => _moves.GetValueOrDefault(part);

    public void SetMove(Part part, PointF move)
    {
        if (move.IsEmpty)
            _moves.Remove(part);
        else
            _moves[part] = new PointF(Math.Clamp(move.X, -MaxMoveX, MaxMoveX), Math.Clamp(move.Y, -MaxMoveY, MaxMoveY));
    }

    private float _networkApart;

    /// <summary>How much further from each other the download and the upload are than usual, or closer if it's below 0: pixels at the standard size, like <see cref="MoveOf"/>.</summary>
    public float NetworkApart
    {
        get => _networkApart;
        set => _networkApart = Math.Clamp(value, -MaxMoveX, MaxMoveX);
    }

    /// <summary>Changes whenever something is moved.</summary>
    public string MovesKey => string.Join(',', _moves.OrderBy(m => m.Key).Select(m => FormattableString.Invariant($"{m.Key} {m.Value.X:0.###} {m.Value.Y:0.###}"))
        .Concat(NetworkApart != 0 ? new[] { FormattableString.Invariant($"apart {NetworkApart:0.###}") } : Array.Empty<string>()));

    /// <summary>Thickness of the outline around the text, px; 0 is none.</summary>
    public int OutlineWidth { get; set; }

    public bool Shadow { get; set; }

    /// <summary>Thickness of the frame around the window, px; 0 is the design's own.</summary>
    public int BorderWidth { get; set; }

    public bool Rounded { get; set; }

    /// <summary>How much larger (or smaller) than what's in the window its background is. Minimal design only.</summary>
    public Edges BackgroundEdges { get; set; }

    /// <summary>What the frame has on top of that: it follows the background.</summary>
    public Edges FrameEdges { get; set; }

    /// <summary>
    /// The background can't be seen at all (minimal design): then its color mustn't decide any other,
    /// such as light or dark text. Not the user's choice itself, but follows from the transparency.
    /// </summary>
    public bool BackgroundHidden { get; set; }

    /// <summary>Readings are colored by their value, low, medium or high, unless they have a color of their own. Stored as "Look.AutoColors".</summary>
    public bool AutoColors { get; set; } = true;

    private readonly HashSet<LookColor> _fixed = new(); // readings that keep one color, "Look.Fixed"

    /// <summary>Whether a reading keeps one color whatever its value, as the user has chosen for it.</summary>
    public bool IsFixed(LookColor what) => _fixed.Contains(what);

    public void SetFixed(LookColor what, bool on)
    {
        if (on)
            _fixed.Add(what);
        else
            _fixed.Remove(what);
    }

    /// <summary>Whether a reading's color follows its value now: automatic colors are on, for it too, and it has no color of its own.</summary>
    public bool ColorsByValue(LookColor what) => AutoColors && !_fixed.Contains(what) && this[what] is null;

    /// <summary>Automatic colors (°C and %): below this the low color, from this the medium one.</summary>
    public int WarmFrom { get; set; } = DefaultWarmFrom;

    /// <summary>Automatic colors: above this the high color.</summary>
    public int HotAbove { get; set; } = DefaultHotAbove;

    // ---- texts with a look of their own ----------------------------------------------------

    public static bool IsReading(LookColor what) => what is LookColor.GpuTemp or LookColor.GpuLoad or LookColor.GpuMemory or LookColor.GpuFree
        or LookColor.RamTemp or LookColor.RamMemory or LookColor.RamFree or LookColor.CpuTemp or LookColor.CpuLoad
        || Drives.Has(what) && !IsName(what) || Extras.Of(what) is { ByValue: true };

    public static bool IsStatus(LookColor what) => what is >= LookColor.StatusOptimal and <= LookColor.StatusWarning;

    public static bool IsText(LookColor what) => IsReading(what) || IsStatus(what) || IsName(what)
        || what is LookColor.TopTemp or LookColor.Fps or LookColor.StatusWord || what >= LookColor.GpuHotSpot;

    public TextLook TextOf(LookColor what) => _texts.TryGetValue(what, out var text) ? text : TextLook.Default;

    public void SetText(LookColor what, TextLook text)
    {
        if (text == TextLook.Default)
            _texts.Remove(what);
        else
            _texts[what] = text;
    }

    // ---- all texts about one part of the PC ------------------------------------------------

    /// <summary>The part of the PC a text is about, if it's about one.</summary>
    public static Part? PartOf(LookColor what) => what switch
    {
        <= LookColor.GpuFree or (>= LookColor.GpuHotSpot and <= LookColor.GpuFan) => Part.Gpu,
        <= LookColor.RamFree => Part.Ram,
        <= LookColor.CpuLoad or LookColor.CpuPower or LookColor.CpuClock => Part.Cpu,
        LookColor.SsdTemp => Part.Ssd,
        LookColor.NetDown or LookColor.NetUp => Part.Network,
        >= LookColor.StatusOptimal and <= LookColor.StatusWarning => Part.Status, // the label goes by the message anyway
        LookColor.BoardLabel => Part.Board,
        _ when Drives.Has(what) => Part.Drive1 + Drives.Of(what),
        _ => null,
    };

    /// <summary>All texts about a part, its name first if it has one.</summary>
    public static IReadOnlyList<LookColor> TextsOf(Part part) => Enum.GetValues<LookColor>().Where(what => PartOf(what) == part).ToList();

    /// <summary>How all texts about a part differ from the rest; what a text has of its own comes before it, and its size on top.</summary>
    public TextLook PartTextOf(Part part) => _parts.TryGetValue(part, out var text) ? text : TextLook.Default;

    public void SetPartText(Part part, TextLook text)
    {
        if (text == TextLook.Default)
            _parts.Remove(part);
        else
            _parts[part] = text;
    }

    private TextLook PartTextOf(LookColor what) => PartOf(what) is Part part ? PartTextOf(part) : TextLook.Default;

    /// <summary>Everything about a part back to how it was, each of its texts too.</summary>
    public void ResetPart(Part part)
    {
        _parts.Remove(part);
        _moves.Remove(part);
        if (part == Part.Network)
            NetworkApart = 0;
        foreach (var what in TextsOf(part))
            ResetText(what);
    }

    /// <summary>The font a text is in, with its own choices, those for its part and the general ones.</summary>
    public (string Font, bool Bold, bool Italic, int Size) FontOf(LookColor what)
    {
        var (own, part) = (TextOf(what), PartTextOf(what));
        return (own.Font ?? part.Font ?? Text.Font, own.Bold ?? part.Bold ?? Text.Bold, own.Italic ?? part.Italic ?? IsItalic(what),
            Math.Max(10, own.Size * part.Size / 100 * TextSize / 100));
    }

    /// <summary>Whether a text is in italics if the user hasn't said: how busy the GPU, the CPU and the drives are.</summary>
    public static bool IsItalic(LookColor what) => Drives.Kind(what) is LookColor.GpuLoad or LookColor.CpuLoad or LookColor.Drive1Load;

    /// <summary>A text's outline: its thickness, 0 for none, and color.</summary>
    public (int Width, Color Color) OutlineOf(LookColor what, bool minimal)
    {
        var (own, part) = (TextOf(what), PartTextOf(what));
        return (own.OutlineWidth ?? part.OutlineWidth ?? OutlineWidth, own.OutlineColor ?? part.OutlineColor ?? InEffect(LookColor.Outline, minimal)!.Value);
    }

    /// <summary>The same for the word that goes with a status message: like the message, but for what it has of its own.</summary>
    public (string Font, bool Bold, bool Italic, int Size) FontOfWord(LookColor message)
    {
        var (own, its) = (TextOf(LookColor.StatusWord), FontOf(message));
        return (own.Font ?? its.Font, own.Bold ?? its.Bold, own.Italic ?? its.Italic, Math.Max(10, own.Size * its.Size / 100));
    }

    public (int Width, Color Color) OutlineOfWord(LookColor message, bool minimal)
    {
        var (own, its) = (TextOf(LookColor.StatusWord), OutlineOf(message, minimal));
        return (own.OutlineWidth ?? its.Width, own.OutlineColor ?? its.Color);
    }

    /// <summary>Changes whenever any font does, or the frame around a text: what the texts are laid out by.</summary>
    public string FontsKey => string.Join(';', _texts.Keys.Order().Select(what => $"{what}={FontOf(what)}").Prepend($"{Text} {TextSize} {Spacing} {MovesKey} {(StatusLabel.On ? StatusLabel : "")}{(Divider.Space > 1 || _dividersAt.Count > 0 ? $" dividers {DividersKey}" : "")}")
        .Concat(_parts.OrderBy(p => p.Key).Select(p => $"{p.Key}:{SaveText(p.Value)}")).Concat(_frames.OrderBy(f => f.Key).Select(f => $"{f.Key}:{f.Value.Save()}"))
        .Concat(_names.Where(n => n.Value.Hidden).Select(n => n.Key).Order().Select(n => $"no {n}")));

    public static bool IsName(LookColor what) => Drives.Kind(what) is LookColor.GpuLabel or LookColor.RamLabel or LookColor.CpuLabel or LookColor.Drive1Label or LookColor.BoardLabel;

    /// <summary>The name that something in a frame setup's box is, if it's one.</summary>
    public static LookColor? NameIn(GridItem item) => Drives.Kind(item) switch
    {
        GridItem.GpuName => LookColor.GpuLabel,
        GridItem.RamName => LookColor.RamLabel,
        GridItem.CpuName => LookColor.CpuLabel,
        GridItem.Drive1Name => Drives.At(LookColor.Drive1Label, Drives.Of(item)),
        GridItem.BoardName => LookColor.BoardLabel,
        _ => null,
    };

    public NameLook NameOf(LookColor label) => _names.TryGetValue(label, out var name) ? name : StandardName;

    /// <summary>The names are those of the hardware, where the user hasn't said otherwise. Stored as "Look.Names=Hardware".</summary>
    public bool HardwareNamed { get; set; }

    /// <summary>What a name is if the user hasn't chosen.</summary>
    private NameLook StandardName => HardwareNamed ? new NameLook(true, Short: false, "") : NameLook.Default;

    /// <summary>Whether something is a name that isn't to be shown.</summary>
    public bool IsHiddenName(GridItem item) => NameIn(item) is LookColor label && NameOf(label).Hidden;

    public void SetName(LookColor label, NameLook name)
    {
        if (name == StandardName)
            _names.Remove(label);
        else
            _names[label] = name;
    }

    /// <summary>
    /// The names the user has given in another look. If this one shows those of the hardware, it only keeps them for the next one: with "GPU:" below the
    /// picture of a graphics card, nobody would see which one it is. Stored as "Look.NameBefore".
    /// </summary>
    public void TakeNames(Look from)
    {
        _names.Clear();
        _namesBefore.Clear();
        bool aside = HardwareNamed && !from.HardwareNamed, back = !HardwareNamed && from.HardwareNamed;
        foreach (var (label, name) in from._namesBefore)
            if (back)
                SetName(label, name);
            else
                _namesBefore[label] = name;
        foreach (var (label, name) in from._names) // what was said last counts
            if (aside)
                _namesBefore[label] = name;
            else
                SetName(label, name);
    }

    /// <summary>The boxes the text is in, if it is.</summary>
    public FrameSetup Grid { get; } = new();

    /// <summary>How the pictures of the hardware look, if the boxes have any.</summary>
    public PictureLook Pictures { get; set; } = PictureLook.Default;

    private readonly Dictionary<PicturePart, PictureLook> _ownPictures = new();

    /// <summary>How the picture of one part looks: its own way, or as all of them do.</summary>
    public PictureLook PictureOf(PicturePart part) => _ownPictures.TryGetValue(part, out var own) ? own : Pictures;

    public bool HasOwnPicture(PicturePart part) => _ownPictures.ContainsKey(part);

    /// <param name="look">Null: as all of them.</param>
    public void SetPicture(PicturePart part, PictureLook? look)
    {
        if (look is PictureLook own && own != Pictures)
            _ownPictures[part] = own;
        else
            _ownPictures.Remove(part);
    }

    /// <summary>Changes one thing about all of them. What else is different in one of them stays so.</summary>
    public void ChangePictures(Func<PictureLook, PictureLook> change)
    {
        Pictures = change(Pictures);
        foreach (var part in _ownPictures.Keys.ToList())
            SetPicture(part, change(_ownPictures[part]));
    }

    /// <summary>How the motherboard's picture looks, if the boxes have it.</summary>
    public BoardLook Board { get; set; } = BoardLook.Default;

    /// <summary>How the texts on the live motherboard look, where that's not as the window's.</summary>
    public BoardTexts BoardTexts { get; set; } = BoardTexts.None;

    public GraphLook Graphs { get; set; } = GraphLook.Default;

    /// <summary>The style of a value's graph: its own, or else the one of all graphs. Memory used and free share theirs.</summary>
    public GraphStyle GraphStyleOf(LookColor value) => OwnGraphStyle(value) ?? Graphs.Style;

    public GraphStyle? OwnGraphStyle(LookColor value) => _graphStyles.TryGetValue(OneOf(value), out var style) ? style : null;

    /// <summary>Gives every graph this style, also those that had one of their own.</summary>
    public void SetAllGraphStyles(GraphStyle style)
    {
        Graphs = Graphs with { Style = style };
        _graphStyles.Clear();
    }

    public void SetGraphStyle(LookColor value, GraphStyle? style)
    {
        if (style is GraphStyle own)
            _graphStyles[OneOf(value)] = own;
        else
            _graphStyles.Remove(OneOf(value));
    }

    private static LookColor OneOf(LookColor value) =>
        value == LookColor.GpuFree ? LookColor.GpuMemory : value == LookColor.RamFree ? LookColor.RamMemory : value;

    public GraphColors GraphColors(Palette palette, bool minimal) => new(
        InEffect(LookColor.GraphCool, minimal)!.Value, InEffect(LookColor.GraphHot, minimal)!.Value,
        this[LookColor.GraphCool] is not null || this[LookColor.GraphHot] is not null, palette.Normal);

    // ---- formats ---------------------------------------------------------------------------

    private readonly Dictionary<LookColor, int> _formats = new();

    /// <summary>How a value is written (see <see cref="ValueFormat"/>): 0 is the standard format.</summary>
    public int FormatOf(LookColor what) => _formats.TryGetValue(what, out int format) ? format : 0;

    public void SetFormat(LookColor what, int format)
    {
        if (format > 0)
            _formats[what] = format;
        else
            _formats.Remove(what);
    }

    public IReadOnlyDictionary<LookColor, int> Formats => new Dictionary<LookColor, int>(_formats);

    /// <summary>Changes whenever any format does.</summary>
    public string FormatsKey => string.Join(';', _formats.OrderBy(f => f.Key).Select(f => $"{f.Key}={f.Value}"));

    // ---- modules ---------------------------------------------------------------------------

    public IReadOnlyCollection<ModuleId> Released => _released;

    public bool IsReleased(ModuleId id) => _released.Contains(id);

    public void Release(ModuleId id, bool on)
    {
        if (id == ModuleId.StatusWord) // released unless it's been put back, right before the message
            StatusLabel = StatusLabel with { Beside = !on, X = 0, Y = 0 };
        else if (on)
            _released.Add(id);
        else
            _released.Remove(id);
    }

    public ModulePlace? PlaceOf(ModuleId id) => _places.TryGetValue(id, out var place) ? place : null;

    public void SetPlace(ModuleId id, ModulePlace place) => _places[id] = place;

    /// <summary>Where the modules are, as lines for <see cref="Load"/>. Apart from <see cref="Save"/>: moving a window isn't a change to the look.</summary>
    public IEnumerable<string> SavePlaces() => _places.OrderBy(p => p.Key).Select(p => $"Look.Module.{p.Key}={p.Value.Save()}");

    public const int MaxMessage = 60;

    private static readonly string[] StandardMessages = { "LOW LOAD", "MEDIUM LOAD", "HEAVY LOAD", "WARNING" };
    private readonly string[] _messages = (string[])StandardMessages.Clone();

    /// <summary>The status messages, from <see cref="Status.Optimal"/> on.</summary>
    public IReadOnlyList<string> Messages => _messages;

    internal static string Cut(string text, int max) => text.Trim() is var t && t.Length > max ? t[..max].Trim() : t;

    /// <summary>The word before the status messages, the same for all of them.</summary>
    public StatusLabel StatusLabel
    {
        get => _statusLabel;
        set
        {
            _statusLabel = value with
            {
                Text = Cut(value.Text, StatusLabel.MaxLength) is { Length: > 0 } text ? text : StatusLabel.Standard,
                X = Math.Clamp(value.X, -StatusLabel.MaxMove, StatusLabel.MaxMove), Y = Math.Clamp(value.Y, -StatusLabel.MaxMove, StatusLabel.MaxMove),
            };
            if (value.On && !value.Beside)
                _released.Add(ModuleId.StatusWord);
            else
                _released.Remove(ModuleId.StatusWord);
        }
    }

    private StatusLabel _statusLabel = StatusLabel.Default;

    /// <summary>Changes one of the status messages; an empty one gets its standard text back.</summary>
    public void SetMessage(LookColor status, string text)
    {
        int i = status - LookColor.StatusOptimal;
        text = Cut(text, MaxMessage);
        _messages[i] = text.Length > 0 ? text : StandardMessages[i];
    }

    /// <summary>The user's color for something, or null for the design's.</summary>
    public Color? this[LookColor what]
    {
        get => _colors.TryGetValue(what, out var color) ? color : null;
        set
        {
            if (value is Color color)
                _colors[what] = Color.FromArgb(color.R, color.G, color.B);
            else
                _colors.Remove(what);
        }
    }

    public void Reset()
    {
        _colors.Clear();
        _texts.Clear();
        _parts.Clear();
        _names.Clear();
        _namesBefore.Clear();
        HardwareNamed = false;
        Grid.Reset();
        Pictures = PictureLook.Default;
        _ownPictures.Clear();
        Board = BoardLook.Default;
        BoardTexts = BoardTexts.None;
        Graphs = GraphLook.Default;
        _graphStyles.Clear();
        _formats.Clear();
        _released.Clear();
        _fixed.Clear();
        _frames.Clear();
        _moduleFrames.Clear();
        _framedAlone.Clear();
        AutoColors = true;
        GearMove = Point.Empty;
        Adaptive = false;
        BackgroundEdges = FrameEdges = default;
        StandardMessages.CopyTo(_messages, 0);
        StatusLabel = StatusLabel.Default;
        Text = TextStyle.Default;
        TextSize = Spacing = 100;
        Divider = DividerLook.Default;
        _dividersAt.Clear();
        _moves.Clear();
        NetworkApart = 0;
        Arrow = ArrowShape.Default;
        Gear = GearShape.Default;
        OutlineWidth = BorderWidth = 0;
        Shadow = Rounded = false;
        WarmFrom = DefaultWarmFrom;
        HotAbove = DefaultHotAbove;
    }

    // ---- colors in effect ------------------------------------------------------------------

    public static bool IsLight(Color c) => c.R * 0.299 + c.G * 0.587 + c.B * 0.114 > 127;

    /// <summary>How far apart two colors are to the eye: 1 (the same) to 21 (black and white); text needs about 4.</summary>
    public static double Contrast(Color a, Color b)
    {
        static double Luminance(Color c)
        {
            static double Part(int v) => v / 255.0 <= 0.04045 ? v / 255.0 / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
            return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        }
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    public static Color Mix(Color a, Color b, double share) => Color.FromArgb(
        (int)Math.Round(a.R + (b.R - a.R) * share), (int)Math.Round(a.G + (b.G - a.G) * share), (int)Math.Round(a.B + (b.B - a.B) * share));

    /// <summary>
    /// The design's palette with the user's colors. What the user left alone follows the background:
    /// on a light one the classic design's dark text, on a dark one the minimal design's light text.
    /// </summary>
    public Palette PaletteFor(bool minimal)
    {
        var background = (BackgroundHidden && minimal ? null : this[LookColor.Background]) ?? (minimal ? Palette.Dark : Palette.Classic).Background;
        var design = IsLight(background) ? Palette.Classic : Palette.Dark;
        // Where those three are all in one color, the other names are in that, too.
        var names = this[LookColor.GpuLabel] is Color one && this[LookColor.RamLabel] == one && this[LookColor.CpuLabel] == one ? one : (Color?)null;
        return design with
        {
            Drive = names ?? design.Drive,
            Board = names ?? design.Board,
            Background = background,
            Gpu = this[LookColor.GpuLabel] ?? design.Gpu,
            Ram = this[LookColor.RamLabel] ?? design.Ram,
            Cpu = this[LookColor.CpuLabel] ?? design.Cpu,
            Cool = this[LookColor.Low] ?? design.Cool,
            Warm = this[LookColor.Medium] ?? design.Warm,
            Hot = this[LookColor.High] ?? design.Hot,
        };
    }

    /// <summary>The color in effect, or null for a reading that's colored automatically by its value.</summary>
    public Color? InEffect(LookColor what, bool minimal)
    {
        if (this[what] is Color own)
            return own;
        var palette = PaletteFor(minimal);
        return what switch
        {
            LookColor.GpuLabel => palette.Gpu,
            LookColor.RamLabel => palette.Ram,
            LookColor.CpuLabel => palette.Cpu,
            LookColor.BoardLabel => palette.Board,
            _ when Drives.Has(what) && IsName(what) => palette.Drive,
            LookColor.TopTemp => palette.Peak,
            LookColor.Divider => DividerLook.About(Divider.Style).Color ?? palette.Peak,
            LookColor.Fps => palette.Normal,
            _ when Extras.Of(what) is { ByValue: false } => palette.Normal,
            LookColor.Low => palette.Cool,
            LookColor.Medium => palette.Warm,
            LookColor.High => palette.Hot,
            LookColor.Background => palette.Background,
            LookColor.Outline => IsLight(palette.Background) ? Color.White : Color.Black,
            LookColor.Border or LookColor.GridLine => StandardFrame,
            LookColor.GridFill => palette.Background,
            LookColor.GraphCool => IsLight(palette.Background) ? Color.FromArgb(0x00, 0x8C, 0x9C) : Color.FromArgb(0x38, 0xC6, 0xD9),
            LookColor.GraphHot => IsLight(palette.Background) ? Color.FromArgb(0xD0, 0x20, 0x10) : Color.FromArgb(0xFF, 0x5A, 0x45),
            LookColor.Arrow => minimal ? Color.FromArgb(0x5E, 0x5E, 0x66) : Color.FromArgb(0x80, 0x80, 0x80),
            LookColor.Gear => Color.FromArgb(0x80, 0x80, 0x80),
            LookColor.StatusOptimal => palette.Cool,
            LookColor.StatusMedium => palette.Warm,
            LookColor.StatusHeavy => Mix(palette.Warm, palette.Hot, 0.5),
            LookColor.StatusWarning => IsLight(palette.Background) ? Color.FromArgb(0xC0, 0x00, 0x00) : Color.FromArgb(0xFF, 0x35, 0x35),
            _ when IsReading(what) && !ColorsByValue(what) => palette.Normal, // one color, as other text
            _ => null,
        };
    }

    /// <summary>A reading's color: the user's, the one its value gives it, or that of other text if it isn't colored by its value. "—" stays gray.</summary>
    public Color ColorOf(LookColor what, Tone tone, Palette palette) =>
        tone == Tone.Missing ? palette.Of(tone)
        : this[what] is Color own ? own
        : IsReading(what) && !ColorsByValue(what) ? palette.Normal
        : palette.Of(tone);

    // ---- settings file ---------------------------------------------------------------------

    /// <summary>Takes one line of the settings file, if it's one of these.</summary>
    public void Load(string key, string value)
    {
        int Number(int max) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Clamp(n, 0, max) : 0;
        if (key.StartsWith("Color.", StringComparison.Ordinal))
        {
            // The arrow and the gear used to have one color.
            if (key == "Color.Controls")
                this[LookColor.Arrow] = this[LookColor.Gear] = ParseColor(value);
            else if (Enum.TryParse<LookColor>(key[6..], out var what) && ParseColor(value) is Color color)
                this[what] = color;
            return;
        }
        if (key.StartsWith("Text.", StringComparison.Ordinal))
        {
            // Font|Bold|Size|Outline width|Outline color|Italic (since 1.4); empty is like the rest
            if (Enum.TryParse<LookColor>(key[5..], out var text) && IsText(text) && ParseText(value) is TextLook ownLook)
                SetText(text, ownLook);
            return;
        }
        if (key.StartsWith("Look.Part.", StringComparison.Ordinal))
        {
            if (Enum.TryParse<Part>(key["Look.Part.".Length..], out var part) && Enum.IsDefined(part) && ParseText(value) is TextLook partLook)
                SetPartText(part, partLook);
            return;
        }
        if (key.StartsWith("Look.Move", StringComparison.Ordinal))
        {
            if (Enum.TryParse<Part>(key["Look.Move".Length..], out var moved) && Enum.IsDefined(moved) && value.Split('|') is { Length: 2 } move
                && float.TryParse(move[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float right) && float.TryParse(move[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float down)
                && float.IsFinite(right) && float.IsFinite(down))
                SetMove(moved, new PointF(right, down));
            return;
        }
        if (key == "Look.NetworkApart")
        {
            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float apart) && float.IsFinite(apart))
                NetworkApart = apart;
            return;
        }
        if (key == "Look.Names")
        {
            HardwareNamed = value == "Hardware";
            return;
        }
        if (key == "Look.Pictures")
        {
            Pictures = PictureLook.Parse(value);
            return;
        }
        if (key.StartsWith("Look.Picture.", StringComparison.Ordinal))
        {
            if (Enum.TryParse<PicturePart>(key["Look.Picture.".Length..], out var pictured) && Enum.IsDefined(pictured))
                _ownPictures[pictured] = PictureLook.Parse(value);
            return;
        }
        if (key == "Look.Board")
        {
            Board = BoardLook.Parse(value);
            return;
        }
        if (key.StartsWith("Look.BoardText.", StringComparison.Ordinal))
        {
            BoardTexts = BoardTexts.With(key["Look.BoardText.".Length..], value);
            return;
        }
        bool before = key.StartsWith("Look.NameBefore.", StringComparison.Ordinal);
        if (before || key.StartsWith("Look.Name.", StringComparison.Ordinal))
        {
            if (NameLook.Parse(value) is NameLook name && Enum.TryParse<LookColor>(key[(key.LastIndexOf('.') + 1)..], out var label) && IsName(label))
                if (before)
                    _namesBefore[label] = name;
                else
                    SetName(label, name);
            return;
        }
        if (key.StartsWith("Look.Release.", StringComparison.Ordinal) && Enum.TryParse<ModuleId>(key["Look.Release.".Length..], out var module) && Enum.IsDefined(module))
        {
            Release(module, value == "True");
            return;
        }
        if (key.StartsWith("Look.Module.", StringComparison.Ordinal) && Enum.TryParse<ModuleId>(key["Look.Module.".Length..], out var placed) && Enum.IsDefined(placed))
        {
            if (ModulePlace.Parse(value) is { } place)
                SetPlace(placed, place);
            return;
        }
        if (key.StartsWith("Look.Format.", StringComparison.Ordinal) && Enum.TryParse<LookColor>(key["Look.Format.".Length..], out var written))
        {
            SetFormat(written, Math.Min(Number(100), Math.Max(0, ValueFormat.Examples(written).Length - 1)));
            return;
        }
        if (key.StartsWith("Look.GraphStyle.", StringComparison.Ordinal) && Enum.TryParse<LookColor>(key["Look.GraphStyle.".Length..], out var graph) && IsReading(graph))
        {
            if (Enum.TryParse<GraphStyle>(value, out var style) && Enum.IsDefined(style))
                SetGraphStyle(graph, style);
            return;
        }
        if (key == "Look.Graphs")
        {
            Graphs = GraphLook.Parse(value);
            return;
        }
        if (key.StartsWith("Look.Grid", StringComparison.Ordinal) || key.StartsWith("Look.Box.", StringComparison.Ordinal))
        {
            Grid.Load(key, value);
            return;
        }
        if (key == "Look.StatusLabel")
        {
            // On|X|Y|the word
            var parts = value.Split('|', 4);
            if (parts.Length == 4 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int labelX) && int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int labelY))
                StatusLabel = new StatusLabel(parts[0] is "True" or "Beside", parts[3], Math.Clamp(labelX, -1000, 1000), Math.Clamp(labelY, -1000, 1000)) { Beside = parts[0] == "Beside" };
            return;
        }
        if (key.StartsWith("Look.Status", StringComparison.Ordinal))
        {
            if (Enum.TryParse<LookColor>(key["Look.".Length..], out var status) && status is >= LookColor.StatusOptimal and <= LookColor.StatusWarning)
                SetMessage(status, value);
            return;
        }
        switch (key)
        {
            case "Look.Font" when value.Length > 0: Text = Text with { Font = value }; break;
            case "Look.Bold" when bool.TryParse(value, out bool bold): Text = Text with { Bold = bold }; break;
            case "Look.Arrow" when Enum.TryParse<ArrowType>(value, out var type) && Enum.IsDefined(type): Arrow = Arrow with { Type = type }; break;
            case "Look.ArrowWidth": Arrow = Arrow with { Width = Math.Max(ArrowShape.MinWidth, Number(ArrowShape.MaxWidth)) }; break;
            case "Look.ArrowHeight": Arrow = Arrow with { Height = Math.Max(ArrowShape.MinHeight, Number(ArrowShape.MaxHeight)) }; break;
            case "Look.Gear" when Enum.TryParse<GearType>(value, out var gear) && Enum.IsDefined(gear): Gear = Gear with { Type = gear }; break;
            case "Look.GearSize": Gear = Gear with { Size = Math.Max(GearShape.MinSize, Number(GearShape.MaxSize)) }; break;
            case "Look.GearMove" when value.Split('|') is [var gx, var gy] && int.TryParse(gx, out int right) && int.TryParse(gy, out int down):
                GearMove = new Point(Math.Clamp(right, -MaxGearMove, MaxGearMove), Math.Clamp(down, -MaxGearMove, MaxGearMove)); break;
            case "Look.Adaptive" when bool.TryParse(value, out bool adaptive): Adaptive = adaptive; break;
            case "Look.AutoColors" when bool.TryParse(value, out bool auto): AutoColors = auto; break;
            case "Look.FramedAlone":
                foreach (var name in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (Enum.TryParse<ModuleId>(name, out var alone) && Enum.IsDefined(alone))
                        _framedAlone.Add(alone);
                }
                break;
            case var moduleFrame when moduleFrame.StartsWith("Look.ModuleFrame.", StringComparison.Ordinal):
                if (Enum.TryParse<ModuleId>(moduleFrame["Look.ModuleFrame.".Length..], out var framedModule) && Enum.IsDefined(framedModule) && TextFrame.Parse(value) is TextFrame its)
                    SetModuleFrame(framedModule, its);
                break;
            case var frame when frame.StartsWith("Look.Frame.", StringComparison.Ordinal):
                if (Enum.TryParse<LookColor>(frame["Look.Frame.".Length..], out var framed) && IsText(framed) && TextFrame.Parse(value) is TextFrame parsed)
                    SetFrame(framed, parsed);
                break;
            case "Look.Fixed":
                foreach (var name in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (Enum.TryParse<LookColor>(name, out var reading) && IsReading(reading))
                        _fixed.Add(reading);
                }
                break;
            case "Look.Spacing": Spacing = Number(MaxSpacing); break;
            case "Look.DividersAt":
                _dividersAt.Clear();
                foreach (var place in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (place[0] is '+' or '-' && Enum.TryParse(place[1..], out LookColor what) && Enum.IsDefined(what))
                        SetDividerBefore(what, place[0] == '+');
                }
                break;
            case "Look.Divider": Divider = DividerLook.Parse(value); break;
            case "Look.TextSize": TextSize = Math.Max(TextLook.MinSize, Number(TextLook.MaxSize)); break;
            case "Look.Outline": OutlineWidth = Number(MaxOutline); break;
            case "Look.Shadow" when bool.TryParse(value, out bool shadow): Shadow = shadow; break;
            case "Look.Border": BorderWidth = Number(MaxBorder); break;
            case "Look.Rounded" when bool.TryParse(value, out bool rounded): Rounded = rounded; break;
            case "Look.BackgroundEdges": BackgroundEdges = Edges.Parse(value); break;
            case "Look.OutlineEdges": FrameEdges = Edges.Parse(value); break;
            // Before 1.8.3 the frame didn't follow the background: numbers that were there to make it do so are in the way now.
            case "Look.FrameEdges" when BackgroundEdges == default: FrameEdges = Edges.Parse(value); break;
            case "Look.WarmFrom": WarmFrom = Number(100); break;
            case "Look.HotAbove": HotAbove = Number(100); break;
        }
    }

    private static TextLook? ParseText(string value)
    {
        var parts = value.Split('|');
        if (parts.Length is not (5 or 6))
            return null;
        return new TextLook(
            parts[0].Length > 0 ? parts[0] : null,
            bool.TryParse(parts[1], out bool bold) ? bold : null,
            int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int size) ? Math.Clamp(size, TextLook.MinSize, TextLook.MaxSize) : 100,
            int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int width) ? Math.Clamp(width, 0, MaxOutline) : null,
            ParseColor(parts[4]),
            parts.Length > 5 && bool.TryParse(parts[5], out bool italic) ? italic : null);
    }

    private static string SaveText(TextLook t) =>
        FormattableString.Invariant($"{t.Font}|{t.Bold}|{t.Size}|{t.OutlineWidth}|{(t.OutlineColor is Color c ? ToHex(c) : "")}|{t.Italic}");

    /// <summary>What's shown and where, rather than how: a theme leaves it alone.</summary>
    private IEnumerable<string> SaveContent()
    {
        if (HardwareNamed) // before the names themselves: those are what differs from it
            yield return "Look.Names=Hardware";
        foreach (var (what, n) in _names.OrderBy(n => n.Key))
            yield return $"Look.Name.{what}={n.Save()}";
        foreach (var (what, n) in _namesBefore.OrderBy(n => n.Key))
            yield return $"Look.NameBefore.{what}={n.Save()}";
        foreach (var line in Grid.Save())
            yield return line;
        if (Pictures != PictureLook.Default)
            yield return $"Look.Pictures={Pictures.Save()}";
        foreach (var (part, own) in _ownPictures.OrderBy(p => p.Key))
            yield return $"Look.Picture.{part}={own.Save()}";
        if (Board != BoardLook.Default)
            yield return $"Look.Board={Board.Save()}";
        foreach (var (key, text) in BoardTexts.Save())
            yield return $"Look.BoardText.{key}={text}";
        if (StatusLabel != StatusLabel.Default)
            yield return FormattableString.Invariant($"Look.StatusLabel={(StatusLabel is { On: true, Beside: true } ? "Beside" : StatusLabel.On.ToString())}|{StatusLabel.X}|{StatusLabel.Y}|{StatusLabel.Text}");
        if (Spacing != 100)
            yield return FormattableString.Invariant($"Look.Spacing={Spacing}");
        if (Divider != DividerLook.Default)
            yield return $"Look.Divider={Divider.Save()}";
        if (_dividersAt.Count > 0)
            yield return $"Look.DividersAt={DividersAt}";
        foreach (var (part, move) in _moves.OrderBy(m => m.Key))
            yield return FormattableString.Invariant($"Look.Move{part}={move.X:0.###}|{move.Y:0.###}");
        if (NetworkApart != 0)
            yield return FormattableString.Invariant($"Look.NetworkApart={NetworkApart:0.###}");
        if (TextSize != 100)
            yield return FormattableString.Invariant($"Look.TextSize={TextSize}");
        if (Graphs != GraphLook.Default)
            yield return $"Look.Graphs={Graphs.Save()}";
        foreach (var (what, style) in _graphStyles.OrderBy(s => s.Key))
            yield return $"Look.GraphStyle.{what}={style}";
        foreach (var (what, format) in _formats.OrderBy(f => f.Key))
            yield return FormattableString.Invariant($"Look.Format.{what}={format}");
        if (GearMove != Point.Empty)
            yield return FormattableString.Invariant($"Look.GearMove={GearMove.X}|{GearMove.Y}");
        if (Adaptive)
            yield return "Look.Adaptive=True";
        if (!AutoColors)
            yield return "Look.AutoColors=False";
        if (_fixed.Count > 0)
            yield return $"Look.Fixed={string.Join(',', _fixed.Order())}";
        foreach (var (what, frame) in _frames.OrderBy(f => f.Key))
            yield return $"Look.Frame.{what}={frame.Save()}";
        foreach (var (id, frame) in _moduleFrames.OrderBy(f => f.Key))
            yield return $"Look.ModuleFrame.{id}={frame.Save()}";
        if (_framedAlone.Count > 0)
            yield return $"Look.FramedAlone={string.Join(',', _framedAlone.Order())}";
        foreach (var id in _released.Where(id => id != ModuleId.StatusWord).Order()) // that one goes with the word itself
            yield return $"Look.Release.{id}=True";
        if (BackgroundEdges != default)
            yield return $"Look.BackgroundEdges={BackgroundEdges.Save()}";
        if (FrameEdges != default)
            yield return $"Look.OutlineEdges={FrameEdges.Save()}";
    }

    public IEnumerable<string> Save()
    {
        foreach (var (what, color) in _colors.OrderBy(c => c.Key))
            yield return $"Color.{what}={ToHex(color)}";
        foreach (var (what, t) in _texts.OrderBy(t => t.Key))
            yield return $"Text.{what}={SaveText(t)}";
        foreach (var (part, t) in _parts.OrderBy(p => p.Key))
            yield return $"Look.Part.{part}={SaveText(t)}";
        for (int i = 0; i < _messages.Length; i++)
        {
            if (_messages[i] != StandardMessages[i])
                yield return $"Look.{LookColor.StatusOptimal + i}={_messages[i]}";
        }
        foreach (var line in SaveContent())
            yield return line;
        yield return $"Look.Font={Text.Font}";
        yield return $"Look.Bold={Text.Bold}";
        yield return $"Look.Arrow={Arrow.Type}";
        yield return FormattableString.Invariant($"Look.ArrowWidth={Arrow.Width}");
        yield return FormattableString.Invariant($"Look.ArrowHeight={Arrow.Height}");
        yield return $"Look.Gear={Gear.Type}";
        yield return FormattableString.Invariant($"Look.GearSize={Gear.Size}");
        yield return FormattableString.Invariant($"Look.Outline={OutlineWidth}");
        yield return $"Look.Shadow={Shadow}";
        yield return FormattableString.Invariant($"Look.Border={BorderWidth}");
        yield return $"Look.Rounded={Rounded}";
        yield return FormattableString.Invariant($"Look.WarmFrom={WarmFrom}");
        yield return FormattableString.Invariant($"Look.HotAbove={HotAbove}");
    }

    /// <summary>Everything, to be able to go back to it with <see cref="Restore"/>.</summary>
    public string Snapshot() => string.Join('\n', Save());

    public void Restore(string snapshot)
    {
        Reset();
        foreach (var line in snapshot.Split('\n'))
        {
            var parts = line.Trim().Split('=', 2);
            if (parts.Length == 2)
                Load(parts[0], parts[1]);
        }
    }

    public static string ToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>"#RRGGBB", "RRGGBB" or "#RGB"; null if it isn't a color.</summary>
    public static Color? ParseColor(string text)
    {
        text = text.Trim().TrimStart('#');
        if (text.Length == 3)
            text = string.Concat(text.Select(c => $"{c}{c}"));
        return text.Length == 6 && int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb)
            ? Color.FromArgb(rgb >> 16, (rgb >> 8) & 0xFF, rgb & 0xFF)
            : null;
    }

    // ---- themes ----------------------------------------------------------------------------

    /// <summary>Ready-made looks to start from. Each replaces everything.</summary>
    public static readonly (string Name, Action<Look> Apply)[] Themes =
    {
        ("Standard", l => l.Reset()),
        ("White", l => l.Use(labels: "#9A9A9A", low: "#F0F0F0", medium: "#F0F0F0", high: "#F0F0F0", top: "#707070", fps: "#F0F0F0")),
        ("Neon", l =>
        {
            l.Use(background: "#0B0B16", labels: "#FF4FD8", low: "#39FF88", medium: "#FFE94F", high: "#FF4F6D", top: "#7D6BB5", fps: "#4FD8FF", border: "#FF4FD8");
            l.BorderWidth = 1;
        }),
        ("Amber", l =>
        {
            l.Use(background: "#140F08", labels: "#B8862B", low: "#FFC14D", medium: "#FF9A1F", high: "#FF5A3C", top: "#80612A", fps: "#FFC14D", controls: "#80612A");
            l.Text = new TextStyle("Consolas", Bold: true);
        }),
        ("Ice", l =>
        {
            l.Use(background: "#0F1B26", labels: "#6FB7E8", low: "#C4F1FF", medium: "#FFE3A3", high: "#FF8F8F", top: "#587A90", fps: "#FFFFFF", controls: "#587A90");
            l.Rounded = true;
        }),
        ("High contrast", l =>
        {
            l.Use(background: "#000000", labels: "#FFFFFF", low: "#00FF00", medium: "#FFFF00", high: "#FF4040", top: "#C8C8C8", fps: "#FFFFFF", border: "#FFFFFF");
            l.BorderWidth = 2;
        }),
        ("Paper", l => l.Use(background: "#F4F1EA")),
    };

    /// <summary>A theme: the user's status messages, names, formats, text size, frame setup, graphs, modules, edges, and arrow and gear stay.</summary>
    private void Use(string? background = null, string? labels = null, string? low = null, string? medium = null, string? high = null,
        string? top = null, string? fps = null, string? border = null, string? controls = null)
    {
        var messages = (string[])_messages.Clone();
        var (arrow, gear, content) = (Arrow, Gear, SaveContent().ToList());
        Reset();
        foreach (var line in content)
        {
            var parts = line.Split('=', 2);
            Load(parts[0], parts[1]);
        }
        (Arrow, Gear) = (arrow, gear);
        messages.CopyTo(_messages, 0);
        void Set(LookColor what, string? hex)
        {
            if (hex is not null)
                this[what] = ParseColor(hex);
        }
        Set(LookColor.Background, background);
        Set(LookColor.GpuLabel, labels);
        Set(LookColor.RamLabel, labels);
        Set(LookColor.CpuLabel, labels);
        Set(LookColor.Low, low);
        Set(LookColor.Medium, medium);
        Set(LookColor.High, high);
        Set(LookColor.TopTemp, top);
        Set(LookColor.Fps, fps);
        Set(LookColor.Border, border);
        Set(LookColor.Arrow, controls);
        Set(LookColor.Gear, controls);
    }
}
