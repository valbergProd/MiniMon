namespace MiniMon;

/// <summary>A frame setup's parts arranged for a window of another shape: all on one line, in two or three, or below each other.</summary>
internal sealed partial class FrameSetup
{
    /// <summary>
    /// The parts (the components, the drives and the motherboard) stand as many side by side as gives the largest text and pictures in the window, whatever
    /// shape the user drags it to. As it is itself is how they stand to begin with.
    /// </summary>
    public bool Flow { get; set; }

    /// <summary>A box of this setup, with what's shown of what's in it.</summary>
    private readonly record struct Filled(int Row, int Column, int Span, GridItem[] Items);

    /// <summary>What one part has in its boxes, which stay together as they are: in rows of its own, and as many columns as it needs.</summary>
    private sealed record Block(int Rows, int Columns, List<Filled> Boxes);

    /// <summary>The components first, then the motherboard and the drives. Null for what belongs to none.</summary>
    internal static int? PartOf(GridItem item) => item switch
    {
        <= GridItem.GpuFree or GridItem.GpuPicture => 0,
        <= GridItem.RamFree or GridItem.RamPicture => 1,
        <= GridItem.CpuLoad or GridItem.CpuPicture => 2,
        GridItem.BoardName or GridItem.BoardPicture => 3,
        _ => Drives.Has(item) ? 4 + Drives.Of(item) : null,
    };

    /// <summary>The other ways to arrange the parts, if they're to be. There are none where they can't be told apart, such as with two of them in one box.</summary>
    /// <param name="isShown">Whether something is shown. A part with nothing to show takes no room.</param>
    /// <param name="all">Also the one that's as the setup itself is.</param>
    public IEnumerable<(string Name, FrameSetup Setup)> Flowed(Func<GridItem, bool> isShown, bool all = false)
    {
        if (!On || !Flow || Sorted(isShown) is not var (parts, above, below))
            yield break;
        var tried = new HashSet<int>();
        // What's in which box, row by row, and how wide that is: with nothing to show, it takes no room.
        string Shown(FrameSetup setup) => string.Join('/', Enumerable.Range(0, setup.Rows).Select(r => setup.Boxes(r).ToList()).Where(row => row.Exists(b => b.Items.Any(isShown)))
            .Select(row => string.Join('|', row.Select(b => $"{b.Span / (double)setup.Columns:0.000}:{string.Join(',', b.Items.Where(isShown))}"))));
        string? asItIs = all ? null : Shown(this);
        for (int lines = 1; lines <= parts.Count; lines++)
        {
            int beside = (parts.Count + lines - 1) / lines;
            if (tried.Add(beside) && InLinesOf(beside, parts, above, below) is { } setup && Shown(setup) != asItIs)
                yield return (beside == 1 ? "parts in a column" : $"parts in {lines}", setup);
        }
    }

    /// <summary>The parts in their order, and the rows above and below them that belong to none.</summary>
    private (List<Block> Parts, List<Filled[]> Above, List<Filled[]> Below)? Sorted(Func<GridItem, bool> isShown)
    {
        var boxes = Enumerable.Range(0, Rows).SelectMany(r => Boxes(r).Select(b => new Filled(r, b.Column, b.Span, b.Items.Where(isShown).ToArray()))).Where(b => b.Items.Length > 0).ToList();
        static int? Its(Filled box) => box.Items.Select(PartOf).FirstOrDefault(p => p is not null);
        if (boxes.Exists(b => b.Items.Select(PartOf).Where(p => p is not null).Distinct().Count() > 1))
            return null;
        static bool IsValue(GridItem item) => PictureSet.PartOf(item) is null && Look.NameIn(item) is null;
        // A component is only there if it has a value to show; a drive or the motherboard also with just its name.
        var parts = boxes.Where(b => Its(b) is not null).GroupBy(b => Its(b)!.Value).Where(p => p.Key > 2 || p.Any(b => b.Items.Any(IsValue))).Select(p => p.ToList()).ToList();
        if (parts.Count < 2)
            return null;

        static Rectangle AreaOf(List<Filled> part) => Rectangle.FromLTRB(part.Min(b => b.Column), part.Min(b => b.Row), part.Max(b => b.Column + b.Span), part.Max(b => b.Row) + 1);
        var areas = parts.Select(AreaOf).ToList();
        int first = areas.Min(a => a.Top);
        var rest = new List<Filled>();
        foreach (var box in boxes.Where(b => Its(b) is null))
        {
            if (!areas.Exists(a => a.Top <= box.Row && box.Row < a.Bottom))
            {
                rest.Add(box); // in a row that's no part's
                continue;
            }
            // Among the parts: it goes with the one it's below.
            int with = Enumerable.Range(0, parts.Count).Where(i => areas[i].Top <= box.Row && areas[i].Left <= box.Column && box.Column + box.Span <= areas[i].Right)
                .OrderByDescending(i => areas[i].Top).FirstOrDefault(-1);
            if (with < 0)
                return null;
            parts[with].Add(box);
        }
        areas = parts.Select(AreaOf).ToList();
        for (int i = 0; i < areas.Count; i++)
            for (int j = 0; j < i; j++)
                if (areas[i].IntersectsWith(areas[j]))
                    return null;

        // Line by line, and from left to right: what begins before the last one ends is beside it.
        var blocks = new List<Block>();
        var waiting = parts.OrderBy(p => AreaOf(p).Top).ToList();
        while (waiting.Count > 0)
        {
            var (top, bottom, line) = (AreaOf(waiting[0]).Top, 0, new List<List<Filled>>());
            while (waiting.Count > 0 && (line.Count == 0 || AreaOf(waiting[0]).Top < bottom))
            {
                line.Add(waiting[0]);
                bottom = Math.Max(bottom, AreaOf(waiting[0]).Bottom);
                waiting.RemoveAt(0);
            }
            foreach (var part in line.OrderBy(p => AreaOf(p).Left))
            {
                var edges = part.SelectMany(b => new[] { b.Column, b.Column + b.Span }).Distinct().Order().ToList(); // the columns it really has
                blocks.Add(new Block(AreaOf(part).Bottom - top, edges.Count - 1,
                    part.Select(b => b with { Row = b.Row - top, Column = edges.IndexOf(b.Column), Span = edges.IndexOf(b.Column + b.Span) - edges.IndexOf(b.Column) }).ToList()));
            }
        }
        List<Filled[]> RowsOf(Func<Filled, bool> which) => rest.Where(which).GroupBy(b => b.Row).Select(r => r.ToArray()).ToList();
        return (blocks, RowsOf(b => b.Row < first), RowsOf(b => b.Row > first));
    }

    /// <summary>So many parts on each line, and the last one's in the middle if they're fewer.</summary>
    private FrameSetup? InLinesOf(int beside, List<Block> parts, List<Filled[]> above, List<Filled[]> below)
    {
        var lines = parts.Chunk(beside).ToList();
        int rows = above.Count + lines.Sum(l => l.Max(p => p.Rows)) + below.Count;
        // The columns that give each line's parts the same width, or nearly.
        var fitting = Enumerable.Range(1, MaxColumns / beside).Select(m => (Columns: m * beside, Widths: lines.Select(l => WidthsOf(l, m * beside)).ToList())).Where(f => !f.Widths.Contains(null))
            .OrderBy(f => f.Widths.Max(w => w!.Max() - w!.Min()) / (double)f.Columns).ToList();
        if (rows > Capacity || fitting.Count == 0)
            return null;
        var (columns, widths) = fitting[0];
        var setup = new FrameSetup
        {
            On = true, Flow = true, Line = Line, Padding = Padding, Gap = Gap, Corner = Corner, Fill = Fill, Align = Align, Even = Even, Balanced = Balanced, Tiles = Tiles, Rules = Rules,
        };
        setup.Clear(rows, columns);
        int row = 0;
        void Rest(List<Filled[]> all)
        {
            foreach (var boxes in all)
            {
                // Its boxes share the width; if there are more of them than columns, some are one.
                var groups = boxes.Chunk((boxes.Length + columns - 1) / columns).ToList();
                for (int i = 0; i < groups.Count; i++)
                {
                    int from = columns * i / groups.Count, to = columns * (i + 1) / groups.Count;
                    setup._boxes[row, from] = new Box(to - from, groups[i].SelectMany(b => b.Items).ToArray());
                }
                row++;
            }
        }
        Rest(above);
        for (int l = 0; l < lines.Count; l++)
        {
            int high = lines[l].Max(p => p.Rows), left = 0;
            for (int i = 0; i < lines[l].Length; i++)
            {
                var (part, wide) = (lines[l][i], widths[l]![i]);
                for (int r = 0; r < high; r++)
                    setup._boxes[row + r, left] = new Box(wide, Array.Empty<GridItem>()); // where it has nothing
                foreach (var its in part.Boxes.GroupBy(b => b.Row))
                {
                    int unit = wide / part.Columns;
                    for (int c = 0; c < wide; c++)
                        setup._boxes[row + its.Key, left + c] = new Box(1, Array.Empty<GridItem>());
                    foreach (var box in its)
                        setup._boxes[row + its.Key, left + box.Column * unit] = new Box(box.Span * unit, box.Items);
                }
                left += wide;
            }
            row += high;
        }
        Rest(below);
        return setup;
    }

    /// <summary>How many columns each part of a line gets: the same for all, or as many on the left as on the right. Null if that can't be.</summary>
    private static int[]? WidthsOf(Block[] line, int columns)
    {
        int each = columns / line.Length, more = columns % line.Length;
        if (more % 2 != 0 && line.Length % 2 == 0)
            return null;
        var widths = Enumerable.Range(0, line.Length).Select(i => each + (i < more / 2 || i >= line.Length - more / 2 ? 1 : 0) + (more % 2 != 0 && i == line.Length / 2 ? 1 : 0)).ToArray();
        return widths.Zip(line).All(w => w.First % w.Second.Columns == 0) ? widths : null;
    }
}
