namespace MiniMon;

/// <summary>What there is on a live motherboard besides the hardware itself.</summary>
/// <param name="Chipset">Whether it says how warm the chipset is; and <paramref name="Power"/>, the power stage.</param>
/// <param name="Fans">How many fans are shown.</param>
internal readonly record struct BoardHas(bool Chipset, bool Power, int Fans)
{
    /// <summary>More of them would be too small to read.</summary>
    public const int MostFans = 8;
}

/// <summary>What's where on a live motherboard: the picture it is, and a place for everything that's shown.</summary>
/// <param name="Picture">The motherboard's.</param>
/// <param name="Family">Its size, as its drawing has it (<see cref="HardwareParts.Atx"/> and so on).</param>
internal sealed record BoardPlan(ShownPicture Picture, string Family, IReadOnlyDictionary<BoardSpot, BoardPlace> Places)
{
    /// <summary>How many pixels one of the plan's is at 100%, on a screen without scaling.</summary>
    public const float Zoom = 0.46f;

    /// <summary>How high the board is, if it's 1000 wide.</summary>
    public static int HeightOf(ShownPicture picture) => picture.Width <= 0 ? BoardPlace.Board : Math.Max(200, (int)Math.Round(BoardPlace.Board * (double)picture.Height / picture.Width));

    public int Height => HeightOf(Picture);

    public bool IsDrawn => IsDrawing(Picture);
    private static bool IsDrawing(ShownPicture picture) => !PictureStore.IsId(picture.Id);

    /// <summary>What's shown of it, if that isn't just all there is.</summary>
    public Rectangle? View { get; init; }

    /// <summary>
    /// How many times larger than usual the texts of what's beside the board are. Nothing else is larger for them, and nothing moves: there's
    /// just that much more room beside the board, so they can be read whole there.
    /// </summary>
    public IReadOnlyDictionary<BoardSpot, float> Larger { get; init; } = new Dictionary<BoardSpot, float>();

    /// <summary>How many fans its column is for.</summary>
    public int FanCount { get; init; } = 1;

    /// <summary>All of it: the board, and what's beside it.</summary>
    public Rectangle Canvas
    {
        get
        {
            if (View is Rectangle view)
                return view;
            const int edge = 12, text = 62, wide = 250;
            var all = new Rectangle(0, 0, BoardPlace.Board, Height);
            foreach (var (spot, place) in Places)
            {
                var its = place.Area;
                float larger = Math.Max(1, Larger.GetValueOrDefault(spot, 1)), more = larger - 1;
                if (spot == BoardSpot.Network)
                {
                    // Its numbers grow away from the board, whichever side of it they're on (see BoardMap).
                    int reach = (int)Math.Ceiling(its.Width * 0.6f * more);
                    its = place.Middle.X < 0 ? Rectangle.FromLTRB(its.Left - reach, its.Top, its.Right, its.Bottom) : place.Middle.X > BoardPlace.Board ? Rectangle.FromLTRB(its.Left, its.Top, its.Right + reach, its.Bottom) : its;
                }
                else if (spot == BoardSpot.Fans)
                {
                    // Below a fan, its texts are around its middle; with little room they're beside it, and begin there.
                    bool below = its.Height < its.Width || its.Height / Math.Max(1, FanCount) >= 125;
                    int reach = (int)Math.Ceiling(its.Width * more * (below ? 0.5f : 1));
                    its = Rectangle.FromLTRB(its.Left - (below ? reach : 0), its.Top, its.Right + reach, its.Bottom + (below ? (int)(66 * more) : 0));
                }
                // Beside the board its text needs room, too.
                else if (!all.Contains(its))
                    its = Rectangle.FromLTRB(Math.Min(its.Left, place.Middle.X - (int)(wide * larger) / 2), its.Top, Math.Max(its.Right, place.Middle.X + (int)(wide * larger) / 2), its.Bottom + (int)(text * larger));
                all = Rectangle.Union(all, its);
            }
            all.Inflate(edge, edge);
            return all;
        }
    }

    /// <summary>The whole of it as a picture among others: that's what a readout makes room for.</summary>
    public ShownPicture Shown => new($"live {Picture.Id} {Canvas}", Canvas.Width, Canvas.Height) { Zoom = Zoom };

    /// <summary>What two plans have to have in common for everything to be in the same place.</summary>
    public string Key => $"{Picture.Id} {Family} {View} {Canvas} {string.Join(' ', Places.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value.Save()}"))}";

    // ---- making one ------------------------------------------------------------------------

    /// <param name="parts">What's in the PC.</param>
    /// <param name="own">Where the user has put something, on this picture.</param>
    /// <param name="texts">How many times larger than usual the text of each is, if that's not just as the look says for all of them.</param>
    public static BoardPlan Of(ShownPicture picture, string family, IReadOnlyList<HardwarePart> parts, BoardHas has, BoardLook look, Func<BoardSpot, BoardPlace?>? own = null, Func<BoardSpot, float>? texts = null)
    {
        int height = HeightOf(picture);
        var there = SpotsOf(parts, has).Where(look.Shows).ToList();
        var standard = Standard(picture, family, parts, has with { Fans = look.Shows(BoardSpot.Fans) ? has.Fans : 0 }, look.PartScale);
        // Limit saved places at their original size. The canvas grows to fit the scaled places, including those beside the board.
        BoardPlace PlaceOf(BoardSpot spot) => own?.Invoke(spot) is BoardPlace saved ? Sized(spot, saved.Within(height), look) : standard[spot];
        return new BoardPlan(picture, family, there.ToDictionary(s => s, PlaceOf))
        {
            Larger = there.ToDictionary(s => s, s => Math.Max(1, texts?.Invoke(s) ?? look.TextScale)),
            FanCount = Math.Max(1, look.Shows(BoardSpot.Fans) ? has.Fans : 1),
        };
    }

    /// <summary>
    /// How many times larger something is than the place it has: a part as the parts are, and the fans with them. What's only a text keeps
    /// its place: larger texts make nothing else larger, and nothing moves to make room for them.
    /// </summary>
    public static float ScaleOf(BoardSpot spot, BoardLook look) => spot is BoardSpot.Chipset or BoardSpot.Power or BoardSpot.Network ? 1 : look.PartScale;

    /// <summary>A place the user has chosen, as large as the look makes it: around its middle.</summary>
    public static BoardPlace Sized(BoardSpot spot, BoardPlace place, BoardLook look) => Around(place, ScaleOf(spot, look));

    /// <summary>The other way around: the place to keep for one that's seen this large.</summary>
    public static BoardPlace Unsized(BoardSpot spot, BoardPlace place, BoardLook look) => Around(place, 1 / ScaleOf(spot, look));

    private static BoardPlace Around(BoardPlace place, float scale)
    {
        if (scale == 1)
            return place;
        int width = Math.Max(BoardPlace.Least, (int)Math.Round(place.Width * scale)), height = Math.Max(BoardPlace.Least, (int)Math.Round(place.Height * scale));
        return new((int)Math.Round(place.X + (place.Width - width) / 2.0), (int)Math.Round(place.Y + (place.Height - height) / 2.0), width, height);
    }

    /// <summary>What there is to show.</summary>
    public static IEnumerable<BoardSpot> SpotsOf(IReadOnlyList<HardwarePart> parts, BoardHas has) => Enum.GetValues<BoardSpot>().Where(s => s switch
    {
        BoardSpot.Cpu or BoardSpot.Ram or BoardSpot.Gpu => true,
        BoardSpot.Chipset => has.Chipset,
        BoardSpot.Power => has.Power,
        BoardSpot.Network => true,
        BoardSpot.Fans => has.Fans > 0,
        _ => parts.Any(p => p.Part == PartOf(s)),
    });

    /// <summary>Which of the parts that have a picture it is.</summary>
    public static PicturePart? PartOf(BoardSpot spot) => spot switch
    {
        BoardSpot.Cpu => PicturePart.Cpu,
        BoardSpot.Ram => PicturePart.Ram,
        BoardSpot.Gpu => PicturePart.Gpu,
        >= BoardSpot.Drive1 and <= BoardSpot.Drive4 => PicturePart.Drive1 + (spot - BoardSpot.Drive1),
        _ => null,
    };

    /// <summary>
    /// Whether a photo can be a live motherboard: taken straight from above, or nothing would be where it belongs. Then
    /// the board fills it, up to the corners; and it has the shape of one.
    /// </summary>
    public static bool IsFromAbove(Pixels photo)
    {
        double shape = photo.Width / (double)photo.Height;
        if (shape is < 0.7 or > 1.15)
            return false;
        int solid = 0;
        foreach (int pixel in photo.Data)
            if (pixel >>> 24 > 128)
                solid++;
        return solid > 0.88 * photo.Data.Length;
    }

    // ---- where everything is, unless the user says otherwise -------------------------------

    /// <summary>
    /// Boards of a kind have the same things in about the same places: how large they are, where the slots for cards are and where the sockets at the
    /// back are is laid down for all of them, so what goes in between is alike, too. Measured on photos of some, and MiniMon's own drawings.
    /// </summary>
    /// <param name="larger">How many times larger the parts are than they are by themselves.</param>
    private static Dictionary<BoardSpot, BoardPlace> Standard(ShownPicture picture, string family, IReadOnlyList<HardwarePart> parts, BoardHas has, float larger = 1)
    {
        int height = HeightOf(picture);
        bool drawn = IsDrawing(picture), small = family == HardwareParts.MiniItx, low = height < 1100;
        bool builtIn = parts.FirstOrDefault(p => p.Part == PicturePart.Gpu) is { Kind: PictureKind.Processor };
        // SSDs that go flat onto the board, in the order their slots are filled.
        BoardPlace[] slots;
        var at = new Dictionary<BoardSpot, BoardPlace>();
        if (small)
        {
            at[BoardSpot.Cpu] = drawn ? new(343, 254, 264, 264) : new(330, 270, 215, 255);
            at[BoardSpot.Ram] = drawn ? new(690, 47, 100, 575) : new(790, 90, 118, 720);
            at[BoardSpot.Gpu] = new(90, 775, 640, 215);
            at[BoardSpot.Chipset] = drawn ? new(756, 694, 164, 164) : new(760, 840, 210, 110);
            at[BoardSpot.Power] = new(20, 250, 160, 150);
            slots = [new(240, 662, 420, 92), new(240, builtIn ? 790 : 560, 420, 92)]; // without a card there's room where that would be
        }
        else
        {
            at[BoardSpot.Cpu] = drawn ? new(342, 235, 240, 240) : new(463, 294, 157, 190);
            at[BoardSpot.Ram] = drawn ? new(655, 42, 160, 525) : new(745, 132, 132, 537);
            at[BoardSpot.Gpu] = drawn ? new(120, 716, 560, 236) : low ? new(48, 725, 572, 235) : new(48, 744, 572, 280);
            at[BoardSpot.Chipset] = drawn ? low ? new(702, 692, 207, 207) : new(702, 772, 207, 207) : low ? new(683, 730, 190, 150) : new(683, 788, 190, 170);
            at[BoardSpot.Power] = drawn ? new(18, 250, 172, 150) : new(58, 305, 200, 150);
            slots = drawn ? [new(220, 614, 412, 72), low ? new(692, 915, 286, 66) : new(220, 1034, 412, 66), new(650, 1040, 310, 66)]
                : low ? [new(190, 623, 301, 82), new(630, 905, 301, 78)] : [new(190, 623, 301, 82), new(557, 1028, 301, 82), new(200, 1090, 301, 82)];
        }
        // What's on the board is larger around its middle, if the parts are to be.
        at[BoardSpot.Cpu] = Around(at[BoardSpot.Cpu], larger);
        at[BoardSpot.Ram] = Around(at[BoardSpot.Ram], larger);
        // Graphics that are part of the processor have no card: just their readings, below it.
        at[BoardSpot.Gpu] = builtIn ? new(at[BoardSpot.Cpu].Middle.X - 130, at[BoardSpot.Cpu].Area.Bottom + 34, 260, 56) : Around(at[BoardSpot.Gpu], larger);
        // The rest isn't on the board: hard disks and flat SSDs hang on a cable. They're at the right, from below.
        static int By(int size, float scale) => (int)Math.Round(size * scale);
        const int right = BoardPlace.Board + 34;
        int text = 66, wide = By(190, larger), below = height, next = 0;
        for (var spot = BoardSpot.Drive1; spot <= BoardSpot.Drive4; spot++)
        {
            if (parts.FirstOrDefault(p => p.Part == PartOf(spot)) is not { } drive)
                continue;
            if (drive.Family == DriveModels.Stick && next < slots.Length)
            {
                at[spot] = Around(slots[next++], larger);
                continue;
            }
            var size = drive.Family is DriveModels.HardDisk or DriveModels.SmallDisk ? new Size(112, 160) : drive.Family == DriveModels.Stick ? new Size(190, 56) : new Size(150, 106);
            size = new Size(By(size.Width, larger), By(size.Height, larger));
            below -= size.Height + text;
            at[spot] = new(right + (wide - size.Width) / 2, below, size.Width, size.Height);
        }
        at[BoardSpot.Network] = new(-232, 150, 220, 150);
        // A column at the right, as tall as its fans need; if there's too little room above the drives, it's beside those.
        int least = By(90, larger), fans = Math.Max(1, has.Fans), column = right;
        if (below - 8 < fans * least)
            (column, below) = (right + wide + 50, height);
        int each = Math.Clamp((below - 8) / fans, least, By(300, larger));
        at[BoardSpot.Fans] = new(column, 8, By(each < By(135, larger) ? 250 : 190, larger), each * fans); // with little room, their texts are beside them
        return at;
    }

    // ---- the lines between -----------------------------------------------------------------

    /// <summary>A line between two things that send each other something.</summary>
    /// <param name="Points">From the first to the second, with a corner at each in between.</param>
    public sealed record Wire(BoardSpot From, BoardSpot To, int Number, Point[] Points)
    {
        public double Length => Points.Zip(Points.Skip(1), (a, b) => (double)Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y)).Sum();
    }

    /// <summary>
    /// The lines: the processor has the memory, the graphics card and the nearest drives; the rest goes by way of the chipset,
    /// if that's shown. What's from the internet comes in at the sockets.
    /// </summary>
    /// <param name="height">The board's.</param>
    /// <param name="parts">Where everything is.</param>
    /// <param name="texts">And their texts: lines go around those of others, too, if they can. What's nothing but a text has its lines from there.</param>
    public static List<Wire> Wires(int height, IReadOnlyDictionary<BoardSpot, Rectangle> parts, IReadOnlyDictionary<BoardSpot, Rectangle> texts)
    {
        var wires = new List<Wire>();
        static bool IsText(BoardSpot spot) => spot is BoardSpot.Chipset or BoardSpot.Power;
        Rectangle Of(BoardSpot spot) => IsText(spot) && texts.TryGetValue(spot, out var its) ? its : parts[spot];
        void Lay(BoardSpot from, BoardSpot to, int number = 0)
        {
            if (parts.ContainsKey(from) && parts.ContainsKey(to)
                && Route(Of(from), Of(to), parts.Keys.Where(s => s != from && s != to).Select(Of).ToList(), texts.Where(t => !IsText(t.Key) && t.Key != to).Select(t => t.Value).ToList(), wires, height) is { } points)
                wires.Add(new Wire(from, to, number, points));
        }
        Lay(BoardSpot.Power, BoardSpot.Cpu);
        Lay(BoardSpot.Cpu, BoardSpot.Ram);
        Lay(BoardSpot.Cpu, BoardSpot.Ram, 1);
        // The longest one before those that can go another way.
        Lay(BoardSpot.Cpu, BoardSpot.Chipset);
        bool hub = parts.ContainsKey(BoardSpot.Cpu) && parts.ContainsKey(BoardSpot.Chipset);
        double Far(BoardSpot a, BoardSpot b) => Math.Sqrt(Math.Pow(parts[a].X + parts[a].Width / 2 - parts[b].X - parts[b].Width / 2, 2) + Math.Pow(parts[a].Y + parts[a].Height / 2 - parts[b].Y - parts[b].Height / 2, 2));
        var drives = parts.Keys.Where(s => s is >= BoardSpot.Drive1 and <= BoardSpot.Drive4).Order().ToList();
        BoardSpot From(BoardSpot drive) => hub && Far(BoardSpot.Chipset, drive) < Far(BoardSpot.Cpu, drive) || !parts.ContainsKey(BoardSpot.Cpu) ? BoardSpot.Chipset : BoardSpot.Cpu;
        // The short ones first: they have the least choice.
        foreach (var drive in drives.Where(d => From(d) == BoardSpot.Cpu))
            Lay(BoardSpot.Cpu, drive);
        Lay(BoardSpot.Cpu, BoardSpot.Gpu);
        foreach (var drive in drives.Where(d => From(d) == BoardSpot.Chipset))
            Lay(BoardSpot.Chipset, drive);
        return wires;
    }

    /// <summary>
    /// The best way from one place to another in straight lines: a short one with few corners, that crosses neither anything else nor another
    /// line. Null if they're on top of each other.
    /// </summary>
    internal static Point[]? Route(Rectangle a, Rectangle b, IReadOnlyList<Rectangle> others, IReadOnlyList<Rectangle> texts, IReadOnlyList<Wire> wires, int height)
    {
        const int near = 10, apart = 30; // from other things, and from other lines
        if (a.IntersectsWith(b))
            return null;
        double[] parts = [0.5, 0.35, 0.65, 0.2, 0.8, 0.1, 0.9];
        static int Between(int from, int to, double part) => (int)Math.Round(from + (to - from) * part);
        var lines = wires.SelectMany(w => w.Points.Zip(w.Points.Skip(1), (c, d) => Span(c, d))).ToList();
        // Beside the board there are no lines, but to what's there.
        const int edge = 6;
        var both = Rectangle.Union(a, b);
        var board = Rectangle.Union(both, Rectangle.FromLTRB(edge, edge, BoardPlace.Board - edge, Math.Max(height - edge, edge + 1)));
        Point[]? best = null;
        double least = double.MaxValue;
        void Try(params Point[] way)
        {
            double cost = 60 * (way.Length - 2);
            for (int i = 1; i < way.Length; i++)
            {
                if (way[i] == way[i - 1])
                    return;
                cost += Math.Abs(way[i - 1].X - way[i].X) + Math.Abs(way[i - 1].Y - way[i].Y);
                if (way[i].X < board.Left || way[i].X > board.Right || way[i].Y < board.Top || way[i].Y > board.Bottom)
                    cost += 1500;
            }
            for (int i = 1; i < way.Length && cost < least; i++)
            {
                var line = Span(way[i - 1], way[i]);
                var wide = Rectangle.Inflate(line, near, near);
                foreach (var other in others)
                    if (other.IntersectsWith(wide))
                        cost += 4000;
                foreach (var text in texts)
                    if (text.IntersectsWith(wide))
                        cost += 700;
                wide = Rectangle.Inflate(line, apart, apart);
                foreach (var other in lines)
                    if (other.IntersectsWith(wide))
                        cost += other.Width > other.Height == line.Width > line.Height ? 1200 : other.IntersectsWith(line) ? 900 : 0;
            }
            if (cost < least)
                (best, least) = (way, cost);
        }

        // Straight, where they're beside or above each other.
        var (left, right, top, bottom) = (Math.Max(a.Left, b.Left), Math.Min(a.Right, b.Right), Math.Max(a.Top, b.Top), Math.Min(a.Bottom, b.Bottom));
        bool isBelow = b.Top >= a.Bottom, isAbove = b.Bottom <= a.Top, isRight = b.Left >= a.Right, isLeft = b.Right <= a.Left;
        int fromY = isBelow ? a.Bottom : a.Top, toY = isBelow ? b.Top : b.Bottom, fromX = isRight ? a.Right : a.Left, toX = isRight ? b.Left : b.Right;
        foreach (double p in parts)
        {
            if (right - left >= 16 && (isBelow || isAbove))
                Try(new(Between(left, right, p), fromY), new(Between(left, right, p), toY));
            if (bottom - top >= 16 && (isRight || isLeft))
                Try(new(fromX, Between(top, bottom, p)), new(toX, Between(top, bottom, p)));
        }
        // Where a line turns: somewhere on the way, or right beside something else.
        List<int> Turns(int from, int to, IEnumerable<int> edges) => [.. parts.Select(p => Between(from, to, p)), .. edges.Where(e => e > Math.Min(from, to) + 8 && e < Math.Max(from, to) - 8).Distinct()];
        int[] edgesX = others.Concat(texts).SelectMany(o => new[] { o.Left - near - 4, o.Right + near + 4 }).ToArray(), edgesY = others.Concat(texts).SelectMany(o => new[] { o.Top - near - 4, o.Bottom + near + 4 }).ToArray();
        var (turnsX, turnsY) = (Turns(fromX, toX, edgesX), Turns(fromY, toY, edgesY));
        // Around what's in between: out at one side, and in again at the same side.
        const int detour = 220;
        int[] Beyond(int end, int by, int[] edges) => edges.Append(end + 40 * by).Where(e => (e - end) * by is > 16 and < detour).Distinct().ToArray();
        int[] rightOf = Beyond(both.Right, 1, edgesX), leftOf = Beyond(both.Left, -1, edgesX), under = Beyond(both.Bottom, 1, edgesY), over = Beyond(both.Top, -1, edgesY);
        foreach (double p in parts)
        {
            foreach (double q in parts)
            {
                int ax = Between(a.Left, a.Right, p), ay = Between(a.Top, a.Bottom, p), bx = Between(b.Left, b.Right, q), by = Between(b.Top, b.Bottom, q);
                if (isBelow || isAbove)
                {
                    // One corner.
                    if ((by > a.Bottom || by < a.Top) && (ax < b.Left || ax > b.Right))
                        Try(new(ax, by > a.Bottom ? a.Bottom : a.Top), new(ax, by), new(ax < b.Left ? b.Left : b.Right, by));
                    // Two.
                    foreach (int y in turnsY)
                        Try(new(ax, fromY), new(ax, y), new(bx, y), new(bx, toY));
                    foreach (int x in rightOf)
                        Try(new(a.Right, ay), new(x, ay), new(x, by), new(b.Right, by));
                    foreach (int x in leftOf)
                        Try(new(a.Left, ay), new(x, ay), new(x, by), new(b.Left, by));
                }
                if (isRight || isLeft)
                {
                    if ((bx > a.Right || bx < a.Left) && (ay < b.Top || ay > b.Bottom))
                        Try(new(bx > a.Right ? a.Right : a.Left, ay), new(bx, ay), new(bx, ay < b.Top ? b.Top : b.Bottom));
                    foreach (int x in turnsX)
                        Try(new(fromX, ay), new(x, ay), new(x, by), new(toX, by));
                    foreach (int y in under)
                        Try(new(ax, a.Bottom), new(ax, y), new(bx, y), new(bx, b.Bottom));
                    foreach (int y in over)
                        Try(new(ax, a.Top), new(ax, y), new(bx, y), new(bx, b.Top));
                }
            }
        }
        // Three, only if there's something in the way of all those.
        for (int i = 0; i < parts.Length * parts.Length && least > 4000 && (isBelow || isAbove) && (isRight || isLeft); i++)
        {
            double p = parts[i / parts.Length], q = parts[i % parts.Length];
            int ax = Between(a.Left, a.Right, p), ay = Between(a.Top, a.Bottom, p), bx = Between(b.Left, b.Right, q), by = Between(b.Top, b.Bottom, q);
            foreach (int x in turnsX)
            {
                foreach (int y in turnsY)
                {
                    Try(new(ax, fromY), new(ax, y), new(x, y), new(x, by), new(toX, by));
                    Try(new(fromX, ay), new(x, ay), new(x, y), new(bx, y), new(bx, toY));
                }
            }
        }
        return best;

        static Rectangle Span(Point c, Point d) => Rectangle.FromLTRB(Math.Min(c.X, d.X), Math.Min(c.Y, d.Y), Math.Max(c.X, d.X) + 1, Math.Max(c.Y, d.Y) + 1);
    }
}
