using System.Globalization;

namespace MiniMon;

/// <summary>The corner of the game the overlay sits in.</summary>
internal enum FpsCorner { Off, TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>
/// Everything about the game overlay: what it shows, where it is and what it looks like. There's one
/// for all games, and each game can have its own (see <see cref="Profiles.OfOverlay"/>).
/// </summary>
internal sealed class OverlaySetup
{
    public const int MaxOffset = 2000, StandardTransparency = 15;

    public static readonly (FpsCorner Corner, string Name)[] Corners =
    {
        (FpsCorner.TopLeft, "Top left"), (FpsCorner.TopRight, "Top right"), (FpsCorner.BottomLeft, "Bottom left"), (FpsCorner.BottomRight, "Bottom right"),
    };

    /// <summary>How the values can be arranged: the names of the ways (see <see cref="Way"/>) with what they're called.</summary>
    public static readonly (string Way, string Name)[] Arrangements =
    {
        ("line", "One line"), ("table", "Table"), ("stacked", "Stacked"), ("pairs", "Stacked, memory in pairs"), ("columns", "Side by side"), ("list", "List with names"), ("single", "Each on its own line"),
    };

    public Look Look { get; } = new();

    /// <summary>The dark design; otherwise Classic gray.</summary>
    public bool Minimal { get; set; }

    /// <summary>In percent.</summary>
    public int Transparency { get; set; }
    public int TextTransparency { get; set; }

    /// <summary>The readings it shows, of the usual and the extra ones.</summary>
    public Reading Readings { get; set; }
    public bool Fps { get; set; }
    public bool Peaks { get; set; }
    public bool Status { get; set; }

    public FpsCorner Corner { get; set; }

    /// <summary>How far from the corner it is, px.</summary>
    public int X { get; set; }
    public int Y { get; set; }

    /// <summary>How the values are arranged, unless there's a frame setup.</summary>
    public string Arrangement { get; set; } = "";

    public OverlaySetup() => Reset();

    /// <summary>As it is at first: the FPS, on a small dark plate.</summary>
    private void Reset()
    {
        Look.Restore("");
        (Minimal, Transparency, TextTransparency) = (true, StandardTransparency, 0);
        (Readings, Fps, Peaks, Status) = (Reading.None, true, false, false);
        (Corner, X, Y, Arrangement) = (FpsCorner.TopLeft, 12, 12, Arrangements[0].Way);
        Look.Graphs = Look.Graphs with { Readings = Look.Graphs.Readings | Reading.Fps | Reading.FrameTime };
    }

    public bool Has(GridItem item) => !Look.IsHiddenName(item) && item switch
    {
        GridItem.GpuTop => Peaks && Has(GridItem.GpuTemp),
        GridItem.RamTop => Peaks && Has(GridItem.RamTemp),
        GridItem.CpuTop => Peaks && Has(GridItem.CpuTemp),
        GridItem.Fps => Fps,
        GridItem.Status => Status,
        GridItem.GpuName => (Readings & (Reading.GpuTemp | Reading.GpuLoad | Reading.GpuMemory | Reading.GpuFree)) != 0,
        GridItem.RamName => (Readings & (Reading.RamTemp | Reading.RamMemory | Reading.RamFree)) != 0,
        GridItem.CpuName => (Readings & (Reading.CpuTemp | Reading.CpuLoad)) != 0,
        _ => Enum.TryParse<Reading>(item.ToString(), out var reading) && (Readings & reading) != 0,
    };

    /// <summary>Changes what's shown; what comes new gets a box, if there's a frame setup.</summary>
    public void Change(Action<OverlaySetup> change)
    {
        var before = Enum.GetValues<GridItem>().Where(Has).ToList();
        change(this);
        Look.Grid.MakeRoomFor(Enum.GetValues<GridItem>().Where(Has).Except(before));
    }

    public bool IsEmpty => Readings == Reading.None && !Fps && !Status;

    /// <summary>The values that have a graph, and are shown.</summary>
    public Reading GraphsShown => Look.Graphs.Place == GraphPlace.Off ? Reading.None : Look.Graphs.Readings & (Readings | (Fps ? Reading.Fps : Reading.None));

    // ---- as text ---------------------------------------------------------------------------

    public IEnumerable<string> Save() => new[]
    {
        $"Design={(Minimal ? "Minimal" : "Classic")}",
        FormattableString.Invariant($"Transparency={Transparency}"),
        FormattableString.Invariant($"TextTransparency={TextTransparency}"),
        $"Show.Readings={Readings}", $"Show.Fps={Fps}", $"Show.Top={Peaks}", $"Show.Status={Status}",
        $"Place.Corner={Corner}",
        FormattableString.Invariant($"Place.X={X}"), FormattableString.Invariant($"Place.Y={Y}"),
        $"Place.Arrangement={Arrangement}",
    }.Concat(Look.Save());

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

    /// <summary>Takes one line of those; a value that makes no sense is left out.</summary>
    public void Load(string key, string value)
    {
        bool isNumber = int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number);
        bool yes = value == "True";
        switch (key)
        {
            case "Design": Minimal = value != "Classic"; break;
            case "Transparency" when isNumber: Transparency = Math.Clamp(number, 0, AppSettings.MaxTransparency); break;
            case "TextTransparency" when isNumber: TextTransparency = Math.Clamp(number, 0, AppSettings.MaxTextTransparency); break;
            case "Show.Readings" when Enum.TryParse<Reading>(value, out var readings): Readings = readings & (Reading.All | Reading.Extra); break;
            case "Show.Fps": Fps = yes; break;
            case "Show.Top": Peaks = yes; break;
            case "Show.Status": Status = yes; break;
            case "Place.Corner" when Enum.TryParse<FpsCorner>(value, out var corner) && corner is >= FpsCorner.TopLeft and <= FpsCorner.BottomRight: Corner = corner; break;
            case "Place.X" when isNumber: X = Math.Clamp(number, 0, MaxOffset); break;
            case "Place.Y" when isNumber: Y = Math.Clamp(number, 0, MaxOffset); break;
            case "Place.Arrangement" when Array.Exists(Arrangements, a => a.Way == value): Arrangement = value; break;
            default: Look.Load(key, value); break;
        }
    }
}
