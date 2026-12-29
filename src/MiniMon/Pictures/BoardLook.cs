using System.Globalization;

namespace MiniMon;

/// <summary>What has a place of its own on the live motherboard: on its picture, or beside it. Saved by name.</summary>
internal enum BoardSpot { Cpu, Ram, Gpu, Drive1, Drive2, Drive3, Drive4, Chipset, Power, Network, Fans }

/// <summary>A place on the live motherboard. The board's upper left corner is at 0, 0, and it's 1000 wide; how high it is goes by its picture.</summary>
internal readonly record struct BoardPlace(int X, int Y, int Width, int Height)
{
    public const int Board = 1000;

    /// <summary>How far from the board something can be, and how small.</summary>
    public const int Around = 500, Least = 24;

    public Rectangle Area => new(X, Y, Width, Height);
    public Point Middle => new(X + Width / 2, Y + Height / 2);

    /// <summary>The nearest one that's still on the board, or close to it.</summary>
    public BoardPlace Within(int height)
    {
        int width = Math.Clamp(Width, Least, Board), tall = Math.Clamp(Height, Least, height);
        return new(Math.Clamp(X, -Around, Board + Around - width), Math.Clamp(Y, -Around / 2, height + Around / 2 - tall), width, tall);
    }

    public string Save() => FormattableString.Invariant($"{X}|{Y}|{Width}|{Height}");

    public static BoardPlace? Parse(string text)
    {
        var n = text.Split('|').Select(p => int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && Math.Abs(v) <= 5000 ? v : (int?)null).ToArray();
        return n is [int x, int y, int width and >= Least, int height and >= Least] ? new BoardPlace(x, y, width, height) : null;
    }
}

/// <summary>How the motherboard's picture looks where a frame setup has it: just as it is, or live, with the parts in their places on it (see <see cref="BoardMap"/>).</summary>
/// <param name="Live">The parts are on it, each with its readings, and lines between them.</param>
/// <param name="Moves">Dots run along the lines, and the fans turn.</param>
/// <param name="Light">How light the board itself is, in percent: a darker one steps back behind what's on it.</param>
/// <param name="Hidden">What isn't shown, a bit for each <see cref="BoardSpot"/>.</param>
/// <param name="Text">How large the readings and the other texts on it are, in percent of what they are by themselves.</param>
/// <param name="Parts">How large the parts and the fans are, in percent of the places they have.</param>
/// <param name="Shakes">A part shakes for a second when it gets to the next level: from low to medium, or from medium to high.</param>
internal readonly record struct BoardLook(bool Live, bool Moves, int Light, int Hidden, int Text = 100, int Parts = 100, bool Shakes = false)
{
    public static readonly BoardLook Default = new(false, true, 62, 0);
    public const int MinLight = 20, MinSize = 50, MaxSize = 300;

    public bool Shows(BoardSpot spot) => (Hidden >> (int)spot & 1) == 0;

    public BoardLook With(BoardSpot spot, bool shown) => this with { Hidden = shown ? Hidden & ~(1 << (int)spot) : Hidden | 1 << (int)spot };

    /// <summary>How many times larger the texts are than by themselves; and the parts.</summary>
    public float TextScale => Math.Clamp(Text, MinSize, MaxSize) / 100f;
    public float PartScale => Math.Clamp(Parts, MinSize, MaxSize) / 100f;

    /// <summary>What's new since 2.0 is only written if it's set: a look that has none of it stays as it was.</summary>
    public string Save()
    {
        var look = this;
        string more = (Text, Parts, Shakes) == (Default.Text, Default.Parts, Default.Shakes) ? "" : FormattableString.Invariant($"|{Text}|{Parts}|{Shakes}");
        return FormattableString.Invariant($"{Live}|{Moves}|{Light}|{string.Join(',', Enum.GetValues<BoardSpot>().Where(s => !look.Shows(s)))}") + more;
    }

    public static BoardLook Parse(string value)
    {
        var parts = value.Split('|');
        string Part(int i) => parts.Length > i ? parts[i] : "";
        int hidden = Part(3).Split(',').Aggregate(0, (all, name) => Enum.TryParse(name, out BoardSpot spot) && Enum.IsDefined(spot) && !int.TryParse(name, out _) ? all | 1 << (int)spot : all);
        int Size(int i) => int.TryParse(Part(i), NumberStyles.Integer, CultureInfo.InvariantCulture, out int size) ? Math.Clamp(size, MinSize, MaxSize) : 100;
        return new BoardLook(Part(0) == "True", Part(1) != "False",
            int.TryParse(Part(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out int light) ? Math.Clamp(light, MinLight, 100) : Default.Light, hidden, Size(4), Size(5), Part(6) == "True");
    }
}

/// <summary>
/// What the motherboard's own sensors have told so far. They take a moment to start, so it's kept: then the live motherboard has
/// room for all of it right away the next time.
/// </summary>
/// <param name="Chipset">Whether it says how warm the chipset is; and <paramref name="Power"/>, the power stage.</param>
/// <param name="Fans">The fans that have been seen turning, by the names the sensors have.</param>
internal sealed record BoardSeen(bool Chipset, bool Power, string[] Fans)
{
    public static readonly BoardSeen Nothing = new(false, false, []);

    public string Save() => $"{Chipset}|{Power}|{string.Join(';', Fans)}";

    public static BoardSeen Parse(string value) => value.Split('|', 3) is [var chipset, var power, var fans]
        ? new(chipset == "True", power == "True", fans.Split(';', StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray()) : Nothing;

    public bool Equals(BoardSeen? other) => other is not null && Save() == other.Save();
    public override int GetHashCode() => Save().GetHashCode();
}
