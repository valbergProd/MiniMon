using System.Globalization;

namespace MiniMon;

/// <summary>A part of MiniMon that can be released: into a window of its own, to place anywhere.</summary>
internal enum ModuleId
{
    // a component with all its values
    Gpu, Ram, Cpu,
    // one value
    GpuTemp, GpuLoad, GpuMemory, GpuFree, RamTemp, RamMemory, RamFree, CpuTemp, CpuLoad,
    Top, Fps, Status,
    // one value's graph
    GraphGpuTemp, GraphGpuLoad, GraphGpuMemory, GraphRamTemp, GraphRamMemory, GraphCpuTemp, GraphCpuLoad,
    // all of "Extra nerdy monitoring"
    Extra,
    // the word that goes with the status message
    StatusWord,
}

/// <summary>Where a module is, from MiniMon's own top left corner, and its size; px.</summary>
internal readonly record struct ModulePlace(int X, int Y, int Width, int Height)
{
    public string Save() => FormattableString.Invariant($"{X}|{Y}|{Width}|{Height}");

    public static ModulePlace? Parse(string text)
    {
        var parts = text.Split('|');
        var n = new int[4];
        if (parts.Length != 4)
            return null;
        for (int i = 0; i < 4; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out n[i]) || Math.Abs(n[i]) > 30_000)
                return null;
        }
        return n[2] > 0 && n[3] > 0 ? new ModulePlace(n[0], n[1], n[2], n[3]) : null;
    }
}

/// <summary>What the modules are made of.</summary>
internal static class Modules
{
    public static bool IsComponent(ModuleId id) => id <= ModuleId.Cpu;

    /// <summary>Which part's picture it can take along.</summary>
    public static PicturePart? PictureOf(ModuleId id) => id switch { ModuleId.Gpu => PicturePart.Gpu, ModuleId.Ram => PicturePart.Ram, ModuleId.Cpu => PicturePart.Cpu, _ => null };

    /// <summary>The module that takes a part's picture along, if there is one: the drives and the motherboard stay in the window.</summary>
    public static ModuleId? With(PicturePart part) => part switch { PicturePart.Gpu => ModuleId.Gpu, PicturePart.Ram => ModuleId.Ram, PicturePart.Cpu => ModuleId.Cpu, _ => null };

    public static bool IsGraph(ModuleId id) => id is >= ModuleId.GraphGpuTemp and <= ModuleId.GraphCpuLoad;

    /// <summary>The module for something in Settings → Appearance, if it can be released.</summary>
    public static ModuleId? Of(LookColor what) => what switch
    {
        LookColor.GpuLabel => ModuleId.Gpu,
        LookColor.RamLabel => ModuleId.Ram,
        LookColor.CpuLabel => ModuleId.Cpu,
        LookColor.GpuTemp => ModuleId.GpuTemp,
        LookColor.GpuLoad => ModuleId.GpuLoad,
        LookColor.GpuMemory => ModuleId.GpuMemory,
        LookColor.GpuFree => ModuleId.GpuFree,
        LookColor.RamTemp => ModuleId.RamTemp,
        LookColor.RamMemory => ModuleId.RamMemory,
        LookColor.RamFree => ModuleId.RamFree,
        LookColor.CpuTemp => ModuleId.CpuTemp,
        LookColor.CpuLoad => ModuleId.CpuLoad,
        LookColor.TopTemp => ModuleId.Top,
        LookColor.Fps => ModuleId.Fps,
        >= LookColor.StatusOptimal and <= LookColor.StatusWarning => ModuleId.Status,
        LookColor.StatusWord => ModuleId.StatusWord,
        >= LookColor.GpuHotSpot => ModuleId.Extra,
        _ => null,
    };

    /// <summary>The module for a value's graph. Memory used and free share one: free is used upside down.</summary>
    public static ModuleId? GraphOf(LookColor value) => value switch
    {
        LookColor.GpuTemp => ModuleId.GraphGpuTemp,
        LookColor.GpuLoad => ModuleId.GraphGpuLoad,
        LookColor.GpuMemory or LookColor.GpuFree => ModuleId.GraphGpuMemory,
        LookColor.RamTemp => ModuleId.GraphRamTemp,
        LookColor.RamMemory or LookColor.RamFree => ModuleId.GraphRamMemory,
        LookColor.CpuTemp => ModuleId.GraphCpuTemp,
        LookColor.CpuLoad => ModuleId.GraphCpuLoad,
        _ => null,
    };

    /// <summary>The value a graph module shows.</summary>
    public static LookColor ValueOf(ModuleId graph) => graph switch
    {
        ModuleId.GraphGpuTemp => LookColor.GpuTemp,
        ModuleId.GraphGpuLoad => LookColor.GpuLoad,
        ModuleId.GraphGpuMemory => LookColor.GpuMemory,
        ModuleId.GraphRamTemp => LookColor.RamTemp,
        ModuleId.GraphRamMemory => LookColor.RamMemory,
        ModuleId.GraphCpuTemp => LookColor.CpuTemp,
        _ => LookColor.CpuLoad,
    };

    /// <summary>The component a value is one of, by its label.</summary>
    public static LookColor ComponentOf(LookColor value) => value switch
    {
        <= LookColor.GpuFree => LookColor.GpuLabel,
        <= LookColor.RamFree => LookColor.RamLabel,
        >= LookColor.GpuHotSpot and <= LookColor.GpuFan => LookColor.GpuLabel,
        LookColor.BoardLabel => LookColor.BoardLabel,
        _ when Drives.Has(value) => Drives.At(LookColor.Drive1Label, Drives.Of(value)),
        _ => LookColor.CpuLabel,
    };

    /// <summary>What a value's graph is called: memory graphs always show how much is used.</summary>
    public static string NameOf(LookColor value) => value switch
    {
        LookColor.GpuTemp => "GPU temperature",
        LookColor.GpuLoad => "GPU load",
        LookColor.GpuMemory or LookColor.GpuFree => "VRAM used",
        LookColor.RamTemp => "RAM temperature",
        LookColor.RamMemory or LookColor.RamFree => "RAM used",
        LookColor.CpuTemp => "CPU temperature",
        LookColor.Fps => "FPS",
        _ when Extras.Of(value) is Extra extra => extra.Name,
        _ => "CPU load",
    };

    /// <summary>What a module is called, as in a window's title.</summary>
    public static string TitleOf(ModuleId id) => id switch
    {
        ModuleId.Gpu => "GPU",
        ModuleId.Ram => "RAM",
        ModuleId.Cpu => "CPU",
        ModuleId.GpuTemp => "GPU temperature",
        ModuleId.GpuLoad => "GPU load",
        ModuleId.GpuMemory => "VRAM used",
        ModuleId.GpuFree => "VRAM free",
        ModuleId.RamTemp => "RAM temperature",
        ModuleId.RamMemory => "RAM used",
        ModuleId.RamFree => "RAM free",
        ModuleId.CpuTemp => "CPU temperature",
        ModuleId.CpuLoad => "CPU load",
        ModuleId.Top => "Top temperatures",
        ModuleId.Fps => "FPS",
        ModuleId.Status => "Status message",
        ModuleId.Extra => Extras.Title,
        ModuleId.StatusWord => "Status label",
        _ => $"{NameOf(ValueOf(id))} graph",
    };

    /// <summary>What a module shows, from left to right. One value has its component's name with it.</summary>
    public static IReadOnlyList<GridItem> Shown(ModuleId id) => id switch
    {
        ModuleId.Gpu => new[] { GridItem.GpuName, GridItem.GpuTemp, GridItem.GpuTop, GridItem.GpuLoad, GridItem.GpuMemory, GridItem.GpuFree, GridItem.GpuPicture },
        ModuleId.Ram => new[] { GridItem.RamName, GridItem.RamTemp, GridItem.RamTop, GridItem.RamMemory, GridItem.RamFree, GridItem.RamPicture },
        ModuleId.Cpu => new[] { GridItem.CpuName, GridItem.CpuTemp, GridItem.CpuTop, GridItem.CpuLoad, GridItem.CpuPicture },
        ModuleId.GpuTemp => new[] { GridItem.GpuName, GridItem.GpuTemp },
        ModuleId.GpuLoad => new[] { GridItem.GpuName, GridItem.GpuLoad },
        ModuleId.GpuMemory => new[] { GridItem.GpuName, GridItem.GpuMemory },
        ModuleId.GpuFree => new[] { GridItem.GpuName, GridItem.GpuFree },
        ModuleId.RamTemp => new[] { GridItem.RamName, GridItem.RamTemp },
        ModuleId.RamMemory => new[] { GridItem.RamName, GridItem.RamMemory },
        ModuleId.RamFree => new[] { GridItem.RamName, GridItem.RamFree },
        ModuleId.CpuTemp => new[] { GridItem.CpuName, GridItem.CpuTemp },
        ModuleId.CpuLoad => new[] { GridItem.CpuName, GridItem.CpuLoad },
        ModuleId.Top => new[] { GridItem.GpuName, GridItem.GpuTop, GridItem.RamName, GridItem.RamTop, GridItem.CpuName, GridItem.CpuTop },
        ModuleId.Fps => new[] { GridItem.Fps },
        ModuleId.Status or ModuleId.StatusWord => new[] { GridItem.Status },
        ModuleId.Extra => Extras.All.Select(e => e.Box).ToArray(),
        _ => Array.Empty<GridItem>(),
    };

    /// <summary>What's no longer where it was when a module is released: what it shows, but one value leaves the name behind.</summary>
    public static IEnumerable<GridItem> Taken(ModuleId id) =>
        id == ModuleId.StatusWord ? Array.Empty<GridItem>() : IsComponent(id) ? Shown(id) : Shown(id).Where(i => i is not (GridItem.GpuName or GridItem.RamName or GridItem.CpuName));

    public static long Mask(IEnumerable<GridItem> items) => items.Aggregate(0L, (mask, item) => mask | 1L << (int)item);

    /// <summary>
    /// Other ways than one line to arrange what a module shows, for a window that isn't long and low:
    /// rows separated by "/", boxes by "|" (see <see cref="FrameSetup.Use"/>). One line can't have a picture:
    /// with that, there's always one of these, and the first is what it has when it's released.
    /// </summary>
    public static IEnumerable<string> Arrangements(ModuleId id, Func<GridItem, bool> isShown)
    {
        if (id == ModuleId.Top)
            return new[] { "GpuName|GpuTop/RamName|RamTop/CpuName|CpuTop", "GpuName|RamName|CpuName/GpuTop|RamTop|CpuTop" };
        if (id == ModuleId.Extra)
        {
            var extras = Shown(id).Where(isShown).ToList();
            return new[] { 1, 2, 3 }.Where(columns => extras.Count > columns).Select(columns => string.Join('/', extras.Chunk(columns).Select(row => string.Join('|', row))));
        }
        // A name, and the values; the top temperature goes with the temperature.
        var shown = Shown(id).Where(i => PictureSet.PartOf(i) is null && isShown(i)).ToList();
        var picture = Shown(id).Where(i => PictureSet.PartOf(i) is not null && isShown(i)).Select(i => i.ToString()).FirstOrDefault();
        if (shown.Count < 2 && picture is null)
            return Array.Empty<string>();
        bool named = shown[0] is GridItem.GpuName or GridItem.RamName or GridItem.CpuName;
        var values = new List<string>();
        foreach (var item in shown.Skip(named ? 1 : 0))
        {
            if (item is GridItem.GpuTop or GridItem.RamTop or GridItem.CpuTop && values.Count > 0)
                values[^1] += $",{item}";
            else
                values.Add(item.ToString());
        }
        if (picture is not null)
        {
            // Above the rest: the values in pairs, below each other or in a row. Or to the left of it all.
            string name = named ? shown[0].ToString() : "";
            string Below(int columns) => $"{columns}:{picture}/{columns}:{name}/" + string.Join('/', values.Chunk(columns).Select(row => row.Length == columns ? string.Join('|', row) : $"{columns}:{row[0]}"));
            return new[] { 2, 1, values.Count }.Where(columns => columns > 0 && (columns <= 2 || values.Count % columns == 0)).Select(Below).Append($"{picture}|{string.Join(',', values.Prepend(name).Where(v => v.Length > 0))}").Distinct();
        }
        if (!named) // its name isn't shown
        {
            var rows = new[] { 1, 2 }.Where(columns => values.Count > columns).Select(columns => string.Join('/', values.Chunk(columns).Select(row => string.Join('|', row))));
            return rows.ToArray();
        }
        var below = $"{shown[0]}/{string.Join('/', values)}"; // each below the last
        if (values.Count == 1)
            return new[] { below };
        var row = $"{values.Count}:{shown[0]}/{string.Join('|', values)}"; // the values below the name
        if (values.Count == 2)
            return new[] { below, row };
        var pairs = values.Chunk(2).Select(pair => pair.Length == 2 ? $"{pair[0]}|{pair[1]}" : $"2:{pair[0]}");
        return new[] { below, row, $"2:{shown[0]}/{string.Join('/', pairs)}" };
    }
}
