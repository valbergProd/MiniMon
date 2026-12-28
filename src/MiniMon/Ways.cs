namespace MiniMon;

/// <summary>
/// A way to arrange what the MiniMon window shows: the table, one long line, or one of the others for
/// windows of other shapes. The window gets the one with the largest text in the room there is. The same goes for
/// a frame setup that arranges its parts for that (see <see cref="FrameSetup.Flow"/>). With pictures, that one
/// can also make do with less in a small window.
/// </summary>
/// <param name="Setup">The boxes that place the texts (only those of a frame setup are drawn); null for the table, the line, and the user's own frame setup as it is.</param>
/// <param name="Favor">The usual ones are preferred: another must give clearly larger text.</param>
internal sealed record Way(string Name, bool OneLine, FrameSetup? Setup, float Favor)
{
    public const string Table = "table", Line = "line";

    // Measured when they're needed: in most windows, those with less in them never are.
    private Lazy<Size> _base = new(), _smallest = new();

    /// <summary>Its size at the standard text size.</summary>
    public Size Base => _base.Value;

    /// <summary>Its size at the smallest.</summary>
    public Size Smallest => _smallest.Value;

    /// <summary>What it makes do with; null if everything is there.</summary>
    public Sparing? Less { get; init; }

    /// <summary>The smallest its text can be, to the standard size.</summary>
    public float LeastZoom { get; init; }

    /// <summary>How much larger than the standard the text can be in an area.</summary>
    public float ZoomIn(Size area) => Math.Min(ZoomFor(area.Width, Base.Width, Smallest.Width), ZoomFor(area.Height, Base.Height, Smallest.Height));

    /// <summary>Where the texts stop getting smaller before the pictures do, it's between the two sizes that were measured.</summary>
    private float ZoomFor(int room, int standard, int smallest) => Less is null || room >= standard || smallest >= standard ? room / (float)standard
        : LeastZoom + (1 - LeastZoom) * (room - smallest) / (standard - smallest);

    private bool FitsIn(Size area) => Smallest.Width <= area.Width && Smallest.Height <= area.Height;

    /// <summary>The one with the largest text, among those with the most in them that there's room for.</summary>
    public static Way BestIn(IReadOnlyList<Way> ways, Size area)
    {
        var most = (ways.FirstOrDefault(w => w.FitsIn(area)) ?? ways[^1]).Less;
        return ways.Where(w => w.Less == most).MaxBy(w => w.ZoomIn(area) * w.Favor)!;
    }

    /// <summary>Those with the least in them: with none of the others can a window be smaller.</summary>
    public static IEnumerable<Way> WithLeast(IReadOnlyList<Way> ways) => ways.Where(w => w.Less == ways[^1].Less);

    public Readout Make(float scale, Contents contents, Look look) => new(scale, OneLine, contents, look, Setup, less: Less);

    /// <summary>The ways there are, and their sizes. With a frame setup there's just that, the first, and its parts arranged differently if it does that.</summary>
    /// <param name="isShown">Whether something is shown in the window: not hidden, nor released from it.</param>
    public static List<Way> All(Contents contents, Look look, float scale, float smallestScale, Func<GridItem, bool> isShown)
    {
        var ways = new List<Way>();
        void Add(string name, bool oneLine, FrameSetup? setup, float favor, Sparing? less = null)
        {
            float smallest = less is null ? smallestScale : scale * less.LeastZoom;
            var way = new Way($"{name}{less?.Name}", oneLine, setup, favor) { Less = less, LeastZoom = smallest / scale };
            Lazy<Size> At(float s) => new(() =>
            {
                using var readout = way.Make(s, contents, look);
                return readout.Size;
            });
            ways.Add(way with { _base = At(scale), _smallest = At(smallest) });
        }
        Add(Table, oneLine: false, null, 1);
        foreach (var (name, setup) in look.Grid.Flowed(isShown))
            Add(name, oneLine: false, setup, 1);
        foreach (var less in Sparing.Of(look, contents, isShown).Select(l => l with { LeastText = smallestScale }))
        {
            // As it is itself, it would have an empty place for a part that's left out.
            bool asItIs = !less.LeavesOutPart;
            var flowed = look.Grid.Flowed(item => isShown(item) && !less.LeavesOut(item), all: !asItIs).ToList();
            if (asItIs || flowed.Count == 0)
                Add(Table, oneLine: false, null, 1, less);
            foreach (var (name, setup) in flowed)
                Add(name, oneLine: false, setup, 1, less);
        }
        if (look.Grid.On)
            return ways;
        Add(Line, oneLine: true, null, 1);
        foreach (var (name, boxes, favor) in Boxes(isShown))
            Add(name, oneLine: false, FrameSetup.Arrangement(boxes, GridAlign.Left), favor);
        return ways;
    }

    /// <summary>The way with a name, without measuring it; the nearest to it there is, if it can't be made of what's shown.</summary>
    public static Way Named(string name, Func<GridItem, bool> isShown)
    {
        if (name is not (Table or Line))
        {
            var ways = Boxes(isShown).ToList();
            int found = ways.FindIndex(w => w.Name == name);
            if (found < 0)
                found = ways.FindIndex(w => w.Name == "single");
            if (found >= 0)
                return new Way(ways[found].Name, false, FrameSetup.Arrangement(ways[found].Boxes, GridAlign.Left), 1);
        }
        return new Way(name == Table ? Table : Line, name == Line, null, 1);
    }

    /// <summary>One component: its name, the short values (temperature and load) and the long ones (memory).</summary>
    private sealed record Part(string? Name, List<string> Short, List<string> Long)
    {
        public List<string> Values => Short.Concat(Long).ToList();
    }

    /// <summary>The other ways, as boxes (see <see cref="FrameSetup.Use"/>); an empty row parts the components.</summary>
    private static IEnumerable<(string Name, string Boxes, float Favor)> Boxes(Func<GridItem, bool> isShown)
    {
        string? If(GridItem item) => isShown(item) ? item.ToString() : null;
        string? Temp(GridItem temp, GridItem top) => If(temp) is string t ? If(top) is string p ? $"{t},{p}" : t : If(top);
        Part Make(GridItem name, string? temp, string? load, string? used, string? free) =>
            new(If(name), new[] { temp, load }.OfType<string>().ToList(), new[] { used, free }.OfType<string>().ToList());
        var parts = new[]
        {
            Make(GridItem.GpuName, Temp(GridItem.GpuTemp, GridItem.GpuTop), If(GridItem.GpuLoad), If(GridItem.GpuMemory), If(GridItem.GpuFree)),
            Make(GridItem.RamName, Temp(GridItem.RamTemp, GridItem.RamTop), null, If(GridItem.RamMemory), If(GridItem.RamFree)),
            Make(GridItem.CpuName, Temp(GridItem.CpuTemp, GridItem.CpuTop), If(GridItem.CpuLoad), null, null),
        }.Where(p => p.Values.Count > 0).ToList();
        // The extra values two in a box, as they're many and short.
        var extras = Extras.All.Select(e => If(e.Box)).OfType<string>().ToList();
        var two = extras.Chunk(2).Select(pair => string.Join(',', pair)).ToList();
        string? fps = If(GridItem.Fps), status = If(GridItem.Status);
        List<string> Rest(IEnumerable<string> values) => values.Prepend(fps).Append(status).OfType<string>().ToList();
        var rest = Rest(two);
        if (parts.Count == 0)
        {
            var each = Rest(extras);
            if (each.Count > 1)
                yield return ("single", string.Join('/', each), 0.9f);
            if (extras.Count > 2)
                yield return ("pairs", string.Join('/', rest), 0.95f);
            if (extras.Count > 2)
                yield return ("columns", string.Join('/', Rest(extras.Chunk(2).Select(pair => pair.Length == 2 ? $"{pair[0]}|{pair[1]}" : $"2:{pair[0]}"))
                    .Select(r => r.Contains('|') || r.StartsWith("2:") ? r : $"2:{r}")), 0.9f);
            yield break;
        }

        string Join(IEnumerable<IEnumerable<string>> groups) => string.Join("//", groups.Select(rows => string.Join('/', rows)).Where(g => g.Length > 0));
        IEnumerable<string> Across(int columns) => rest.Select(r => $"{columns}:{r}");

        // The name with the short values, and the long ones below: both in a row, or each in its own.
        IEnumerable<string> Head(Part p) => new[] { string.Join('|', p.Short.Prepend(p.Name ?? "")) };
        yield return ("pairs", Join(parts.Select(p => p.Long.Count == 2 ? Head(p).Append($"2:{p.Long[0]}|{p.Long[1]}") : Head(p).Concat(p.Long.Select(l => $"3:{l}"))).Append(Across(3))), 0.9f);
        yield return ("stacked", Join(parts.Select(p => Head(p).Concat(p.Long.Select(l => $"3:{l}"))).Append(Across(3))), 0.88f);

        // Side by side, each component's values below its name.
        if (parts.Count > 1)
        {
            var rows = Enumerable.Range(0, parts.Max(p => p.Values.Count)).Select(i => string.Join('|', parts.Select(p => i < p.Values.Count ? p.Values[i] : "")));
            yield return ("columns", Join(new[] { rows.Prepend(string.Join('|', parts.Select(p => p.Name ?? ""))), Across(parts.Count) }), 0.9f);
        }

        // The names to the left, the values below each other; and each on a line of its own.
        yield return ("list", Join(parts.Select(p => p.Values.Select((v, i) => $"{(i == 0 ? p.Name ?? "" : "")}|{v}")).Append(Across(2))), 0.85f);
        yield return ("single", Join(parts.Select(p => (p.Name is string n ? p.Values.Prepend(n) : p.Values).AsEnumerable()).Append(rest)), 0.8f);
    }
}
