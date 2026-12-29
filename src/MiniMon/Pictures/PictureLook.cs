using System.Globalization;

namespace MiniMon;

/// <summary>The parts that can have a picture. Not every PC has all of them.</summary>
internal enum PicturePart { Gpu, Ram, Cpu, Drive1, Drive2, Drive3, Drive4, Board }

/// <summary>What the pictures of the hardware get their color from.</summary>
internal enum PictureColor
{
    /// <summary>The temperature; the load where there's none.</summary>
    Temperature,
    /// <summary>The load; memory and drives by how full they are.</summary>
    Load,
    /// <summary>Nothing: they're as they are.</summary>
    None,
    /// <summary>One color, whatever they show (<see cref="PictureLook.Tint"/>).</summary>
    Fixed,
}

/// <summary>What stands for a part of the PC.</summary>
internal enum PictureShape
{
    /// <summary>Its picture.</summary>
    Flat,
    /// <summary>A model in 3D that can be turned (see <see cref="ModelMaker"/>).</summary>
    Model,
    /// <summary>Its picture, but as thick as the thing is, so that can be turned, too.</summary>
    Solid,
}

/// <summary>How the pictures of the hardware look, where a frame setup has them (see <see cref="GridItem.GpuPicture"/>): all of them, or one that has a look of its own (<see cref="Look.PictureOf"/>). Which picture it is isn't part of the look: that's the PC's.</summary>
/// <param name="Size">In percent of the usual, and with the text's.</param>
/// <param name="Fill">They have their color up to the load, as a gauge does, and are gray above it. Something in 3D has <see cref="FillModel"/> for that.</param>
/// <param name="Strength">How much of the color they take, in percent.</param>
/// <param name="Released">Whether the GPU, RAM and CPU take theirs along when they're released into windows of their own.</param>
internal readonly record struct PictureLook(int Size, PictureColor Color, bool Fill, int Strength, bool Released)
{
    public static readonly PictureLook Default = new(100, PictureColor.Temperature, true, 70, false);
    public const int MinSize = 20, MaxSize = 400, MinStrength = 20;

    public const int MaxOutline = 12, MaxGlow = 40, MaxSpeed = 60;

    /// <summary>The room a picture gets at 100%: it's as large as goes into this, so a card and a processor go together. What turns needs more.</summary>
    public const int Width = 150, Height = 84, ModelHeight = 112;

    /// <summary>The one color, for <see cref="PictureColor.Fixed"/>.</summary>
    public Color? Tint { get; init; }

    /// <summary>A line around its shape, this many pixels wide at the standard size; 0 for none.</summary>
    public int Outline { get; init; }

    /// <summary>Null: the color of what it shows, as the picture has it.</summary>
    public Color? OutlineColor { get; init; }

    /// <summary>It goes from cool to hot with the load instead, whatever the picture itself shows.</summary>
    public bool OutlineByLoad { get; init; }

    /// <summary>How far it shines, in pixels at the standard size; 0 for not at all. With an outline, it begins outside that.</summary>
    public int Glow { get; init; }

    /// <summary>How bright that is, in percent.</summary>
    public int GlowStrength { get; init; } = 70;

    /// <summary>Null as with <see cref="OutlineColor"/>.</summary>
    public Color? GlowColor { get; init; }

    /// <summary>As <see cref="OutlineByLoad"/>.</summary>
    public bool GlowByLoad { get; init; }

    public PictureShape Shape { get; init; }

    /// <summary>What <see cref="PictureLook(int, PictureColor, bool, int, bool)"/> has as Fill, for something in 3D. Usually all of it is in color: turned any way, it doesn't read as a gauge, and one with little to do would be gray.</summary>
    public bool FillModel { get; init; }

    /// <summary>What it's seen from, in degrees: turned about its own upright axis, and that leaning towards the viewer or to a side.</summary>
    public int Turn { get; init; } = -28;
    public int Tilt { get; init; } = 14;
    public int Roll { get; init; }

    /// <summary>How fast it spins about that axis, in turns a minute; below 0 the other way around.</summary>
    public int Speed { get; init; } = 6;

    /// <summary>It spins faster the more its part has to do: at <see cref="LoadSpeed"/> with a load of 100%, and at a tenth of that with none.</summary>
    public bool ByLoad { get; init; }

    /// <summary>As <see cref="Speed"/>, which it stands in for then.</summary>
    public int LoadSpeed { get; init; } = 30;

    /// <summary>The one of the two that counts.</summary>
    public int TopSpeed => ByLoad ? LoadSpeed : Speed;

    /// <summary>It tumbles instead, in directions and at speeds that change by chance (see <see cref="ModelSpin"/>).</summary>
    public bool Random { get; init; }

    public bool Moves => Shape != PictureShape.Flat && (Random || TopSpeed != 0);

    /// <summary>What's kept free around it for its outline and glow, in pixels at the standard size. The last of a glow is hardly there: it may shine on what's next to it.</summary>
    public float Around => Outline + Glow * 0.7f;

    public string Save()
    {
        static string Hex(Color? color) => color is Color c ? Look.ToHex(c) : "";
        string first = FormattableString.Invariant($"{Size}|{Color}|{Fill}|{Strength}|{Released}");
        return this == new PictureLook(Size, Color, Fill, Strength, Released) ? first
            : first + FormattableString.Invariant($"|{Hex(Tint)}|{Outline}|{Hex(OutlineColor)}|{Glow}|{GlowStrength}|{Hex(GlowColor)}|{Shape}|{Turn}|{Tilt}|{Roll}|{Speed}|{Random}|{ByLoad}|{LoadSpeed}|{FillModel}|{OutlineByLoad}|{GlowByLoad}");
    }

    public static PictureLook Parse(string value)
    {
        var parts = value.Split('|');
        int Number(int i, int least, int most, int standard) =>
            parts.Length > i && int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Clamp(n, least, most) : standard;
        Color? Hex(int i) => parts.Length > i ? Look.ParseColor(parts[i]) : null;
        return new PictureLook(Number(0, MinSize, MaxSize, 100),
            parts.Length > 1 && Enum.TryParse(parts[1], out PictureColor color) && Enum.IsDefined(color) ? color : PictureColor.Temperature,
            parts.Length <= 2 || !bool.TryParse(parts[2], out bool fill) || fill, Number(3, MinStrength, 100, Default.Strength), parts.Length > 4 && parts[4] == "True")
        {
            Tint = Hex(5),
            Outline = Number(6, 0, MaxOutline, 0),
            OutlineColor = Hex(7),
            Glow = Number(8, 0, MaxGlow, 0),
            GlowStrength = Number(9, 1, 100, Default.GlowStrength),
            GlowColor = Hex(10),
            Shape = parts.Length > 11 && Enum.TryParse(parts[11], out PictureShape shape) && Enum.IsDefined(shape) ? shape : PictureShape.Flat,
            Turn = Number(12, -180, 180, Default.Turn),
            Tilt = Number(13, -90, 90, Default.Tilt),
            Roll = Number(14, -180, 180, 0),
            Speed = Number(15, -MaxSpeed, MaxSpeed, Default.Speed),
            Random = parts.Length > 16 && parts[16] == "True",
            ByLoad = parts.Length > 17 && parts[17] == "True",
            LoadSpeed = Number(18, -MaxSpeed, MaxSpeed, Default.LoadSpeed),
            FillModel = parts.Length > 19 && parts[19] == "True",
            OutlineByLoad = parts.Length > 20 && parts[20] == "True",
            GlowByLoad = parts.Length > 21 && parts[21] == "True",
        };
    }
}

/// <summary>A picture that's shown: which one, and its proportions.</summary>
internal readonly record struct ShownPicture(string Id, int Width, int Height)
{
    /// <summary>How large it is at 100%, if that isn't by the room all of them get: 1 for as many pixels as it has. The live motherboard needs more.</summary>
    public float Zoom { get; init; }

    /// <summary>Its own size in percent; 0 if it has the one of all (<see cref="PictureSet.Size"/>).</summary>
    public int Percent { get; init; }

    /// <summary>What's kept free around it, as <see cref="PictureLook.Around"/>.</summary>
    public float Around { get; init; }

    /// <summary>It's something in 3D: the proportions are those of the room it turns in.</summary>
    public bool IsModel { get; init; }

    /// <summary>How large it is where 100 percent is this many pixels.</summary>
    public Size At(float scale)
    {
        if (Width <= 0 || Height <= 0)
            return Size.Empty;
        double zoom = (Zoom > 0 ? Zoom : Math.Min(PictureLook.Width / (double)Width, (IsModel ? PictureLook.ModelHeight : PictureLook.Height) / (double)Height)) * scale;
        return new Size(Math.Max(1, (int)Math.Round(Width * zoom)), Math.Max(1, (int)Math.Round(Height * zoom)));
    }
}

/// <summary>A picture in its place, and all that it looks like now.</summary>
/// <param name="Area">Without the room around it.</param>
/// <param name="Scale">How many pixels on the screen one at the standard size is.</param>
internal sealed record PictureNow(PicturePart Part, Rectangle Area, ShownPicture Shown, PictureLook Look, Level Level, float Scale, int WarmFrom, int HotAbove, Palette Palette)
{
    /// <summary>How much the part has to do, in percent, for an outline or a glow that goes by that (see <see cref="Levels.Busy"/>).</summary>
    public int? Busy { get; init; }
}

/// <summary>What draws the pictures, for a readout: that only knows where they go.</summary>
internal interface IPicturePainter
{
    void Paint(Graphics g, Rectangle area, ShownPicture shown, PictureLook look, Level level, int warmFrom, int hotAbove, Palette palette);

    /// <summary>Its outline and its glow, which go below it, and below the pictures next to it.</summary>
    void PaintAround(Graphics g, PictureNow now);

    /// <summary>Something in 3D, with what's around it.</summary>
    void PaintModel(Graphics g, PictureNow now);

    /// <summary>
    /// A piece of a picture at the size it's shown in, as <see cref="Paint"/> draws it where the picture has its color, and where it hasn't,
    /// which is above <c>Edge</c> (in rows from the picture's upper edge). The colors are multiplied by alpha. Null if it can't be had.
    /// </summary>
    (int[] Full, int[] Idle, float Edge)? Pieces(Size size, ShownPicture shown, Rectangle piece, PictureLook look, Level level, int warmFrom, int hotAbove, Palette palette) => null;
}

/// <summary>The pictures a readout has room for, and how large they're to be.</summary>
internal sealed record PictureSet(ShownPicture Gpu, ShownPicture Ram, ShownPicture Cpu, int Size)
{
    /// <summary>One that isn't there takes no room.</summary>
    public PerDrive<ShownPicture> Drives { get; init; }
    public ShownPicture Board { get; init; }

    /// <summary>The motherboard's is a live one (see <see cref="BoardLook"/>): the window draws that itself.</summary>
    public bool IsLive { get; init; }

    /// <summary>None is larger than this, in percent.</summary>
    public int Most { get; init; } = int.MaxValue;

    /// <summary>How large a part's picture is where 100 percent is this many pixels, with the room around it. Empty if there's none.</summary>
    public Size RoomFor(PicturePart part, float scale)
    {
        var its = this[part];
        var size = its.At(scale * Math.Min(its.Percent > 0 ? its.Percent : Size, Most) / 100);
        return size.IsEmpty ? size : size + 2 * new Size(AroundOf(part, scale), AroundOf(part, scale));
    }

    /// <summary>That room, on each side.</summary>
    public int AroundOf(PicturePart part, float scale) => (int)MathF.Ceiling(this[part].Around * scale);

    public ShownPicture this[PicturePart part] => part switch
    {
        PicturePart.Gpu => Gpu,
        PicturePart.Ram => Ram,
        PicturePart.Cpu => Cpu,
        PicturePart.Board => Board,
        _ => Drives[part - PicturePart.Drive1],
    };

    public static GridItem ItemOf(PicturePart part) => part switch
    {
        PicturePart.Gpu => GridItem.GpuPicture,
        PicturePart.Ram => GridItem.RamPicture,
        PicturePart.Cpu => GridItem.CpuPicture,
        PicturePart.Board => GridItem.BoardPicture,
        _ => MiniMon.Drives.At(GridItem.Drive1Picture, part - PicturePart.Drive1),
    };

    public static PicturePart? PartOf(GridItem item) => MiniMon.Drives.Kind(item) switch
    {
        GridItem.GpuPicture => PicturePart.Gpu,
        GridItem.RamPicture => PicturePart.Ram,
        GridItem.CpuPicture => PicturePart.Cpu,
        GridItem.Drive1Picture => PicturePart.Drive1 + MiniMon.Drives.Of(item),
        GridItem.BoardPicture => PicturePart.Board,
        _ => (PicturePart?)null,
    };
}

/// <summary>What one picture shows.</summary>
/// <param name="Temp">In °C; null if it isn't known.</param>
/// <param name="Load">In percent; how full it is, if it's something that gets full.</param>
/// <param name="IsDrive">Then it's colored as drives are (see <see cref="View.Fullness"/>).</param>
internal readonly record struct Level(int? Temp, int? Load, bool IsDrive = false);

/// <summary>What the pictures show: temperatures in °C and loads in percent, whole ones, so they're only drawn again when it can be seen.</summary>
internal readonly record struct Levels(int? GpuTemp, int? GpuLoad, int? RamTemp, int? RamLoad, int? CpuTemp, int? CpuLoad)
{
    public PerDrive<Level> Drives { get; init; }

    /// <summary>How much of the time each drive is busy.</summary>
    public PerDrive<int?> Activity { get; init; }

    public static Levels Of(Readings r)
    {
        static int? Whole(float? value) => value is float v && float.IsFinite(v) ? (int)MathF.Round(v) : null;
        return new(Whole(r.GpuTemp), Whole(r.GpuLoad), Whole(r.RamTemp), Whole(r.RamLoad), Whole(r.CpuTemp), Whole(r.CpuLoad))
        {
            Drives = PerDrive<Level>.Of(i => new(Whole(r.Drives[i].Temp), Whole(r.Drives[i].Full), IsDrive: true)),
            Activity = PerDrive<int?>.Of(i => Whole(r.Drives[i].Load)),
        };
    }

    public Level this[PicturePart part] => part switch
    {
        PicturePart.Gpu => new(GpuTemp, GpuLoad),
        PicturePart.Ram => new(RamTemp, RamLoad),
        PicturePart.Cpu => new(CpuTemp, CpuLoad),
        PicturePart.Board => default, // it doesn't say
        _ => Drives[part - PicturePart.Drive1],
    };

    /// <summary>The same for something in 3D: there the motherboard goes by what's on it, the hotter and the busier of processor and graphics card.</summary>
    public Level Of(PicturePart part, bool isModel)
    {
        return part == PicturePart.Board && isModel ? new(More(CpuTemp, GpuTemp), More(CpuLoad, GpuLoad)) : this[part];
    }

    private static int? More(int? a, int? b) => a is int one && b is int other ? Math.Max(one, other) : a ?? b;

    /// <summary>How much a part has to do, in percent: the memory by how full it is, a drive by its activity, the motherboard by the busier of processor and graphics card.</summary>
    public int? Busy(PicturePart part) => part switch
    {
        PicturePart.Board => More(CpuLoad, GpuLoad),
        >= PicturePart.Drive1 and < PicturePart.Board => Activity[part - PicturePart.Drive1],
        _ => this[part].Load,
    };
}
