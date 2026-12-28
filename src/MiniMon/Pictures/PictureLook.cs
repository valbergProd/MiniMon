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
}

/// <summary>How the pictures of the hardware look, where a frame setup has them (see <see cref="GridItem.GpuPicture"/>). Which picture it is isn't part of the look: that's the PC's.</summary>
/// <param name="Size">In percent of the usual, and with the text's.</param>
/// <param name="Fill">They have their color up to the load, as a gauge does, and are gray above it.</param>
/// <param name="Strength">How much of the color they take, in percent.</param>
/// <param name="Released">Whether the GPU, RAM and CPU have theirs as well when they're released into windows of their own.</param>
internal readonly record struct PictureLook(int Size, PictureColor Color, bool Fill, int Strength, bool Released)
{
    public static readonly PictureLook Default = new(100, PictureColor.Temperature, true, 70, false);
    public const int MinSize = 20, MaxSize = 400, MinStrength = 20;

    /// <summary>The room a picture gets at 100%: it's as large as goes into this, so a card and a processor go together.</summary>
    public const int Width = 150, Height = 84;

    public string Save() => FormattableString.Invariant($"{Size}|{Color}|{Fill}|{Strength}|{Released}");

    public static PictureLook Parse(string value)
    {
        var parts = value.Split('|');
        int Number(int i, int least, int most, int standard) =>
            parts.Length > i && int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Clamp(n, least, most) : standard;
        return new PictureLook(Number(0, MinSize, MaxSize, 100),
            parts.Length > 1 && Enum.TryParse(parts[1], out PictureColor color) && Enum.IsDefined(color) ? color : PictureColor.Temperature,
            parts.Length <= 2 || !bool.TryParse(parts[2], out bool fill) || fill, Number(3, MinStrength, 100, Default.Strength), parts.Length > 4 && parts[4] == "True");
    }
}

/// <summary>A picture that's shown: which one, and its proportions.</summary>
internal readonly record struct ShownPicture(string Id, int Width, int Height)
{
    /// <summary>How large it is at 100%, if that isn't by the room all of them get: 1 for as many pixels as it has. The live motherboard needs more.</summary>
    public float Zoom { get; init; }

    /// <summary>How large it is where 100 percent is this many pixels.</summary>
    public Size At(float scale)
    {
        if (Width <= 0 || Height <= 0)
            return Size.Empty;
        double zoom = (Zoom > 0 ? Zoom : Math.Min(PictureLook.Width / (double)Width, PictureLook.Height / (double)Height)) * scale;
        return new Size(Math.Max(1, (int)Math.Round(Width * zoom)), Math.Max(1, (int)Math.Round(Height * zoom)));
    }
}

/// <summary>What draws the pictures, for a readout: that only knows where they go.</summary>
internal interface IPicturePainter
{
    void Paint(Graphics g, Rectangle area, ShownPicture shown, PictureLook look, Level level, int warmFrom, int hotAbove, Palette palette);
}

/// <summary>The pictures a readout has room for, and how large they're to be.</summary>
internal sealed record PictureSet(ShownPicture Gpu, ShownPicture Ram, ShownPicture Cpu, int Size)
{
    /// <summary>One that isn't there takes no room.</summary>
    public PerDrive<ShownPicture> Drives { get; init; }
    public ShownPicture Board { get; init; }

    /// <summary>The motherboard's is a live one (see <see cref="BoardLook"/>): the window draws that itself.</summary>
    public bool IsLive { get; init; }

    public ShownPicture this[PicturePart part] => part switch
    {
        PicturePart.Gpu => Gpu,
        PicturePart.Ram => Ram,
        PicturePart.Cpu => Cpu,
        PicturePart.Board => Board,
        _ => Drives[part - PicturePart.Drive1],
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

    public static Levels Of(Readings r)
    {
        static int? Whole(float? value) => value is float v && float.IsFinite(v) ? (int)MathF.Round(v) : null;
        return new(Whole(r.GpuTemp), Whole(r.GpuLoad), Whole(r.RamTemp), Whole(r.RamLoad), Whole(r.CpuTemp), Whole(r.CpuLoad))
        {
            Drives = PerDrive<Level>.Of(i => new(Whole(r.Drives[i].Temp), Whole(r.Drives[i].Full), IsDrive: true)),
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
}
