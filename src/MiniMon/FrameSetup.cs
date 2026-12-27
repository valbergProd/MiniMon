using System.Globalization;

namespace MiniMon;

/// <summary>What can be placed in a frame setup's boxes.</summary>
internal enum GridItem
{
    GpuName, GpuTemp, GpuTop, GpuLoad, GpuMemory, GpuFree,
    RamName, RamTemp, RamTop, RamMemory, RamFree,
    CpuName, CpuTemp, CpuTop, CpuLoad,
    Fps, Status,
    GpuHotSpot, GpuMemTemp, GpuPower, GpuClock, GpuMemClock, GpuFan, CpuPower, CpuClock, SsdTemp, NetDown, NetUp, LowFps, FrameTime,
    // pictures of the hardware (see PictureLook): shown where they've been placed
    GpuPicture, RamPicture, CpuPicture,
    // the drives (see Drives) and the motherboard: they have no other place than a box, so they're shown where they've been placed, too
    Drive1Name, Drive1Temp, Drive1Load, Drive1Used, Drive1Free, Drive1Picture,
    Drive2Name, Drive2Temp, Drive2Load, Drive2Used, Drive2Free, Drive2Picture,
    Drive3Name, Drive3Temp, Drive3Load, Drive3Used, Drive3Free, Drive3Picture,
    Drive4Name, Drive4Temp, Drive4Load, Drive4Used, Drive4Free, Drive4Picture,
    BoardName, BoardPicture, // the 59th: there's a bit for each in a long (see Modules.Mask)
}

internal enum GridAlign { Left, Center, Right }

/// <summary>Thin lines between boxes that can't be seen themselves: between the columns (and above a box that's below them all), or between the rows.</summary>
internal enum GridRules { None, Columns, Rows }

/// <summary>
/// The text in a grid of boxes (Settings → Appearance → Frame setup): how many rows and columns,
/// what's in each box, how many columns it's wide, and what the boxes look like.
/// </summary>
internal sealed partial class FrameSetup
{
    public const int MaxRows = 20, MaxColumns = 8, MaxLine = 5, MaxPadding = 30, MaxGap = 30, MaxCorner = 20;

    private readonly record struct Box(int Span, GridItem[] Items);

    private const int Capacity = 48; // rows: an arrangement (see Arrangement and Flow) can have more than a setup of the user's
    private readonly Box[,] _boxes = new Box[Capacity, MaxColumns];

    /// <summary>It only arranges the texts: there are no boxes to see, and an empty row parts what's above from what's below.</summary>
    public bool Loose { get; private init; }

    /// <summary>Whether the text is in boxes; otherwise it's in the usual table or line.</summary>
    public bool On { get; set; }

    public int Rows { get; private set; }
    public int Columns { get; private set; }

    /// <summary>Thickness of the lines around the boxes, px; 0 is none.</summary>
    public int Line { get; set; }

    /// <summary>Space between a box's edge and its text; above and below half of it.</summary>
    public int Padding { get; set; }

    /// <summary>Space between the boxes; at 0 they share their lines.</summary>
    public int Gap { get; set; }

    /// <summary>Radius of the rounded corners.</summary>
    public int Corner { get; set; }

    /// <summary>How solid the boxes' own background (see <see cref="LookColor.GridFill"/>) is, in percent.</summary>
    public int Fill { get; set; }

    public GridAlign Align { get; set; }

    /// <summary>All columns are as wide as the widest, unless that's much wider than the rest.</summary>
    public bool Even { get; set; }

    /// <summary>There's as much room to the left as the gear has to the right: what's in the middle is in the middle of the window.</summary>
    public bool Balanced { get; set; }

    /// <summary>Boxes below each other are one: a tile with a line for each. A wide box is still one of its own.</summary>
    public bool Tiles { get; set; }

    /// <summary>In the color of the dividers (see <see cref="LookColor.Divider"/>).</summary>
    public GridRules Rules { get; set; }

    public FrameSetup() => Reset();

    public void Reset()
    {
        On = false;
        Clear(1, 1);
        (Line, Padding, Gap, Corner, Fill, Align, Even, Tiles, Balanced, Rules, Flow) = (1, 8, 0, 0, 100, GridAlign.Center, false, false, false, GridRules.None, false);
    }

    private void Clear(int rows, int columns)
    {
        (Rows, Columns) = (rows, columns);
        for (int r = 0; r < Capacity; r++)
        {
            for (int c = 0; c < MaxColumns; c++)
                _boxes[r, c] = new Box(1, Array.Empty<GridItem>());
        }
    }

    // ---- the boxes -------------------------------------------------------------------------

    /// <summary>The boxes of a row, from left to right; those a wider box covers are left out.</summary>
    public IEnumerable<(int Column, int Span, IReadOnlyList<GridItem> Items)> Boxes(int row)
    {
        for (int c = 0; c < Columns;)
        {
            var box = _boxes[row, c];
            int span = Math.Clamp(box.Span, 1, Columns - c);
            yield return (c, span, box.Items);
            c += span;
        }
    }

    public bool IsEmpty => _boxes.Cast<Box>().All(b => b.Items.Length == 0);

    public void SetSize(int rows, int columns) => (Rows, Columns) = (Math.Clamp(rows, 1, MaxRows), Math.Clamp(columns, 1, MaxColumns));

    /// <summary>How many columns wide a box is. What's in the boxes it comes to cover moves into it.</summary>
    public void SetSpan(int row, int column, int span)
    {
        span = Math.Clamp(span, 1, Columns - column);
        var items = _boxes[row, column].Items;
        for (int c = column + 1; c < column + span; c++)
        {
            items = items.Concat(_boxes[row, c].Items).ToArray();
            _boxes[row, c] = new Box(1, Array.Empty<GridItem>());
        }
        _boxes[row, column] = new Box(span, items);
    }

    /// <summary>Puts something last in a box, taking it out of the one it was in.</summary>
    public void Place(GridItem item, int row, int column)
    {
        Remove(item);
        _boxes[row, column] = _boxes[row, column] with { Items = _boxes[row, column].Items.Append(item).ToArray() };
    }

    public void Remove(GridItem item)
    {
        for (int r = 0; r < MaxRows; r++)
        {
            for (int c = 0; c < MaxColumns; c++)
                _boxes[r, c] = _boxes[r, c] with { Items = _boxes[r, c].Items.Where(i => i != item).ToArray() };
        }
    }

    /// <summary>Moves something within its box: -1 is to the left.</summary>
    public void Move(GridItem item, int row, int column, int by)
    {
        var items = _boxes[row, column].Items;
        int from = Array.IndexOf(items, item), to = from + by;
        if (from >= 0 && to >= 0 && to < items.Length)
            (items[from], items[to]) = (items[to], items[from]);
    }

    /// <summary>Swaps what's in two boxes.</summary>
    public void Swap((int Row, int Column) a, (int Row, int Column) b)
    {
        var (x, y) = (_boxes[a.Row, a.Column], _boxes[b.Row, b.Column]);
        _boxes[a.Row, a.Column] = x with { Items = y.Items };
        _boxes[b.Row, b.Column] = y with { Items = x.Items };
    }

    /// <summary>The box something is in, if it's in one.</summary>
    public (int Row, int Column)? BoxOf(GridItem item)
    {
        for (int r = 0; r < Rows; r++)
        {
            foreach (var (c, _, items) in Boxes(r))
            {
                if (items.Contains(item))
                    return (r, c);
            }
        }
        return null;
    }

    /// <summary>
    /// Gives what's been turned on a place, if it's in no box: otherwise it wouldn't be seen at all. It goes
    /// below the rest, the extra values three in a row.
    /// </summary>
    public void MakeRoomFor(IEnumerable<GridItem> items)
    {
        if (!On)
            return;
        foreach (var item in items.Where(i => BoxOf(i) is null).ToList())
        {
            bool isExtra = Extras.Has(item);
            var last = Boxes(Rows - 1).First();
            bool joins = isExtra && Boxes(Rows - 1).Count() == 1 && last.Items.Count is 1 or 2 && last.Items.All(Extras.Has);
            if (!joins && Rows < MaxRows)
            {
                SetSize(Rows + 1, Columns);
                for (int c = 0; c < MaxColumns; c++)
                    _boxes[Rows - 1, c] = new Box(1, Array.Empty<GridItem>()); // what it had when there were more rows
                SetSpan(Rows - 1, 0, Columns);
            }
            Place(item, Rows - 1, 0);
        }
    }

    private static readonly (GridItem Picture, GridItem First, GridItem Last)[] WithPicture =
    {
        (GridItem.GpuPicture, GridItem.GpuName, GridItem.GpuFree), (GridItem.RamPicture, GridItem.RamName, GridItem.RamFree), (GridItem.CpuPicture, GridItem.CpuName, GridItem.CpuLoad),
    };

    /// <summary>Whether something belongs to a drive or the motherboard. Those have no setting that shows them: they're where they have a place, and nowhere else.</summary>
    public static bool IsOther(GridItem item) => Drives.Has(item) || item is GridItem.BoardName or GridItem.BoardPicture;

    /// <summary>
    /// Gives a picture of the hardware a place, or takes it away. It goes above its values where those of
    /// another component are beside them, else before them. Without a setup, one is used where they are.
    /// A drive's or the motherboard's name and values come and go with it.
    /// </summary>
    public void SetPicture(GridItem picture, bool on)
    {
        var at = On ? BoxOf(picture) : null;
        if (!on)
        {
            foreach (var item in Enum.GetValues<GridItem>().Where(i => i == picture || IsOther(picture) && IsOther(i) && Drives.Has(i) == Drives.Has(picture) && (!Drives.Has(i) || Drives.Of(i) == Drives.Of(picture))))
            {
                int? row = On ? BoxOf(item)?.Row : null;
                Remove(item);
                if (row is int its && Rows > 1 && Boxes(its).All(b => b.Items.Count == 0))
                    RemoveRow(its); // it was made for it
            }
            return;
        }
        if (at is not null)
            return;
        if (!On || IsEmpty)
            Use(Presets.First(p => p.Name == "Columns").Boxes);
        On = true;
        if (IsOther(picture))
        {
            PlaceOther(picture);
            return;
        }
        var (_, first, last) = Array.Find(WithPicture, w => w.Picture == picture);
        bool Its(GridItem i) => i >= first && i <= last;
        for (int r = 0; r < Rows; r++)
        {
            if (!Boxes(r).Any(b => b.Items.Any(Its)))
                continue;
            int column = Boxes(r).First(b => b.Items.Any(Its)).Column;
            bool others = Boxes(r).Any(b => b.Items.Any(i => !Its(i) && WithPicture.Any(w => i >= w.First && i <= w.Last)));
            bool ready = r > 0 && Boxes(r - 1).All(b => b.Items.All(i => PictureSet.PartOf(i) is not null)) && Boxes(r - 1).Any(b => b.Items.Count > 0);
            if (others && !ready && Rows < MaxRows)
            {
                InsertRow(r);
                (r, ready) = (r + 1, true);
            }
            if (others && ready)
                Place(picture, r - 1, Boxes(r - 1).Last(b => b.Column <= column).Column);
            else
                _boxes[r, column] = _boxes[r, column] with { Items = _boxes[r, column].Items.Prepend(picture).ToArray() };
            return;
        }
        MakeRoomFor(new[] { picture }); // its values are nowhere
    }

    /// <summary>A drive or the motherboard, in a row of its own: the last, but above the message and the FPS.</summary>
    private void PlaceOther(GridItem picture)
    {
        int row = Rows;
        while (row > 1 && Boxes(row - 1).All(b => b.Items.All(i => i is GridItem.Status or GridItem.Fps || Extras.Has(i))) && Boxes(row - 1).Any(b => b.Items.Count > 0))
            row--;
        if (Rows < MaxRows)
        {
            if (row < Rows)
            {
                InsertRow(row);
            }
            else
            {
                SetSize(Rows + 1, Columns);
                for (int c = 0; c < MaxColumns; c++)
                    _boxes[row, c] = new Box(1, Array.Empty<GridItem>());
            }
            SetSpan(row, 0, Columns);
        }
        else
        {
            row = Rows - 1;
        }
        int drive = Drives.Has(picture) ? Drives.Of(picture) : -1;
        foreach (var item in drive < 0 ? new[] { picture, GridItem.BoardName } : new[] { GridItem.Drive1Picture, GridItem.Drive1Name, GridItem.Drive1Temp, GridItem.Drive1Load, GridItem.Drive1Free }.Select(i => Drives.At(i, drive)))
            Place(item, row, 0);
    }

    /// <summary>An empty row before another, with boxes as wide as that one's.</summary>
    private void InsertRow(int at)
    {
        for (int r = Rows; r > at; r--)
        {
            for (int c = 0; c < MaxColumns; c++)
                _boxes[r, c] = _boxes[r - 1, c];
        }
        for (int c = 0; c < MaxColumns; c++)
            _boxes[at, c] = new Box(_boxes[at, c].Span, Array.Empty<GridItem>());
        Rows++;
    }

    private void RemoveRow(int at)
    {
        for (int r = at; r < Rows; r++)
        {
            for (int c = 0; c < MaxColumns; c++)
                _boxes[r, c] = r + 1 < Rows ? _boxes[r + 1, c] : new Box(1, Array.Empty<GridItem>());
        }
        Rows--;
    }

    // ---- ready-made ones -------------------------------------------------------------------

    private const string Gpu = "GpuName,GpuTemp,GpuTop,GpuLoad,GpuMemory,GpuFree", Ram = "RamName,RamTemp,RamTop,RamMemory,RamFree",
        Cpu = "CpuName,CpuTemp,CpuTop,CpuLoad";

    /// <summary>Rows separated by "/", boxes by "|"; a number before ":" is a box's width in columns.</summary>
    public static readonly (string Name, string Boxes)[] Presets =
    {
        ("One row", $"{Gpu}|{Ram}|{Cpu}|Fps|Status"),
        ("Stacked", $"{Gpu}/{Ram}/{Cpu}/Fps/Status"),
        ("Two columns", $"{Gpu}|{Ram}/{Cpu}|Fps,Status"),
        ("Table", "GpuName|GpuTemp,GpuTop|GpuLoad|GpuMemory|GpuFree/RamName|RamTemp,RamTop||RamMemory|RamFree/CpuName|CpuTemp,CpuTop|CpuLoad|2:Fps/5:Status"),
        ("Columns", "GpuName|RamName|CpuName/GpuTemp,GpuTop|RamTemp,RamTop|CpuTemp,CpuTop/GpuLoad,GpuMemory|RamMemory|CpuLoad/GpuFree|RamFree|Fps/3:Status"),
        ("A box each", "GpuName|GpuTemp|GpuTop|GpuLoad|GpuMemory|GpuFree/RamName|RamTemp|RamTop||RamMemory|RamFree/CpuName|CpuTemp|CpuTop|CpuLoad|Fps|Status"),
    };

    public void Use(string preset)
    {
        var rows = preset.Split('/').Select(r => r.Split('|').Select(Parse).ToArray()).ToArray();
        Clear(rows.Length, rows.Max(r => r.Sum(b => b.Span)));
        for (int r = 0; r < rows.Length; r++)
        {
            int c = 0;
            foreach (var box in rows[r])
            {
                _boxes[r, c] = box;
                c += box.Span;
            }
        }
        (On, Even, Tiles, Balanced, Flow) = (true, false, false, false, false);
    }

    /// <summary>Texts arranged like this, without any boxes around them.</summary>
    public static FrameSetup Arrangement(string boxes, GridAlign align = GridAlign.Center)
    {
        var setup = new FrameSetup { Line = 0, Padding = 0, Gap = 7, Align = align, Loose = true };
        setup.Use(boxes);
        return setup;
    }

    /// <summary>The ready-made one this is, or -1 if the user has made changes.</summary>
    public int Preset => Array.FindIndex(Presets, p =>
    {
        var other = new FrameSetup();
        other.Use(p.Boxes);
        return other.Rows == Rows && other.Columns == Columns && other.SaveBoxes().SequenceEqual(SaveBoxes());
    });

    // ---- settings file ---------------------------------------------------------------------

    /// <summary>Changes whenever anything does that shows.</summary>
    public string Key => On ? string.Join(';', Save()) : "";

    /// <summary>"2:GpuTemp,GpuLoad": how many columns wide (1 if left out), and what's in it.</summary>
    private static Box Parse(string text)
    {
        var parts = text.Split(':');
        int span = parts.Length > 1 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Clamp(n, 1, MaxColumns) : 1;
        return new Box(span, parts[^1].Split(',').Where(i => Enum.TryParse<GridItem>(i, out var item) && Enum.IsDefined(item)).Select(Enum.Parse<GridItem>).Distinct().ToArray());
    }

    public void Load(string key, string value)
    {
        int[] Numbers() => value.Split('|').Select(v => int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : 0).ToArray();
        if (key == "Look.Grid")
        {
            var n = Numbers();
            if (n.Length == 3)
            {
                Clear(1, 1);
                On = n[0] != 0;
                SetSize(n[1], n[2]);
            }
        }
        else if (key == "Look.GridStyle")
        {
            var n = Numbers();
            if (n.Length is 6 or 7)
            {
                (Line, Padding, Gap) = (Math.Clamp(n[0], 0, MaxLine), Math.Clamp(n[1], 0, MaxPadding), Math.Clamp(n[2], 0, MaxGap));
                (Corner, Fill, Align) = (Math.Clamp(n[3], 0, MaxCorner), Math.Clamp(n[4], 0, 100), (GridAlign)Math.Clamp(n[5], 0, 2));
                int more = n.Length == 7 ? n[6] : 0;
                (Even, Tiles, Balanced) = ((more & 1) != 0, (more & 2) != 0, (more & 4) != 0);
                Rules = (more & 8) != 0 ? GridRules.Columns : (more & 16) != 0 ? GridRules.Rows : GridRules.None;
                Flow = (more & 32) != 0;
            }
        }
        else if (key.Split('.') is ["Look", "Box", var r, var c] && int.TryParse(r, out int row) && int.TryParse(c, out int column)
            && row >= 0 && row < MaxRows && column >= 0 && column < MaxColumns)
        {
            _boxes[row, column] = Parse(value);
        }
    }

    private IEnumerable<string> SaveBoxes()
    {
        for (int r = 0; r < Rows; r++)
        {
            foreach (var (c, span, items) in Boxes(r))
            {
                if (span > 1 || items.Count > 0)
                    yield return FormattableString.Invariant($"Look.Box.{r}.{c}={span}:{string.Join(',', items)}");
            }
        }
    }

    public IEnumerable<string> Save()
    {
        if (!On && IsEmpty)
            yield break; // never used
        yield return FormattableString.Invariant($"Look.Grid={(On ? 1 : 0)}|{Rows}|{Columns}");
        yield return FormattableString.Invariant($"Look.GridStyle={Line}|{Padding}|{Gap}|{Corner}|{Fill}|{(int)Align}") + (Even || Tiles || Balanced || Rules != GridRules.None || Flow ? $"|{(Even ? 1 : 0) + (Tiles ? 2 : 0) + (Balanced ? 4 : 0) + (Rules == GridRules.Columns ? 8 : Rules == GridRules.Rows ? 16 : 0) + (Flow ? 32 : 0)}" : "");
        foreach (var box in SaveBoxes())
            yield return box;
    }
}
