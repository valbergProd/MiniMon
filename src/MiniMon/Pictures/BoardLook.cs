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
/// <param name="Photo">The motherboard's own picture is there, behind what's on it. Without it there are just the parts and the lines.</param>
internal readonly record struct BoardLook(bool Live, bool Moves, int Light, int Hidden, int Text = 100, int Parts = 100, bool Shakes = false, bool Photo = true)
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
        string more = (Text, Parts, Shakes, Photo) == (Default.Text, Default.Parts, Default.Shakes, Default.Photo) ? "" : FormattableString.Invariant($"|{Text}|{Parts}|{Shakes}") + (Photo ? "" : "|False");
        return FormattableString.Invariant($"{Live}|{Moves}|{Light}|{string.Join(',', Enum.GetValues<BoardSpot>().Where(s => !look.Shows(s)))}") + more;
    }

    public static BoardLook Parse(string value)
    {
        var parts = value.Split('|');
        string Part(int i) => parts.Length > i ? parts[i] : "";
        int hidden = Part(3).Split(',').Aggregate(0, (all, name) => Enum.TryParse(name, out BoardSpot spot) && Enum.IsDefined(spot) && !int.TryParse(name, out _) ? all | 1 << (int)spot : all);
        int Size(int i) => int.TryParse(Part(i), NumberStyles.Integer, CultureInfo.InvariantCulture, out int size) ? Math.Clamp(size, MinSize, MaxSize) : 100;
        return new BoardLook(Part(0) == "True", Part(1) != "False",
            int.TryParse(Part(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out int light) ? Math.Clamp(light, MinLight, 100) : Default.Light, hidden, Size(4), Size(5), Part(6) == "True", Part(7) != "False");
    }
}

/// <summary>
/// How one text on the live motherboard differs from the others, or all of them from the window's own. Whatever is null is as the others
/// have it, and those as the window does.
/// </summary>
/// <param name="Size">In percent of the size the texts on the board have.</param>
/// <param name="Color">Null: the color of its temperature, or what else it shows.</param>
/// <param name="Outline">A line around the letters, px at 100% scaling; 0 for none.</param>
/// <param name="OutlineColor">Null: dark around light text, and light around dark.</param>
/// <param name="Back">How much of what's behind it its background hides, in percent; 0 for no background at all.</param>
/// <param name="BackColor">Null: the window's.</param>
internal readonly record struct BoardText(string? Font, bool? Bold, bool? Italic, int Size, Color? Color, int? Outline, Color? OutlineColor, int? Back, Color? BackColor)
{
    public static readonly BoardText Default = new(null, null, null, 100, null, null, null, null, null);
    public const int MinSize = 50, MaxSize = 300, MaxOutline = 12, StandardBack = 83;

    public string Save()
    {
        static string Hex(Color? color) => color is Color c ? Look.ToHex(c) : "";
        return FormattableString.Invariant($"{Font}|{Bold}|{Italic}|{Size}|{Hex(Color)}|{Outline}|{Hex(OutlineColor)}|{Back}|{Hex(BackColor)}");
    }

    public static BoardText Parse(string value)
    {
        var parts = value.Split('|');
        string Part(int i) => parts.Length > i ? parts[i].Trim() : "";
        static bool? Flag(string text) => text == "True" ? true : text == "False" ? false : null;
        static int? Whole(string text, int min, int max) => int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? Math.Clamp(v, min, max) : null;
        return new BoardText(Part(0).Length > 0 ? Look.Cut(Part(0), 64) : null, Flag(Part(1)), Flag(Part(2)), Whole(Part(3), MinSize, MaxSize) ?? 100, Look.ParseColor(Part(4)),
            Whole(Part(5), 0, MaxOutline), Look.ParseColor(Part(6)), Whole(Part(7), 0, 100), Look.ParseColor(Part(8)));
    }

    /// <summary>This one, and where it says nothing, what another does.</summary>
    public BoardText Over(BoardText rest) => new(Font ?? rest.Font, Bold ?? rest.Bold, Italic ?? rest.Italic, Size, Color ?? rest.Color, Outline ?? rest.Outline, OutlineColor ?? rest.OutlineColor, Back ?? rest.Back, BackColor ?? rest.BackColor);
}

/// <summary>
/// How the texts on the live motherboard look: all of them, and each that has something of its own. Never changed, only replaced, so two of
/// them are the same when they say the same.
/// </summary>
internal sealed class BoardTexts : IEquatable<BoardTexts>
{
    /// <summary>What all of them are saved as; each of the others as its <see cref="BoardSpot"/>.</summary>
    public const string All = "All";

    public static readonly BoardTexts None = new(new SortedDictionary<string, BoardText>(StringComparer.Ordinal));

    private readonly SortedDictionary<string, BoardText> _own;
    private readonly string _saved;

    private BoardTexts(SortedDictionary<string, BoardText> own) => (_own, _saved) = (own, string.Join(';', own.Select(o => $"{o.Key}={o.Value.Save()}")));

    private static string KeyOf(BoardSpot? spot) => spot?.ToString() ?? All;

    /// <summary>What one has of its own; null is all of them.</summary>
    public BoardText OwnOf(BoardSpot? spot) => _own.TryGetValue(KeyOf(spot), out var own) ? own : BoardText.Default;

    /// <summary>What one looks like: its own way, and for the rest as all of them. Its size is in percent of theirs.</summary>
    public BoardText Of(BoardSpot spot) => OwnOf(spot).Over(OwnOf(null));

    public BoardTexts With(BoardSpot? spot, BoardText text)
    {
        var own = new SortedDictionary<string, BoardText>(_own, StringComparer.Ordinal);
        if (text == BoardText.Default)
            own.Remove(KeyOf(spot));
        else
            own[KeyOf(spot)] = text;
        return new BoardTexts(own);
    }

    /// <summary>One of them as it was saved, by what it's saved as. Something else is left out.</summary>
    public BoardTexts With(string key, string value) =>
        key == All ? With(null, BoardText.Parse(value)) : Enum.TryParse<BoardSpot>(key, out var spot) && Enum.IsDefined(spot) && !int.TryParse(key, out _) ? With(spot, BoardText.Parse(value)) : this;

    public IEnumerable<(string Key, string Value)> Save() => _own.Select(o => (o.Key, o.Value.Save()));

    public bool Equals(BoardTexts? other) => other is not null && other._saved == _saved;
    public static bool operator ==(BoardTexts? a, BoardTexts? b) => a is null ? b is null : a.Equals(b);
    public static bool operator !=(BoardTexts? a, BoardTexts? b) => !(a == b);
    public override bool Equals(object? other) => Equals(other as BoardTexts);
    public override int GetHashCode() => _saved.GetHashCode();
    public override string ToString() => _saved;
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
