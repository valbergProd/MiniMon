using System.Drawing.Drawing2D;

namespace MiniMon;

/// <summary>
/// The profiles MiniMon comes with, to pick one and be done: each a whole design, with a font, colors and
/// graphs that go together. What's shown is up to the user, and each design arranges just that (see
/// <see cref="Arrange"/>), without holes for what isn't.
/// </summary>
internal static class ReadyMade
{
    /// <param name="About">A few words on it, for the menu.</param>
    /// <param name="Transparency">How see-through its background is, in percent: at least a little, as text and corners are smoothest then.</param>
    /// <param name="Layout">Its boxes (see <see cref="FrameSetup.Use"/>), for what's shown.</param>
    private sealed record Design(string Name, string About, int Transparency, Func<Shown, string> Layout, Action<Look> Make)
    {
        public bool Even { get; init; }
        public bool Tiles { get; init; }
        public bool Balanced { get; init; }

        /// <summary>The size of the first value of each component, in percent.</summary>
        public int Hero { get; init; } = 100;
    }

    private const Reading Loads = Reading.GpuLoad | Reading.CpuLoad;

    private static readonly Design[] All =
    {
        new("Slate", "One calm line. Only what gets warm has a color.", 10, Line, l =>
        {
            Colors(l, background: "#1B2129", labels: "#8DA2B8", low: "#EEF2F6", medium: "#F4C46A", high: "#FF7A70", quiet: "#66788A");
            l.Text = new TextStyle("Segoe UI Semibold", Bold: false);
            Style(l, line: 0, padding: 6, gap: 10, corner: 0, GridAlign.Center);
            l.Rounded = true;
            l.Gear = new GearShape(GearType.VerticalDots, 14);
            l.Arrow = new ArrowShape(ArrowType.Chevron, 22, 6);
        }),
        new("Cards", "A card each for GPU, RAM and CPU, with the load behind.", 5, s => Columns(s, wideStatus: true, oneEach: true), l =>
        {
            Colors(l, background: "#12191D", labels: "#62D2C3", low: "#E6F0F1", medium: "#FFC861", high: "#FF8066", quiet: "#7C979D");
            l.Text = new TextStyle("Bahnschrift", Bold: false);
            Style(l, line: 0, padding: 12, gap: 6, corner: 9, GridAlign.Left);
            l[LookColor.GridFill] = Look.ParseColor("#1F2B31");
            l.Graphs = GraphLook.Default with { Place = GraphPlace.Row, Style = GraphStyle.Area, Readings = Loads, Opacity = 55, Gradient = true };
            l[LookColor.GraphCool] = Look.ParseColor("#2F8F86");
            l[LookColor.GraphHot] = Look.ParseColor("#E07A5F");
            l.Rounded = true;
            l.Gear = new GearShape(GearType.Sliders, 14);
            l.Arrow = new ArrowShape(ArrowType.Rounded, 40, 5);
        }) { Even = true, Tiles = true, Hero = 170 },
        new("Daylight", "Dark text in neat rows on a light background.", 3, s => Table(s, fill: false), l =>
        {
            Colors(l, background: "#FAF8F3", labels: "#2C5C9A", low: "#2A2F35", medium: "#975400", high: "#C22B2B", quiet: "#857F74");
            l[LookColor.RamLabel] = Look.ParseColor("#2B7454");
            l[LookColor.CpuLabel] = Look.ParseColor("#9C4221");
            l.Text = new TextStyle("Segoe UI Semibold", Bold: false);
            Style(l, line: 0, padding: 7, gap: 0, corner: 0, GridAlign.Left);
            Border(l, "#D9D3C5", 1);
            l.Rounded = true;
            l.Gear = new GearShape(GearType.Menu, 13);
            l.Arrow = new ArrowShape(ArrowType.Line, 36, 4);
        }) { Hero = 150 },
        new("Terminal", "An amber screen from 1983, with bars for every load.", 4, s => Table(s, fill: false), l =>
        {
            Colors(l, background: "#171004", labels: "#C58A2E", low: "#FFBE55", medium: "#FF9330", high: "#FF6242", quiet: "#8A6228");
            l.Text = new TextStyle("Consolas", Bold: true);
            Style(l, line: 0, padding: 7, gap: 0, corner: 0, GridAlign.Left);
            l.Graphs = GraphLook.Default with { Place = GraphPlace.Beside, Style = GraphStyle.Bars, Readings = Loads, Width = 52, Seconds = 30, Opacity = 80, Gradient = false };
            l[LookColor.GraphCool] = Look.ParseColor("#B87A22");
            l[LookColor.GraphHot] = Look.ParseColor("#FF6242");
            Border(l, "#6B4A16", 1);
            l.Gear = new GearShape(GearType.Menu, 13);
            l.Arrow = new ArrowShape(ArrowType.TwoLines, 34, 5);
        }),
        new("Neon", "Three columns and glowing curves, for the gaming screen.", 8, s => Columns(s), l =>
        {
            Colors(l, background: "#130C26", labels: "#FF6BB0", low: "#7BEBFF", medium: "#FFD56B", high: "#FF6464", quiet: "#8E79C9");
            l.Text = new TextStyle("Bahnschrift SemiBold", Bold: false);
            Style(l, line: 0, padding: 10, gap: 0, corner: 0, GridAlign.Center);
            l.Graphs = GraphLook.Default with { Place = GraphPlace.Bottom, Style = GraphStyle.Neon, Readings = Loads, Height = 30, Opacity = 95, Names = false };
            l[LookColor.GraphCool] = Look.ParseColor("#7BEBFF");
            l[LookColor.GraphHot] = Look.ParseColor("#FF6BB0");
            Border(l, "#7A49E0", 2);
            l.Rounded = true;
            l.Gear = new GearShape(GearType.Ring, 12);
            l.Arrow = new ArrowShape(ArrowType.Diamond, 14, 7);
        }) { Even = true, Hero = 150 },
        new("Clear", "Nothing but thin white text over your desktop.", 100, Line, l =>
        {
            Colors(l, background: "#14171C", labels: "#D5DDEA", low: "#FFFFFF", medium: "#FFE2A8", high: "#FFA79B", quiet: "#C4CCD8");
            l.Text = new TextStyle("Segoe UI Semilight", Bold: false);
            Style(l, line: 0, padding: 6, gap: 18, corner: 0, GridAlign.Center);
            l.OutlineWidth = 1;
            l[LookColor.Outline] = Look.ParseColor("#14171C");
            l.Gear = new GearShape(GearType.VerticalDots, 14);
            l.Arrow = new ArrowShape(ArrowType.Chevron, 22, 6);
        }) { Hero = 160 },
        new("Zen", "Large, light numbers on white, and lots of air.", 3, s => Columns(s, namesLast: true), l =>
        {
            Colors(l, background: "#FFFFFF", labels: "#68758A", low: "#1F3A57", medium: "#A85B00", high: "#C62828", quiet: "#8C97A5");
            l.Text = new TextStyle("Segoe UI", Bold: false);
            Style(l, line: 0, padding: 14, gap: 0, corner: 0, GridAlign.Center);
            foreach (var large in new[] { LookColor.GpuTemp, LookColor.RamTemp, LookColor.CpuTemp })
                l.SetText(large, TextLook.Default with { Font = "Segoe UI Light" });
            l.Rounded = true;
            l.Gear = new GearShape(GearType.Dots, 14);
            l.Arrow = new ArrowShape(ArrowType.Line, 30, 4);
        }) { Even = true, Hero = 190 },
        new("Cockpit", "A speedometer for each load, red on black.", 4, s => Columns(s, oneEach: true, gauges: true), l =>
        {
            Colors(l, background: "#0C0C0E", labels: "#FF4A44", low: "#F4F4F4", medium: "#FFC21A", high: "#FF6A5E", quiet: "#8A8A90");
            l.Text = new TextStyle("Bahnschrift SemiBold Condensed", Bold: false);
            Style(l, line: 0, padding: 10, gap: 0, corner: 0, GridAlign.Center);
            l.Graphs = GraphLook.Default with { Place = GraphPlace.Above, Style = GraphStyle.Speedometer, Readings = Loads, Width = 92, Height = 58, Opacity = 100, Gradient = true, Names = false };
            l[LookColor.GraphCool] = Look.ParseColor("#F4F4F4");
            l[LookColor.GraphHot] = Look.ParseColor("#FF2D2D");
            Border(l, "#D21C24", 2);
            l.Gear = new GearShape(GearType.Solid, 13);
            l.Arrow = new ArrowShape(ArrowType.Triangle, 30, 6);
        }) { Even = true, Hero = 140 },
        new("Ember", "Warm serif numbers above a bed of flames.", 4, s => Columns(s), l =>
        {
            Colors(l, background: "#1B0F0B", labels: "#E8B27A", low: "#FFE9CF", medium: "#FFC56B", high: "#FF8358", quiet: "#A87656");
            l.Text = new TextStyle("Georgia", Bold: false);
            Style(l, line: 0, padding: 10, gap: 0, corner: 0, GridAlign.Center);
            l.Graphs = GraphLook.Default with { Place = GraphPlace.Bottom, Style = GraphStyle.Flames, Readings = Reading.GpuTemp | Reading.CpuTemp, Height = 34, Opacity = 100, Gradient = true, Names = false };
            l[LookColor.GraphCool] = Look.ParseColor("#FFB347");
            l[LookColor.GraphHot] = Look.ParseColor("#FF4B1F");
            l.Rounded = true;
            l.Gear = new GearShape(GearType.Dot, 12);
            l.Arrow = new ArrowShape(ArrowType.Arc, 34, 6);
        }) { Even = true, Hero = 160 },
        new("Blueprint", "White lines on blue, every value in its own box.", 4, s => Table(s, fill: true), l =>
        {
            Colors(l, background: "#0F3D6E", labels: "#A9D2FF", low: "#FFFFFF", medium: "#FFE08A", high: "#FFB0A0", quiet: "#8FBCE8");
            l.Text = new TextStyle("Bahnschrift SemiCondensed", Bold: false);
            Style(l, line: 1, padding: 10, gap: 0, corner: 0, GridAlign.Center);
            l[LookColor.GridLine] = Look.ParseColor("#6FA8DC");
            l.Graphs = GraphLook.Default with { Place = GraphPlace.Bottom, Style = GraphStyle.Step, Readings = Loads, Height = 26, Opacity = 100, Gradient = false, Names = false };
            l[LookColor.GraphCool] = Look.ParseColor("#CFE6FF");
            Border(l, "#CFE6FF", 2);
            l.Gear = new GearShape(GearType.Ring, 12);
            l.Arrow = new ArrowShape(ArrowType.Bracket, 30, 6);
        }) { Balanced = true, Hero = 150 },
        new("Bubblegum", "Round, pink and cheerful.", 3, s => Table(s, fill: true, wideStatus: true), l =>
        {
            Colors(l, background: "#FFE9F3", labels: "#C22E78", low: "#5F4396", medium: "#A34A12", high: "#CC2036", quiet: "#D07FA9");
            l.Text = new TextStyle("Comic Sans MS", Bold: true);
            Style(l, line: 1, padding: 10, gap: 5, corner: 12, GridAlign.Center);
            l[LookColor.GridLine] = Look.ParseColor("#F5B5D2");
            l[LookColor.GridFill] = Look.ParseColor("#FFFFFF");
            Border(l, "#FF9CC8", 2);
            l.Rounded = true;
            l.Gear = new GearShape(GearType.Dot, 13);
            l.Arrow = new ArrowShape(ArrowType.Heart, 14, 10);
        }) { Balanced = true },
        new("Skyline", "A city at night, its towers as tall as your load.", 4, Line, l =>
        {
            Colors(l, background: "#1A1036", labels: "#FF9ED2", low: "#FFF1FA", medium: "#FFD27A", high: "#FF8A8A", quiet: "#A58BD6");
            l.Text = new TextStyle("Trebuchet MS", Bold: true);
            Style(l, line: 0, padding: 8, gap: 10, corner: 0, GridAlign.Center);
            l.Graphs = GraphLook.Default with { Place = GraphPlace.Bottom, Style = GraphStyle.Skyline, Readings = Loads, Height = 46, Opacity = 100, Gradient = true, Names = false };
            l[LookColor.GraphCool] = Look.ParseColor("#6A4BD0");
            l[LookColor.GraphHot] = Look.ParseColor("#FF7AB8");
            l.Rounded = true;
            l.Gear = new GearShape(GearType.Sliders, 14);
            l.Arrow = new ArrowShape(ArrowType.CatEars, 24, 8);
        }),
    };

    public static IEnumerable<(string Name, string About)> Names => All.Select(d => (d.Name, d.About));

    /// <summary>One of them, as a profile (see <see cref="Profiles"/>). The user's own names, messages, formats and temperature limits stay.</summary>
    /// <param name="name">Null for how MiniMon looks from the start.</param>
    /// <param name="isShown">What there is to arrange; all but the extra values if it isn't said.</param>
    public static string Profile(string? name, Look current, Func<GridItem, bool>? isShown = null)
    {
        var design = name is null ? null : All.First(d => d.Name == name);
        var look = new Look();
        foreach (var line in current.Save())
        {
            var parts = line.Split('=', 2);
            bool message = parts[0].StartsWith("Look.Status", StringComparison.Ordinal) && parts[0] != "Look.StatusLabel";
            if (message || parts[0] is "Look.WarmFrom" or "Look.HotAbove" || parts[0].StartsWith("Look.Name.", StringComparison.Ordinal) || parts[0].StartsWith("Look.Format.", StringComparison.Ordinal))
                look.Load(parts[0], parts[1]);
        }
        if (design is not null)
        {
            design.Make(look);
            Arrange(design.Name, look, isShown ?? (item => item < GridItem.GpuHotSpot));
        }
        return FormattableString.Invariant($"Design=Minimal\nTransparency={design?.Transparency ?? 0}\nTextTransparency=0\n{look.Snapshot()}");
    }

    /// <summary>Arranges a look that's one of them for what's shown now.</summary>
    /// <returns>Whether that changed it.</returns>
    public static bool Arrange(string name, Look look, Func<GridItem, bool> isShown)
    {
        if (Array.Find(All, d => d.Name == name) is not Design design)
            return false; // of another version of MiniMon
        string before = look.Grid.Key + look.FontsKey;
        var shown = new Shown(isShown, look.Messages.Max(m => m.Length));
        look.Grid.Use(design.Layout(shown));
        (look.Grid.Even, look.Grid.Tiles, look.Grid.Balanced) = (design.Even, design.Tiles, design.Even || design.Balanced);
        look.Grid.MakeRoomFor(Extras.All.Select(e => e.Box).Where(isShown));
        if (design.Hero != 100)
        {
            foreach (var temperature in new[] { LookColor.GpuTemp, LookColor.RamTemp, LookColor.CpuTemp })
                look.SetText(temperature, look.TextOf(temperature) with { Size = design.Hero });
            // Without a temperature it's the memory that's free: a longer text, so not as large.
            bool large = !isShown(GridItem.RamTemp);
            look.SetText(LookColor.RamFree, look.TextOf(LookColor.RamFree) with { Size = large ? 100 + (design.Hero - 100) / 3 : 100 });
        }
        return look.Grid.Key + look.FontsKey != before;
    }

    /// <summary>A small picture of one for the menu: a number in its font and colors.</summary>
    public static Bitmap Picture(string name, float scale)
    {
        var design = All.First(d => d.Name == name);
        var look = new Look();
        design.Make(look);
        int S(float px) => (int)Math.Round(px * scale);
        var picture = new Bitmap(S(46), S(20));
        using var g = Graphics.FromImage(picture);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        var area = new RectangleF(0.5f, 0.5f, picture.Width - 1.5f, picture.Height - 1.5f);
        bool clear = design.Transparency >= 100; // no background to show
        using var shape = Chrome.Rounded(area, look.Rounded ? S(5) : 0);
        using (var back = new SolidBrush(clear ? Color.Transparent : look[LookColor.Background]!.Value))
            g.FillPath(back, shape);
        using (var edge = new Pen(look[LookColor.Border] ?? Look.Mix(look[LookColor.Background]!.Value, Color.Gray, 0.4)) { DashStyle = clear ? DashStyle.Dot : DashStyle.Solid })
            g.DrawPath(edge, shape);
        using (var mark = new SolidBrush(look[LookColor.GpuLabel]!.Value))
            g.FillEllipse(mark, S(6), picture.Height / 2f - S(2.5f), S(5), S(5));
        using var font = Readout.MakeFont(look.Text, italic: false, 11.5f * scale);
        using var number = new SolidBrush(look[LookColor.Low]!.Value);
        using var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        g.DrawString("63°", font, number, new RectangleF(S(11), S(0.5f), picture.Width - S(11), picture.Height), middle);
        return picture;
    }

    // ---- arranging what's shown ------------------------------------------------------------

    /// <summary>What there is to arrange.</summary>
    /// <param name="LongestMessage">How many letters the longest status message has.</param>
    private sealed record Shown(Func<GridItem, bool> Has, int LongestMessage)
    {
        /// <summary>Those of these that are shown, for a box.</summary>
        public string Box(params GridItem[] items) => string.Join(',', items.Where(Has));
    }

    /// <summary>A component and its values.</summary>
    private sealed record Part(GridItem Name, GridItem Temp, GridItem Top, GridItem? Load, GridItem? Memory, GridItem? Free)
    {
        public IEnumerable<GridItem> Values => new[] { Temp, Top, Load, Memory, Free }.OfType<GridItem>();
    }

    private static readonly Part
        Gpu = new(GridItem.GpuName, GridItem.GpuTemp, GridItem.GpuTop, GridItem.GpuLoad, GridItem.GpuMemory, GridItem.GpuFree),
        Ram = new(GridItem.RamName, GridItem.RamTemp, GridItem.RamTop, null, GridItem.RamMemory, GridItem.RamFree),
        Cpu = new(GridItem.CpuName, GridItem.CpuTemp, GridItem.CpuTop, GridItem.CpuLoad, null, null);

    private const int RoomForMessage = 14; // letters, in a box among the values

    private static List<Part> Parts(Shown shown) => new[] { Gpu, Ram, Cpu }.Where(p => p.Values.Any(shown.Has)).ToList();

    private static string Rows(IEnumerable<string> rows)
    {
        var all = rows.Where(r => r.Split('|').Any(b => b[(b.IndexOf(':') + 1)..].Length > 0)).ToList();
        return all.Count > 0 ? string.Join('/', all) : nameof(GridItem.GpuName);
    }

    /// <summary>All of it on one line.</summary>
    private static string Line(Shown shown) => Rows(new[]
    {
        string.Join('|', Parts(shown).Select(p => string.Join(',', p.Values.Where(shown.Has).Prepend(p.Name)))
            .Concat(new[] { shown.Box(GridItem.Fps), shown.Box(GridItem.Status) }).Where(b => b.Length > 0)),
    });

    /// <summary>
    /// A column for each component, with its first value large below its name and the others below that.
    /// The status message takes the place in the middle, where RAM has no more to show.
    /// </summary>
    /// <param name="wideStatus">The message always has a row of its own.</param>
    /// <param name="oneEach">Each value on a line of its own.</param>
    /// <param name="namesLast">The names are below the large values.</param>
    /// <param name="gauges">The loads are never the large value: their graphs are above them.</param>
    private static string Columns(Shown shown, bool wideStatus = false, bool oneEach = false, bool namesLast = false, bool gauges = false)
    {
        var parts = Parts(shown);
        if (parts.Count == 0)
            return Rows(new[] { shown.Box(GridItem.Status, GridItem.Fps) });
        // The first value: the temperature, or the one that says the most.
        var heroes = parts.Select(p => new[] { p.Temp, gauges ? null : p.Load, p.Free, p.Memory }.Where(i => i is GridItem item && shown.Has(item)).FirstOrDefault()).ToList();
        var rows = new List<string[]>();
        if (oneEach)
        {
            // Below each other without gaps.
            var below = parts.Select((p, i) => new[] { p.Top, p.Load, p.Free, p.Memory }.OfType<GridItem>().Where(item => shown.Has(item) && item != heroes[i]).ToList()).ToList();
            for (int r = 0; r < below.Max(b => b.Count); r++)
                rows.Add(below.Select(b => r < b.Count ? b[r].ToString() : "").ToArray());
        }
        void Row(Func<Part, GridItem?[]> items) =>
            rows.Add(parts.Select((p, i) => string.Join(',', items(p).OfType<GridItem>().Where(item => shown.Has(item) && item != heroes[i]))).ToArray());
        if (!oneEach)
        {
            Row(p => new GridItem?[] { p.Top });
            Row(p => new[] { p.Load, p.Free });
            Row(p => new[] { p.Memory });
        }
        rows.RemoveAll(r => r.All(b => b.Length == 0));
        // The gap in the middle, if there is one and the messages aren't too long for it.
        bool fits = !wideStatus && parts.Count == 3 && shown.Has(GridItem.Status) && !shown.Has(GridItem.Fps) && shown.LongestMessage <= RoomForMessage;
        int gap = fits ? rows.FindIndex(r => r[1].Length == 0) : -1;
        if (gap >= 0)
            rows[gap][1] = nameof(GridItem.Status);
        string names = string.Join('|', parts.Select(p => p.Name)), first = string.Join('|', heroes);
        return Rows((namesLast ? new[] { first, names } : new[] { names, first })
            .Concat(rows.Select(r => string.Join('|', r)))
            .Append($"{parts.Count}:{(gap >= 0 ? "" : shown.Box(GridItem.Status, GridItem.Fps))}"));
    }

    /// <summary>A row for each component, with the same values below each other. RAM has no load, so without a temperature its values come right after its name.</summary>
    /// <param name="fill">A row's values take all of it, with no empty boxes: for boxes that can be seen.</param>
    /// <param name="wideStatus">The message always has a row of its own.</param>
    private static string Table(Shown shown, bool fill, bool wideStatus = false)
    {
        var parts = Parts(shown);
        // The columns there's something for, after the names.
        var columns = new List<Func<Part, GridItem?[]>>
        {
            p => new GridItem?[] { p.Temp, p.Top }, p => new[] { p.Load }, p => new[] { p.Memory }, p => new[] { p.Free },
        }.Where(c => parts.Any(p => c(p).OfType<GridItem>().Any(shown.Has))).ToList();

        var rows = new List<string>();
        var rest = new List<GridItem> { GridItem.Status, GridItem.Fps };
        foreach (var p in parts)
        {
            var cells = columns.Select(c => shown.Box(c(p).OfType<GridItem>().ToArray())).ToList();
            // The CPU has no memory: there's room for the FPS, or the message.
            int end = cells.FindLastIndex(c => c.Length > 0) + 1;
            GridItem? guest = p != Cpu || end == cells.Count ? null
                : shown.Has(GridItem.Fps) ? fill ? null : GridItem.Fps // there's none without a game: no box for just that
                : fill && !wideStatus && shown.Has(GridItem.Status) && shown.LongestMessage <= RoomForMessage ? GridItem.Status : null;
            if (guest is GridItem item)
            {
                cells[end] = item.ToString();
                rest.Remove(item);
            }
            var boxes = new List<string> { p.Name.ToString() };
            if (fill || !shown.Has(p.Temp))
            {
                // Each value reaches to the next one, and the first one from the name.
                var at = Enumerable.Range(0, cells.Count).Where(c => cells[c].Length > 0).ToList();
                for (int i = 0; i < at.Count; i++)
                {
                    int from = i == 0 ? 0 : at[i], to = i + 1 < at.Count ? at[i + 1] : cells.Count;
                    boxes.Add($"{to - from}:{cells[at[i]]}");
                }
            }
            else
            {
                boxes.AddRange(cells);
            }
            rows.Add(string.Join('|', boxes));
        }
        rows.Add($"{columns.Count + 1}:{shown.Box(rest.ToArray())}");
        return Rows(rows);
    }

    // ---- making them -----------------------------------------------------------------------

    /// <param name="labels">The names of the components.</param>
    /// <param name="low">All values that aren't high: text of its own (FPS) as well.</param>
    /// <param name="quiet">What isn't to stand out: top temperatures, the arrow and the gear.</param>
    private static void Colors(Look look, string background, string labels, string low, string medium, string high, string quiet)
    {
        void Set(string color, params LookColor[] all)
        {
            foreach (var what in all)
                look[what] = Look.ParseColor(color);
        }
        Set(background, LookColor.Background);
        Set(labels, LookColor.GpuLabel, LookColor.RamLabel, LookColor.CpuLabel);
        Set(low, LookColor.Low, LookColor.Fps, LookColor.StatusOptimal);
        Set(medium, LookColor.Medium, LookColor.StatusMedium, LookColor.StatusHeavy);
        Set(high, LookColor.High, LookColor.StatusWarning);
        Set(quiet, LookColor.TopTemp, LookColor.Arrow, LookColor.Gear);
        foreach (var extra in Extras.All.Where(e => !e.ByValue))
            look[extra.What] = Look.ParseColor(low);
        foreach (var load in new[] { LookColor.GpuLoad, LookColor.CpuLoad })
            look.SetText(load, TextLook.Default with { Italic = false });
    }

    /// <summary>What the boxes look like; what's in them depends on what's shown.</summary>
    private static void Style(Look look, int line, int padding, int gap, int corner, GridAlign align)
    {
        var grid = look.Grid;
        (grid.Line, grid.Padding, grid.Gap, grid.Corner, grid.Align) = (line, padding, gap, corner, align);
    }

    private static void Border(Look look, string color, int width)
    {
        look[LookColor.Border] = Look.ParseColor(color);
        look.BorderWidth = width;
    }
}
