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
        public GridRules Rules { get; init; }

        /// <summary>Whether it has pictures of the hardware.</summary>
        public bool Pictures { get; init; }

        /// <summary>Whether it's the live motherboard.</summary>
        public bool Live { get; init; }

        /// <summary>The size of the first value of each component, in percent.</summary>
        public int Hero { get; init; } = 100;
    }

    private const string Heavy = "Arial Black", Narrow = "Bahnschrift SemiCondensed";

    // All of one family: heavy names, narrow numbers, one thin line in an accent color, and nothing else.
    private static readonly Design[] All =
    {
        new("Crisp", "One see-through line, with a color for each name.", 45, Line, l =>
        {
            Colors(l, background: "#000000", labels: "#07D6F0", low: "#F8F8F8", medium: "#FFB648", high: "#FF6A5A", quiet: "#A0A0A0");
            NameColors(l, ram: "#E45CFF", cpu: "#F9EB07");
            Crisp(l, accent: "#FF8000");
            l[LookColor.StatusOptimal] = Look.ParseColor("#2BF51A");
        }) { Rules = GridRules.Columns },
        new("Mono", "The same line in white and gray. Only what gets warm has a color.", 35, Line, l =>
        {
            Colors(l, background: "#0B0C0E", labels: "#FFFFFF", low: "#CDD2D8", medium: "#FFB648", high: "#FF6A5A", quiet: "#8B9097");
            Crisp(l, accent: "#5A6068");
        }) { Rules = GridRules.Columns },
        new("Ice", "The same line in cold blue.", 30, Line, l =>
        {
            Colors(l, background: "#04121F", labels: "#4CC9FF", low: "#EAF6FF", medium: "#FFC861", high: "#FF7468", quiet: "#7FA3BC");
            Crisp(l, accent: "#2B7FB0");
        }) { Rules = GridRules.Columns },
        new("Redline", "The same line in red, for the gaming screen.", 25, Line, l =>
        {
            Colors(l, background: "#0A0506", labels: "#FF4650", low: "#F5F1F1", medium: "#FFB648", high: "#FF7A5C", quiet: "#A08688");
            Crisp(l, accent: "#D01E2A");
        }) { Rules = GridRules.Columns },
        new("Paper", "The same line in dark text on white.", 5, Line, l =>
        {
            Colors(l, background: "#FFFFFF", labels: "#0A6EBD", low: "#22262B", medium: "#A65300", high: "#C4212B", quiet: "#6F767E");
            NameColors(l, ram: "#9A2BB5", cpu: "#8A6100");
            Crisp(l, accent: "#B9C0C7");
            l[LookColor.StatusOptimal] = Look.ParseColor("#1C7A2E");
        }) { Rules = GridRules.Columns },
        new("Clear", "Just the text, over your desktop.", 100, Line, l =>
        {
            Colors(l, background: "#101216", labels: "#FFFFFF", low: "#FFFFFF", medium: "#FFD48A", high: "#FF9C90", quiet: "#C4CCD8");
            Crisp(l, accent: null);
            l.OutlineWidth = 1;
            l[LookColor.Outline] = Look.ParseColor("#101216");
        }),
        new("Stack", "A row each for GPU, RAM and CPU, for a corner of the screen.", 35, s => Table(s, fill: false), l =>
        {
            Colors(l, background: "#000000", labels: "#07D6F0", low: "#F8F8F8", medium: "#FFB648", high: "#FF6A5A", quiet: "#A0A0A0");
            NameColors(l, ram: "#E45CFF", cpu: "#F9EB07");
            Crisp(l, accent: "#FF8000");
            l[LookColor.Divider] = Look.ParseColor("#5C3310");
            l[LookColor.StatusOptimal] = Look.ParseColor("#2BF51A");
            l.Grid.Align = GridAlign.Left;
        }) { Rules = GridRules.Rows },
        new("Panel", "Three columns with large temperatures.", 25, s => Columns(s, wideStatus: true), l =>
        {
            Colors(l, background: "#000000", labels: "#07D6F0", low: "#F8F8F8", medium: "#FFB648", high: "#FF6A5A", quiet: "#A0A0A0");
            NameColors(l, ram: "#E45CFF", cpu: "#F9EB07");
            Crisp(l, accent: "#FF8000");
            l[LookColor.StatusOptimal] = Look.ParseColor("#2BF51A");
        }) { Rules = GridRules.Columns, Even = true, Hero = 190 },
        new(WithPictures, "Photos of your hardware, in the color of its temperature and up to its load.\nMiniMon gets them from the internet: see Hardware pictures.", 20, Showcase, l =>
        {
            Colors(l, background: "#0B0D11", labels: "#FFFFFF", low: "#3DDC97", medium: "#FFB648", high: "#FF5040", quiet: "#8B93A0");
            Crisp(l, accent: "#39414D");
            foreach (var name in new[] { LookColor.GpuLabel, LookColor.RamLabel, LookColor.CpuLabel })
                l.SetText(name, WholeName);
            // Only what goes by temperature and load is in their colors, as the pictures are.
            foreach (var other in Extras.All.Where(e => !e.ByValue).Select(e => e.What).Append(LookColor.Fps))
                l[other] = Look.ParseColor("#DDE3EA");
            NameAndShow(l);
        }) { Rules = GridRules.Columns, Even = true, Hero = 190, Pictures = true },
        new(WithBoard, "Your PC on its own motherboard: each part in its place, in the color of its temperature.\nThe busier they are, the faster the dots run between them.", 20, Board, l =>
        {
            Colors(l, background: "#0B0D11", labels: "#FFFFFF", low: "#3DDC97", medium: "#FFB648", high: "#FF5040", quiet: "#A7AFBC");
            Crisp(l, accent: "#39414D");
            foreach (var other in Extras.All.Where(e => !e.ByValue).Select(e => e.What).Append(LookColor.Fps))
                l[other] = Look.ParseColor("#DDE3EA");
            foreach (var network in new[] { LookColor.NetDown, LookColor.NetUp })
                l[network] = Look.ParseColor("#8FC7FF"); // the fans are in this, too
            OnBoard(l);
        }) { Live = true },
    };

    public static IEnumerable<(string Name, string About)> Names => All.Select(d => (d.Name, d.About));

    /// <summary>
    /// One of them, as a profile (see <see cref="Profiles"/>). The user's own names, messages, formats and temperature limits stay, except that the one
    /// with pictures shows what the hardware is called (see <see cref="Look.TakeNames"/>).
    /// </summary>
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
            if (message || parts[0] is "Look.WarmFrom" or "Look.HotAbove" or "Look.Board" || parts[0].StartsWith("Look.Format.", StringComparison.Ordinal))
                look.Load(parts[0], parts[1]);
        }
        design?.Make(look);
        look.TakeNames(current);
        if (design is not null)
            Arrange(design.Name, look, isShown ?? (item => !Extras.Has(item) && !FrameSetup.IsOther(item)));
        return FormattableString.Invariant($"Design=Minimal\nTransparency={design?.Transparency ?? 0}\nTextTransparency=0\n{look.Snapshot()}");
    }

    /// <summary>The one that shows what the pictures of the hardware can do.</summary>
    public const string WithPictures = "Showcase";

    /// <summary>The one with the live motherboard.</summary>
    public const string WithBoard = "Live board";

    /// <summary>For what the hardware is called: a whole name would be too wide in the heavy font.</summary>
    private static readonly TextLook WholeName = TextLook.Default with { Size = 105 };

    private static void NameAndShow(Look look)
    {
        look.HardwareNamed = true;
        look.Pictures = new PictureLook(150, PictureColor.Temperature, Fill: true, Strength: 75, Released: true);
        look.Board = look.Board with { Live = false }; // there it's a picture among the others
    }

    private static void OnBoard(Look look)
    {
        look.HardwareNamed = true;
        look.Pictures = new PictureLook(100, PictureColor.Temperature, Fill: true, Strength: 75, Released: true);
        look.Board = look.Board with { Live = true };
    }

    /// <summary>Whether one of them has pictures of the hardware.</summary>
    public static bool HasPictures(string? name) => Array.Exists(All, d => d.Name == name && d.Pictures);

    /// <summary>Arranges a look that's one of them for what's shown now.</summary>
    /// <returns>Whether that changed it.</returns>
    public static bool Arrange(string name, Look look, Func<GridItem, bool> isShown)
    {
        if (Array.Find(All, d => d.Name == name) is not Design design)
            return false; // of another version of MiniMon
        string Now() => $"{look.Grid.Key} {look.FontsKey} {look.HardwareNamed} {look.Pictures} {look.Board}";
        string before = Now();
        if (design.Pictures)
            NameAndShow(look); // a MiniMon before 2.0 that was used in between has dropped these: it doesn't know them
        if (design.Live)
            OnBoard(look);
        var shown = new Shown(isShown, look.Messages.Max(m => m.Length));
        look.Grid.Use(design.Layout(shown));
        (look.Grid.Even, look.Grid.Tiles, look.Grid.Balanced, look.Grid.Rules, look.Grid.Flow) = (design.Even, design.Tiles, design.Even || design.Balanced, design.Rules, design.Pictures);
        look.Grid.MakeRoomFor(Extras.All.Select(e => e.Box).Where(b => isShown(b) && !(design.Live && b is GridItem.NetDown or GridItem.NetUp or GridItem.GpuFan)));
        if (design.Hero != 100)
        {
            foreach (var temperature in new[] { LookColor.GpuTemp, LookColor.RamTemp, LookColor.CpuTemp })
                look.SetText(temperature, look.TextOf(temperature) with { Size = design.Hero });
            // Without a temperature it's the memory that's free: a longer text, so not as large.
            void Free(LookColor what, bool large) => look.SetText(what, look.TextOf(what) with { Size = large ? 100 + (design.Hero - 100) / 3 : 100 });
            Free(LookColor.RamFree, !isShown(GridItem.RamTemp));
            // For the other two it's their load, below a picture.
            void Load(LookColor what, bool large) => look.SetText(what, look.TextOf(what) with { Size = large ? design.Hero : 100 });
            if (design.Pictures)
            {
                Load(LookColor.GpuLoad, !isShown(GridItem.GpuTemp));
                Load(LookColor.CpuLoad, !isShown(GridItem.CpuTemp));
            }
            // The drives and the motherboard look like the rest, also those the PC didn't have when this one was chosen.
            for (int i = 0; i < Drives.Most && design.Pictures; i++)
            {
                if (!isShown(Drives.At(GridItem.Drive1Name, i)))
                    continue; // there's no such drive
                look.SetText(Drives.At(LookColor.Drive1Label, i), WholeName);
                look.SetText(Drives.At(LookColor.Drive1Load, i), TextLook.Default with { Italic = false });
                look.SetText(Drives.At(LookColor.Drive1Temp, i), TextLook.Default with { Size = design.Hero });
                Free(Drives.At(LookColor.Drive1Free, i), !isShown(Drives.At(GridItem.Drive1Temp, i)));
            }
            if (design.Pictures && isShown(GridItem.BoardName))
                look.SetText(LookColor.BoardLabel, WholeName);
        }
        if (design.Live)
            look.SetText(LookColor.BoardLabel, WholeName);
        return Now() != before;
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
        if (design.Pictures)
        {
            _card ??= Drawings.Draw(new HardwarePart(PicturePart.Gpu, PictureKind.GraphicsCard, "", "", [], "2 fans"));
            var card = _card.Sized(S(39), S(39) * _card.Height / _card.Width);
            using var colored = Tint.Of(card, Tint.Tones.Of(card), look[LookColor.Low]!.Value, look.Pictures.Strength / 100.0).ToBitmap();
            g.DrawImageUnscaled(colored, (picture.Width - card.Width) / 2, (picture.Height - card.Height) / 2);
            return picture;
        }
        if (design.Live)
        {
            // The board, and on it a processor, memory and a card.
            using (var board = new SolidBrush(Color.FromArgb(0x2B, 0x33, 0x40)))
            using (var its = Chrome.Rounded(new RectangleF(S(12), S(0.5f), S(22), picture.Height - S(1)), S(2)))
                g.FillPath(board, its);
            void Part(string color, float x, float y, float width, float height)
            {
                using var brush = new SolidBrush(Look.ParseColor(color)!.Value);
                g.FillRectangle(brush, S(12 + x), S(0.5f + y), S(width), S(height));
            }
            Part("#8FC7FF", 10, 5, 5, 1);
            Part("#FFB648", 5, 3, 5, 5);
            Part("#3DDC97", 15, 2.5f, 1.5f, 7);
            Part("#3DDC97", 17.5f, 2.5f, 1.5f, 7);
            Part("#FFB648", 2, 12, 13, 5);
            return picture;
        }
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

    private static Pixels? _card; // for that

    // ---- arranging what's shown ------------------------------------------------------------

    /// <summary>What there is to arrange.</summary>
    /// <param name="LongestMessage">How many letters the longest status message has.</param>
    private sealed record Shown(Func<GridItem, bool> Has, int LongestMessage)
    {
        /// <summary>Those of these that are shown, for a box.</summary>
        public string Box(params GridItem[] items) => string.Join(',', items.Where(Has));
    }

    /// <summary>A component and its values.</summary>
    private sealed record Part(GridItem Picture, GridItem Name, GridItem? Temp, GridItem? Top, GridItem? Load, GridItem? Memory, GridItem? Free)
    {
        public IEnumerable<GridItem> Values => new[] { Temp, Top, Load, Memory, Free }.OfType<GridItem>();
    }

    private static readonly Part
        Gpu = new(GridItem.GpuPicture, GridItem.GpuName, GridItem.GpuTemp, GridItem.GpuTop, GridItem.GpuLoad, GridItem.GpuMemory, GridItem.GpuFree),
        Ram = new(GridItem.RamPicture, GridItem.RamName, GridItem.RamTemp, GridItem.RamTop, null, GridItem.RamMemory, GridItem.RamFree),
        Cpu = new(GridItem.CpuPicture, GridItem.CpuName, GridItem.CpuTemp, GridItem.CpuTop, GridItem.CpuLoad, null, null);

    /// <summary>What only the one with pictures has: the drives, and the motherboard, which has no values.</summary>
    private static readonly Part[] Others = Enumerable.Range(0, Drives.Most)
        .Select(i => new Part(Drives.At(GridItem.Drive1Picture, i), Drives.At(GridItem.Drive1Name, i), Drives.At(GridItem.Drive1Temp, i), null, Drives.At(GridItem.Drive1Load, i), null, Drives.At(GridItem.Drive1Free, i)))
        .Append(new Part(GridItem.BoardPicture, GridItem.BoardName, null, null, null, null, null)).ToArray();

    private const int RoomForMessage = 14; // letters, in a box among the values

    private static List<Part> Parts(Shown shown) => new[] { Gpu, Ram, Cpu }.Where(p => p.Values.Any(shown.Has)).ToList();

    private static string Rows(IEnumerable<string> rows)
    {
        var all = rows.Where(r => r.Split('|').Any(b => b[(b.IndexOf(':') + 1)..].Length > 0)).ToList();
        return all.Count > 0 ? string.Join('/', all) : nameof(GridItem.GpuName);
    }

    /// <summary>All of it on one line, except when there are so many extra values that it would be too long: then those of the hardware go below.</summary>
    private static string Line(Shown shown)
    {
        var hardware = Extras.All.Select(e => e.Box).Where(b => b is not (GridItem.NetDown or GridItem.NetUp or GridItem.LowFps or GridItem.FrameTime) && shown.Has(b)).ToArray();
        return Rows(new[]
        {
            string.Join('|', Parts(shown).Select(p => string.Join(',', p.Values.Where(shown.Has).Prepend(p.Name))).Concat(new[]
            {
                shown.Box(GridItem.Fps, GridItem.LowFps, GridItem.FrameTime), hardware.Length <= 3 ? string.Join(',', hardware) : "",
                shown.Box(GridItem.NetDown, GridItem.NetUp), shown.Box(GridItem.Status),
            }).Where(b => b.Length > 0)),
        });
    }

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

    /// <summary>The live motherboard, which has the readings, with what it's called above it, and the status message below.</summary>
    private static string Board(Shown shown) => Rows(new[] { shown.Box(GridItem.BoardName), nameof(GridItem.BoardPicture), shown.Box(GridItem.Status, GridItem.Fps) });

    /// <summary>
    /// A column for each part: its picture, its name, its first value large, and the others below that. Up to four are side by side;
    /// if there are more, they're in two groups, one below the other. The status message has a row of its own.
    /// </summary>
    private static string Showcase(Shown shown)
    {
        var parts = Parts(shown).Concat(Others.Where(p => shown.Has(p.Name) || shown.Has(p.Picture) || p.Values.Any(shown.Has))).ToList();
        if (parts.Count == 0)
            return Rows(new[] { shown.Box(GridItem.Status, GridItem.Fps) });
        int most = parts.Count <= 4 ? parts.Count : (parts.Count + 1) / 2; // in the first group
        int columns = parts.Count % most == 0 ? most : 2 * most; // so one fewer can stand below them, in the middle
        var rows = new List<string>();
        foreach (var group in parts.Chunk(most))
        {
            int[] spans = group.Length == most ? Enumerable.Repeat(columns / most, most).ToArray() : most == 3 ? new[] { 3, 3 } : new[] { 3, 2, 3 };
            var boxes = group.Select(p =>
            {
                // The first value: the temperature, or the one that says the most. Then the rest, without gaps.
                var hero = new[] { p.Temp, p.Top is null ? p.Free : p.Load, p.Free, p.Memory, p.Load }.FirstOrDefault(i => i is GridItem item && shown.Has(item));
                string Box(params GridItem?[] items) => string.Join(',', items.OfType<GridItem>().Where(i => shown.Has(i) && i != hero));
                return new[] { Box(p.Top), Box(p.Load, p.Free), Box(p.Memory) }.Where(b => b.Length > 0).Prepend(hero?.ToString() ?? "").Prepend(p.Name.ToString()).Prepend(p.Picture.ToString()).ToArray();
            }).ToList();
            for (int r = 0; r < boxes.Max(b => b.Length); r++)
                rows.Add(string.Join('|', boxes.Select((b, i) => $"{spans[i]}:{(r < b.Length ? b[r] : "")}")));
        }
        return Rows(rows.Append($"{columns}:{shown.Box(GridItem.Status, GridItem.Fps)}"));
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
            if (fill || !shown.Has(p.Temp!.Value))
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

    /// <summary>A color of their own for the other two names; the first has that of all of them.</summary>
    private static void NameColors(Look look, string ram, string cpu)
    {
        look[LookColor.RamLabel] = Look.ParseColor(ram);
        look[LookColor.CpuLabel] = Look.ParseColor(cpu);
    }

    /// <summary>What they have in common.</summary>
    /// <param name="accent">The color of the frame and the lines between; null for none.</param>
    private static void Crisp(Look look, string? accent)
    {
        look.Text = new TextStyle(Narrow, Bold: false);
        foreach (var what in new[] { LookColor.GpuLabel, LookColor.RamLabel, LookColor.CpuLabel, LookColor.StatusOptimal, LookColor.StatusMedium, LookColor.StatusHeavy, LookColor.StatusWarning })
            look.SetText(what, TextLook.Default with { Font = Heavy, Size = 88 });
        Style(look, line: 0, padding: 9, gap: 0, corner: 0, GridAlign.Center);
        look.Gear = new GearShape(GearType.VerticalDots, 12);
        look.Arrow = new ArrowShape(ArrowType.Triangle, 20, 6);
        foreach (var part in new[] { MiniMon.Part.Gpu, MiniMon.Part.Ram, MiniMon.Part.Cpu, MiniMon.Part.Status })
            look.SetMove(part, new PointF(0, 1.333f)); // the heavy font stands a little higher than the narrow one
        if (accent is null)
            return;
        Border(look, accent, 1);
        look[LookColor.Divider] = Look.ParseColor(accent);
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
