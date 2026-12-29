using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace MiniMon;

/// <summary>What something on a live motherboard shows.</summary>
/// <param name="Picture">None for what has no picture: then its place only has its text.</param>
/// <param name="Color">Of its text, its light and its line.</param>
/// <param name="Text">Its readings, or with what it is before them if there's no picture.</param>
internal readonly record struct SpotNow(BoardSpot Spot, ShownPicture Picture, Level Level, Color Color, string Text)
{
    /// <summary>About the longest it can get: what makes room for it goes by that, or it would move as the readings change.</summary>
    public string Longest => Regex.Replace(Regex.Replace(Text, @"\d+(?=\s?%)", "100"), @"\d", "0");

    /// <summary>How its picture looks, if that's not as all of them do.</summary>
    public PictureLook? Look { get; init; }

    /// <summary>How much it has to do, in percent, if its outline or its glow goes by that.</summary>
    public int? Busy { get; init; }
}

/// <summary>A fan: what the sensors call it, what it's called here, and how fast it is.</summary>
internal readonly record struct FanNow(string Id, string Name, string Speed);

/// <summary>All that a live motherboard shows, but for how fast it moves (see <see cref="BoardMotion"/>).</summary>
/// <param name="Slots">The memory slots from left to right: 1 for one that has a module in it.</param>
/// <param name="Down">What comes in from the network, with its unit; and what goes out.</param>
/// <param name="Accent">The color of the network and the fans, which have no temperature.</param>
/// <param name="LeastText">How small its texts can get, px.</param>
internal sealed record BoardNow(BoardPlan Plan, BoardLook Look, PictureLook Pictures, TextStyle Font, Palette Palette, int WarmFrom, int HotAbove,
    SpotNow[] Spots, string Slots, FanNow[] Fans, string Down, string Up, Color Accent, float LeastText)
{
    /// <summary>Where the fans are in the graphics card's picture, in its own pixels, if they're to turn there.</summary>
    public IReadOnlyList<FanAt> CardFans { get; init; } = [];

    /// <summary>The parts that shake right now.</summary>
    public IReadOnlyList<BoardSpot> Shaking { get; init; } = [];

    /// <summary>How the texts look, where that's not as the window's.</summary>
    public BoardTexts Texts { get; init; } = BoardTexts.None;

    /// <summary>How the motherboard's own picture looks: of that, it has the outline and the glow.</summary>
    public PictureLook BoardPicture { get; init; } = PictureLook.Default;

    /// <summary>Changes with everything that's seen.</summary>
    public string Key => $"{Plan.Key} {Look} {Pictures} {Font} {Palette} {WarmFrom} {HotAbove} {string.Join(' ', Spots)} {Slots} {string.Join(' ', Fans)} {Down} {Up} {Accent} {LeastText} {string.Join(' ', CardFans)} {string.Join(' ', Shaking)} {Texts} {BoardPicture}";
}

/// <summary>
/// Draws a live motherboard: the board's picture, darker than it is, and on it the parts where they belong, each with
/// its light and its readings, and the lines between them. What moves on it is for <see cref="Motion"/>.
/// </summary>
internal sealed class BoardMap : IDisposable
{
    private Bitmap? _still, _board;
    private string _drawn = "", _boardDrawn = "", _laidOut = "";
    private Dictionary<BoardSpot, Rectangle> _parts = new(), _pills = new(); // where they are, in the board's pixels, and their texts
    private List<BoardPlan.Wire> _wires = new();
    private readonly Dictionary<BoardSpot, (string Key, byte[] Shape, Color Color, Bitmap Light)> _lights = new();
    private readonly Dictionary<(string, float), Font> _fonts = new();

    public BoardMotion Motion { get; } = new();

    /// <summary>Where it was drawn the last time, and what.</summary>
    public Rectangle Area { get; private set; }
    public BoardNow? Now { get; private set; }

    /// <param name="source">A picture in full size.</param>
    /// <param name="hurried">The window's edges are being dragged: it's stretched then, as all pictures are.</param>
    public void Paint(Graphics g, Rectangle area, BoardNow now, IPicturePainter painter, Func<string, Pixels?> source, bool hurried)
    {
        if (area.Width < 8 || area.Height < 8)
            return;
        string key = $"{area.Size} {now.Look.Moves} {now.Key}";
        bool stretched = hurried && _still is not null && _still.Size != area.Size;
        if (!stretched && (_still is null || key != _drawn))
        {
            Render(area.Size, now, painter, source);
            _drawn = key;
        }
        (Area, Now) = (area, now);
        var before = g.Save();
        g.InterpolationMode = stretched ? InterpolationMode.Bilinear : InterpolationMode.NearestNeighbor; // pixel for pixel
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(_still!, area);
        g.Restore(before);
    }

    /// <summary>It isn't shown any more: what it kept to draw it faster is let go.</summary>
    public void Forget()
    {
        (_drawn, _boardDrawn, _laidOut, Area, Now) = ("", "", "", Rectangle.Empty, null);
        _still?.Dispose();
        _board?.Dispose();
        (_still, _board) = (null, null);
        foreach (var its in _lights.Values)
            its.Light.Dispose();
        _lights.Clear();
        foreach (var font in _fonts.Values)
            font.Dispose();
        _fonts.Clear();
        Motion.Set([], [], 1);
    }

    public void Dispose() => Forget();

    private static Bitmap? Gone(Bitmap? bitmap)
    {
        bitmap?.Dispose();
        return null;
    }

    /// <summary>What's at a point, in the window it was drawn in.</summary>
    public BoardSpot? SpotAt(Point p)
    {
        if (Now is not { } now || !Area.Contains(p))
            return null;
        var canvas = now.Plan.Canvas;
        float zoom = Area.Width / (float)canvas.Width;
        var there = new Point((int)((p.X - Area.X) / zoom) + canvas.X, (int)((p.Y - Area.Y) / zoom) + canvas.Y);
        foreach (var (spot, pill) in _pills)
            if (pill.Contains(there))
                return spot;
        return _parts.Where(s => s.Value.Contains(there)).OrderBy(s => s.Value.Width * s.Value.Height).Select(s => (BoardSpot?)s.Key).FirstOrDefault();
    }

    // ---- drawing ---------------------------------------------------------------------------

    private const int Large = 30, Small = 25; // how high the texts are, in the board's pixels

    /// <summary>What the speed of the fans in the graphics card's picture is called in <see cref="Motion"/>.</summary>
    public const string CardFans = "card fans";

    private void Render(Size size, BoardNow now, IPicturePainter painter, Func<string, Pixels?> source)
    {
        var (plan, canvas) = (now.Plan, now.Plan.Canvas);
        float zoom = size.Width / (float)canvas.Width;
        float X(float x) => (x - canvas.X) * zoom;
        float Y(float y) => (y - canvas.Y) * zoom;
        RectangleF Of(Rectangle r) => new(X(r.X), Y(r.Y), r.Width * zoom, r.Height * zoom);

        if (_still?.Size != size)
        {
            _still?.Dispose();
            _still = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            foreach (var font in _fonts.Values)
                font.Dispose();
            _fonts.Clear();
        }
        using var g = Graphics.FromImage(_still);
        g.Clear(Color.Transparent);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;

        // The board steps back behind what's on it.
        var whole = Rectangle.Round(Of(new Rectangle(0, 0, BoardPlace.Board, plan.Height)));
        string board = $"{plan.Picture.Id} {whole.Size} {now.Look.Light}";
        if (now.Look.Photo && (_board is null || board != _boardDrawn))
        {
            _board?.Dispose();
            _board = whole.Width > 0 && whole.Height > 0 && source(plan.Picture.Id) is { } photo ? Darker(photo.Sized(whole.Width, whole.Height), now.Look.Light / 100.0) : null;
            _boardDrawn = _board is null ? "" : board;
        }
        // What's around a picture is in pixels of the picture's own size: this many of the board's to one of those.
        float around = Math.Max(0.5f, zoom * 2);
        if (!now.Look.Photo)
            (_board, _boardDrawn) = (Gone(_board), "");
        else if (_board is not null)
        {
            // Its outline and its glow go below it, as with any picture.
            if (Surround.ReachOf(now.BoardPicture, around) > 0)
                painter.PaintAround(g, new PictureNow(PicturePart.Board, whole, plan.Picture, now.BoardPicture, default, around, now.WarmFrom, now.HotAbove, now.Palette));
            g.DrawImage(_board, whole);
        }

        // Where the texts go, and the lines around them.
        using var format = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces };
        // Each text looks its own way where it has one, else as all of them do, and those as the window's.
        BoardText LookOf(BoardSpot spot) => now.Texts.Of(spot);
        float Larger(BoardText text) => now.Look.TextScale * Math.Clamp(text.Size, BoardText.MinSize, BoardText.MaxSize) / 100f;
        Font Exactly(BoardText text, float px)
        {
            var style = new TextStyle(text.Font ?? now.Font.Font, text.Bold ?? now.Font.Bold);
            var key = ($"{style} {text.Italic}", px);
            return _fonts.TryGetValue(key, out var font) ? font : _fonts[key] = Readout.MakeFont(style, text.Italic ?? false, px);
        }
        // As large as it is by itself: what's around a text goes by that, so a larger text makes nothing else larger, or smaller.
        Font Usual(BoardText text, float height) => Exactly(text, Math.Max(height * zoom, now.LeastText));
        Font FontOf(BoardText text, float height) => Exactly(text, Math.Max(height * zoom, now.LeastText) * Larger(text));
        SizeF Measure(string text, Font font) => g.MeasureString(text, font, PointF.Empty, format);
        Font FontFor(SpotNow s) => FontOf(LookOf(s.Spot), s.Spot is BoardSpot.Cpu or BoardSpot.Gpu or BoardSpot.Ram ? Large : Small);
        Size RoomFor(SpotNow s)
        {
            var its = Measure(s.Longest, FontFor(s));
            return new Size((int)Math.Ceiling(its.Width / zoom) + 20, (int)Math.Ceiling(its.Height / zoom) + 8);
        }
        var said = now.Spots.Where(s => s.Text.Length > 0 && plan.Places.ContainsKey(s.Spot)).ToList();
        string laidOut = $"{size} {plan.Key} {now.Font} {now.LeastText} {now.Look.TextScale} {now.Texts} {string.Join(' ', now.Spots.Select(s => $"{s.Spot} {s.Longest} {s.Picture}"))}";
        if (laidOut != _laidOut)
        {
            _parts = plan.Places.ToDictionary(p => p.Key, p => Fitted(p.Value.Area, p.Key, now.Spots.FirstOrDefault(s => s.Spot == p.Key).Picture).Area);
            _pills = Pills(_parts, plan.Canvas, said.Select(s => (s.Spot, RoomFor(s), s.Picture.Width <= 0 && s.Spot != BoardSpot.Ram)).ToList());
            _wires = BoardPlan.Wires(plan.Height, _parts, _pills);
            _laidOut = laidOut;
        }

        // The lines, under everything else.
        Color ColorOf(BoardSpot spot) => now.Spots.FirstOrDefault(s => s.Spot == spot) is { Color.A: > 0 } its ? its.Color : now.Accent;
        float wide = Math.Max(1.2f, 3.8f * zoom);
        void Line(PointF[] points, Color color)
        {
            foreach (var (width, alpha) in new[] { (4.2f, 26), (2.6f, 46), (1f, 255) }) // its light, and itself
            {
                using var pen = new Pen(Color.FromArgb(alpha, color), wide * width) { LineJoin = LineJoin.Round };
                g.DrawLines(pen, points);
            }
        }
        var runs = new List<BoardMotion.Run>();
        void Run(string key, PointF[] points, Color color)
        {
            Line(points, color);
            runs.Add(new BoardMotion.Run(key, points, color, Math.Max(1.7f, 5.2f * zoom), Math.Max(10, 40 * zoom)));
        }
        foreach (var wire in _wires)
        {
            var points = wire.Points.Select(p => new PointF(X(p.X), Y(p.Y))).ToArray();
            // A line has the color of what's at its far end; the second one of a pair goes back. The power goes to the processor.
            Run(KeyOf(wire), wire.Number == 1 ? points.Reverse().ToArray() : points, ColorOf(wire.From == BoardSpot.Power ? BoardSpot.Power : wire.To));
        }

        // The parts.
        var covers = new List<RectangleF>(); // what the lines go behind
        var (rotors, shakers, over) = (new List<BoardMotion.Rotor>(), new List<BoardMotion.Shaker>(), new List<Rectangle>());
        foreach (var spot in now.Spots)
        {
            if (!plan.Places.TryGetValue(spot.Spot, out var place))
                continue;
            bool isMemory = spot.Spot == BoardSpot.Ram;
            if (!isMemory && spot.Picture.Width <= 0)
                continue;
            var (its, turned) = isMemory ? (place.Area, false) : Fitted(place.Area, spot.Spot, spot.Picture);
            var area = Rectangle.Round(Of(its));
            (area.Width, area.Height) = (Math.Max(1, area.Width), Math.Max(1, area.Height));
            covers.Add(isMemory ? Of(its) : area);
            // Its picture looks its own way, if it has one. The light in its color is the board's: a glow of its own is there instead of that.
            var own = spot.Look ?? now.Pictures;
            int lit = isMemory ? (int)(9 * zoom) + 2 : own.Glow > 0 ? 0 : Math.Max(4, (int)(24 * zoom)); // how far its light reaches
            int reach = isMemory ? 0 : Surround.ReachOf(own, around), room = Math.Max(lit, reach);
            void Part(Graphics to)
            {
                if (isMemory)
                {
                    Memory(to, Of(its), now.Slots, spot, own, zoom, whole);
                    return;
                }
                if (lit > 0 && LightOf(spot.Spot, spot.Picture.Id, turned, area.Size, lit, spot.Color, source) is { } light)
                    to.DrawImage(light, area.X - lit, area.Y - lit, light.Width, light.Height);
                var (before, upright) = (to.Save(), area);
                if (turned)
                {
                    to.TranslateTransform(area.Right, area.Y);
                    to.RotateTransform(90);
                    upright = new Rectangle(0, 0, area.Height, area.Width);
                }
                if (reach > 0)
                    painter.PaintAround(to, new PictureNow(BoardPlan.PartOf(spot.Spot) ?? PicturePart.Board, upright, spot.Picture, own, spot.Level, around, now.WarmFrom, now.HotAbove, now.Palette) { Busy = spot.Busy });
                painter.Paint(to, upright, spot.Picture, own, spot.Level, now.WarmFrom, now.HotAbove, now.Palette);
                to.Restore(before);
            }
            if (now.Shaking.Contains(spot.Spot))
                shakers.Add(new BoardMotion.Shaker(spot.Spot.ToString(), Rectangle.Inflate(area, room, room), Alone(Rectangle.Inflate(area, room, room), Part)));
            else
                Part(g);

            // The card's own fans turn in its picture: each is a circle of it.
            if (spot.Spot != BoardSpot.Gpu || turned || !now.Look.Moves)
                continue;
            for (int i = 0; i < now.CardFans.Count; i++)
            {
                var fan = now.CardFans[i];
                float radius = fan.Radius * area.Width / spot.Picture.Width;
                var middle = new PointF(area.X + fan.X * area.Width / spot.Picture.Width, area.Y + fan.Y * area.Height / spot.Picture.Height);
                var square = Rectangle.Intersect(area, Rectangle.FromLTRB((int)MathF.Floor(middle.X - radius - 1), (int)MathF.Floor(middle.Y - radius - 1), (int)MathF.Ceiling(middle.X + radius + 1), (int)MathF.Ceiling(middle.Y + radius + 1)));
                if (radius >= 3 && painter.Pieces(area.Size, spot.Picture, new Rectangle(square.X - area.X, square.Y - area.Y, square.Width, square.Height), own, spot.Level, now.WarmFrom, now.HotAbove, now.Palette) is var (full, idle, edge))
                    rotors.Add(new BoardMotion.Rotor($"card fan {i}", CardFans, spot.Spot.ToString(), middle, radius, square, full, idle, area.Y + edge));
            }
        }

        // Their readings.
        // In a color of its own, if it has one, and with a line around its letters.
        void Text(string text, Font font, PointF at, Color color, StringAlignment align = StringAlignment.Center, BoardText look = default)
        {
            color = look.Color ?? color;
            using var brush = new SolidBrush(color);
            format.Alignment = align;
            format.LineAlignment = StringAlignment.Center;
            if (look.Outline is > 0 and int line && text.Length > 0)
            {
                // As thick as it is in the window, on a board this large: half of it is behind the letters.
                using var letters = new GraphicsPath();
                letters.AddString(text, font.FontFamily, (int)font.Style, font.Size, at, format);
                using var pen = new Pen(look.OutlineColor ?? (Look.IsLight(color) ? Color.Black : Color.White), line * Math.Max(0.6f, zoom * 1.7f) * 2) { LineJoin = LineJoin.Round };
                g.DrawPath(pen, letters);
                g.FillPath(brush, letters);
            }
            else
                g.DrawString(text, font, brush, at, format);
            (format.Alignment, format.LineAlignment) = (StringAlignment.Near, StringAlignment.Near);
        }
        // What a text is read on: as much of what's behind it is hidden as its look says, or nothing at all.
        void Pill(RectangleF area, BoardText look = default)
        {
            int hides = Math.Clamp(look.Back ?? BoardText.StandardBack, 0, 100);
            if (hides == 0)
                return;
            using var shape = Chrome.Rounded(area, Math.Min(8 * zoom + 1, area.Height / 2));
            using var back = new SolidBrush(Color.FromArgb((int)Math.Round(hides * 2.55), look.BackColor ?? now.Palette.Background));
            g.FillPath(back, shape);
        }
        // The network first: where the texts are large, one of them may reach its socket, and it's the text that's to be read.
        if (plan.Places.TryGetValue(BoardSpot.Network, out var network))
            Network(network);
        foreach (var spot in said)
        {
            var room = Of(_pills[spot.Spot]);
            var (font, its) = (FontFor(spot), LookOf(spot.Spot));
            // As wide as its text, but not another width with each reading.
            float width = Math.Min(room.Width, MathF.Ceiling((Measure(spot.Text, font).Width + 20 * zoom) / 8) * 8);
            covers.Add(new RectangleF(room.X + (room.Width - width) / 2, room.Y, width, room.Height));
            over.Add(Rectangle.Round(RectangleF.Inflate(covers[^1], 1, 1)));
            Pill(covers[^1], its);
            Text(spot.Text, font, new PointF(room.X + room.Width / 2, room.Y + room.Height / 2 + font.Size * 0.05f), spot.Color, look: its);
        }

        var wheels = new List<BoardMotion.Wheel>();
        if (plan.Places.TryGetValue(BoardSpot.Fans, out var fans) && now.Fans.Length > 0)
            Fans(Of(fans.Area));

        if (now.Look.Moves)
            Motion.Set(runs, wheels, zoom, covers, rotors, shakers, over);
        else
        {
            // Nothing is to move: then the dots and the blades are part of it, where they are. A part can shake all the same.
            Motion.Set(runs, wheels, zoom, covers);
            Still();
            Motion.Set([], [], zoom, covers, null, shakers, over);
        }
        return;

        // Something by itself, on nothing: a part that shakes is drawn over the rest, wherever it is just then.
        int[] Alone(Rectangle bounds, Action<Graphics> draw)
        {
            using var alone = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppPArgb);
            using (var to = Graphics.FromImage(alone))
            {
                (to.SmoothingMode, to.PixelOffsetMode) = (SmoothingMode.AntiAlias, PixelOffsetMode.Half);
                to.TranslateTransform(-bounds.X, -bounds.Y);
                draw(to);
            }
            var pixels = new int[bounds.Width * bounds.Height];
            var bits = alone.LockBits(new Rectangle(Point.Empty, bounds.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
            alone.UnlockBits(bits);
            return pixels;
        }

        // What comes in from the internet and what goes out: numbers beside the board, and a line each to a socket at its edge.
        void Network(BoardPlace place)
        {
            bool isLeft = place.Middle.X < 0, isRight = place.Middle.X > BoardPlace.Board;
            var (area, its) = (Of(place.Area), LookOf(BoardSpot.Network));
            if (!isLeft && !isRight)
                Pill(area, its);
            // The number has two thirds of it, and the line the rest, or what's left.
            const string longest = "00.0 MB/s";
            float across = Math.Max(3, 7 * zoom), room = area.Width * 0.64f - across * 2.8f - 4 * zoom;
            int height = Enumerable.Range(0, 5).Select(i => Small + 2 - 2 * i).FirstOrDefault(h => Measure(longest, Usual(its, h)).Width <= room, Small - 6);
            var (small, large) = (FontOf(its, Math.Min(height, Small)), FontOf(its, height));
            // The lines are where they are with texts of the usual size. Larger ones need more room, and take it away from the board.
            float usual = across * 2.8f + 4 * zoom + Measure(longest, Usual(its, height)).Width, arrow = across * Larger(its), needs = arrow * 2.8f + 4 * zoom + Measure(longest, large).Width; // the arrows are as large as what they're with
            float from = isRight ? area.Right - usual - 4 * zoom : area.X + 4 * zoom, start = isLeft ? from - (needs - usual) : from, row = area.Height / 3;
            Text("Network", small, new PointF(start + needs / 2, area.Y + row * 0.5f), now.Palette.Peak, look: its);
            float outer = isRight ? from - 8 * zoom : from + usual + 4 * zoom, edge = isLeft ? X(16) : isRight ? X(BoardPlace.Board - 16) : area.Right - 8 * zoom;
            if (isLeft || isRight)
            {
                var socket = new RectangleF(isLeft ? edge : edge - 34 * zoom, area.Y + row * 1.5f - 20 * zoom, 34 * zoom, row + 40 * zoom);
                Pill(socket);
                using var shape = Chrome.Rounded(socket, 5 * zoom);
                using var around = new Pen(Color.FromArgb(190, now.Accent), Math.Max(1, 2.4f * zoom));
                g.DrawPath(around, shape);
            }
            foreach (var (speed, y, comesIn, key) in new[] { (now.Down, area.Y + row * 1.5f, true, "net down"), (now.Up, area.Y + row * 2.5f, false, "net up") })
            {
                float left = start + arrow;
                using (var pen = new Pen(now.Accent, Math.Max(1.2f, 2.6f * zoom * Larger(its))) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    float tip = comesIn ? arrow : -arrow; // Not every font has arrows.
                    g.DrawLine(pen, left, y - tip, left, y + tip);
                    g.DrawLines(pen, new PointF[] { new(left - arrow * 0.7f, y + tip * 0.3f), new(left, y + tip), new(left + arrow * 0.7f, y + tip * 0.3f) });
                }
                Text(speed, large, new PointF(left + arrow * 1.8f, y + large.Size * 0.05f), now.Palette.Normal, StringAlignment.Near, its);
                if ((isRight ? outer - edge : edge - outer) < 6)
                    continue;
                var way = new[] { new PointF(outer, y), new PointF(edge, y) };
                Run(key, comesIn ? way : way.Reverse().ToArray(), now.Accent);
            }
        }

        // A name can be longer than there's room for.
        string Cut(string text, Font font, float room)
        {
            for (int length = text.Length; length > 1; length--)
            {
                string its = length == text.Length ? text : text[..length].TrimEnd() + "…";
                if (Measure(its, font).Width <= room)
                    return its;
            }
            return "";
        }

        // One below the other, or side by side, as their place is.
        void Fans(RectangleF area)
        {
            bool upright = area.Height >= area.Width;
            // How large the wheels are goes by texts of the usual size: larger ones are just larger.
            var its = LookOf(BoardSpot.Fans);
            var (small, large) = (Usual(its, Small - 1), Usual(its, Small + 2));
            float room = (upright ? area.Height : area.Width) / now.Fans.Length, texts = (small.Height + large.Height) * 0.96f;
            // With little room, the texts are beside the fan.
            bool beside = upright && room < texts + 60 * zoom;
            float radius = beside ? Math.Min(room * 0.40f, area.Width * 0.2f) : Math.Min(58 * zoom * now.Look.PartScale, Math.Min((upright ? room : area.Height) - texts - 6 * zoom, upright ? area.Width : room - 8 * zoom) / 2);
            radius = Math.Max(5, radius);
            // However small the window is, the speeds are to be seen whole.
            float across = beside ? area.Width - radius * 2 - 12 * zoom : upright ? area.Width : room - 8 * zoom, widest = now.Fans.Append(new("", "", "0,000 rpm")).Max(f => Measure(f.Speed, large).Width);
            float fits = widest > across ? Math.Max(6, large.Size * across / widest) : 0;
            (small, large) = fits > 0 ? (Exactly(its, fits * Larger(its)), Exactly(its, fits * Larger(its))) : (FontOf(its, Small - 1), FontOf(its, Small + 2));
            for (int i = 0; i < now.Fans.Length; i++)
            {
                var cell = upright ? new RectangleF(area.X, area.Y + i * room, area.Width, room) : new RectangleF(area.X + i * room, area.Y, room, area.Height);
                var middle = beside ? new PointF(cell.X + radius + 2 * zoom, cell.Y + room / 2) : new PointF(cell.X + cell.Width / 2, cell.Y + radius + 3 * zoom);
                using (var light = new SolidBrush(Color.FromArgb(30, now.Accent)))
                    foreach (float more in new[] { 1.22f, 1.12f })
                        g.FillEllipse(light, middle.X - radius * more, middle.Y - radius * more, radius * 2 * more, radius * 2 * more);
                using (var back = new SolidBrush(Look.Mix(now.Palette.Background, now.Accent, 0.06)))
                    g.FillEllipse(back, middle.X - radius, middle.Y - radius, radius * 2, radius * 2);
                using (var ring = new Pen(now.Accent, Math.Max(1, 2.4f * zoom)))
                    g.DrawEllipse(ring, middle.X - radius, middle.Y - radius, radius * 2, radius * 2);
                wheels.Add(new BoardMotion.Wheel($"fan {now.Fans[i].Id}", middle, radius * 0.94f, now.Accent));
                if (beside)
                {
                    float left = cell.X + radius * 2 + 12 * zoom;
                    Text(Cut(now.Fans[i].Name, small, Math.Max(cell.Right - left, cell.Width * Larger(its) - radius * 2)), small, new PointF(left, middle.Y - small.Height * 0.48f), now.Palette.Peak, StringAlignment.Near, its);
                    Text(now.Fans[i].Speed, large, new PointF(left, middle.Y + large.Height * 0.44f), now.Palette.Normal, StringAlignment.Near, its);
                    continue;
                }
                Text(Cut(now.Fans[i].Name, small, cell.Width * Math.Max(1, Larger(its))), small, new PointF(middle.X, middle.Y + radius + 6 * zoom + small.Height * 0.5f), now.Palette.Peak, look: its);
                Text(now.Fans[i].Speed, large, new PointF(middle.X, middle.Y + radius + 6 * zoom + small.Height * 0.95f + large.Height * 0.5f), now.Palette.Normal, look: its);
            }
        }

        // Nothing is to move: then the dots and the blades are part of it.
        void Still()
        {
            var bits = _still!.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            var pixels = new int[size.Width * size.Height];
            Marshal.Copy(bits.Scan0, pixels, 0, pixels.Length);
            Motion.Draw(pixels, size, Point.Empty, new List<Rectangle>());
            Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length);
            _still.UnlockBits(bits);
        }
    }

    /// <summary>Where a part's picture is in its place: as large as goes into it. A drive's is turned if it's upright and the picture isn't, or the other way around.</summary>
    private static (Rectangle Area, bool Turned) Fitted(Rectangle place, BoardSpot spot, ShownPicture picture)
    {
        if (picture.Width <= 0 || picture.Height <= 0)
            return (place, false);
        bool turned = spot is >= BoardSpot.Drive1 and <= BoardSpot.Drive4 && place.Width > place.Height != picture.Width > picture.Height;
        var (w, h) = turned ? (picture.Height, picture.Width) : (picture.Width, picture.Height);
        double fits = Math.Min(place.Width / (double)w, place.Height / (double)h);
        var size = new Size((int)Math.Round(w * fits), (int)Math.Round(h * fits));
        return (new Rectangle(place.X + (place.Width - size.Width) / 2, place.Y + (place.Height - size.Height) / 2, size.Width, size.Height), turned);
    }

    /// <summary>What a line is called in <see cref="Motion"/>.</summary>
    public static string KeyOf(BoardPlan.Wire wire) => $"{wire.From} {wire.To} {wire.Number}";

    /// <summary>The lines there are.</summary>
    public IReadOnlyList<BoardPlan.Wire> Wires => _wires;

    /// <summary>The memory as it's seen from above: a bar for each module, as full as the memory is, in the slots that have one.</summary>
    private void Memory(Graphics g, RectangleF area, string slots, SpotNow now, PictureLook look, float zoom, Rectangle board)
    {
        if (slots.Length == 0)
            slots = "11";
        bool upright = area.Height >= area.Width;
        float pitch = (upright ? area.Width : area.Height) / (slots.Length - 0.35f), wide = pitch * 0.65f, long_ = upright ? area.Height : area.Width;
        float full = look.Fill && now.Level.Load is int percent ? Math.Clamp(percent, 0, 100) / 100f : 1;
        RectangleF Bar(int i, float from, float to) => upright ? new(area.X + i * pitch, area.Y + long_ * (1 - to), wide, long_ * (to - from)) : new(area.X + long_ * from, area.Y + i * pitch, long_ * (to - from), wide);
        var solid = Look.Mix(now.Color, Color.Black, 0.14); // a photo isn't that bright either
        void Fill(RectangleF bar, Color color)
        {
            using var shape = Chrome.Rounded(bar, Math.Min(4 * zoom + 0.5f, Math.Min(bar.Width, bar.Height) / 2));
            using var brush = new SolidBrush(color);
            g.FillPath(brush, shape);
        }
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != '1')
            {
                Fill(Bar(i, 0, 1), Color.FromArgb(110, 0x1A, 0x1D, 0x23)); // empty
                continue;
            }
            foreach (var (more, alpha) in new[] { (9f, 22), (6f, 34), (3f, 52) })
                if (full * long_ > 2)
                    Fill(RectangleF.Inflate(Bar(i, 0, full), more * zoom, more * zoom), Color.FromArgb(alpha, now.Color));
            Fill(Bar(i, 0, 1), Color.FromArgb(0x2E, 0x32, 0x3A));
            if (full * long_ > 2)
                Fill(Bar(i, 0, full), solid);
            // The module's edge.
            using var edge = new Pen(Color.FromArgb(80, Color.White), Math.Max(1, 2.2f * zoom));
            var bar = Bar(i, 0.02f, 0.98f);
            if (upright)
                g.DrawLine(edge, bar.X + bar.Width / 2, bar.Top, bar.X + bar.Width / 2, bar.Bottom);
            else
                g.DrawLine(edge, bar.Left, bar.Y + bar.Height / 2, bar.Right, bar.Y + bar.Height / 2);
        }
    }

    /// <summary>
    /// Where the texts go: over or under what they're about, or beside it, wherever there's room. In what has no picture
    /// they're in the middle of its place.
    /// </summary>
    internal static Dictionary<BoardSpot, Rectangle> Pills(IReadOnlyDictionary<BoardSpot, Rectangle> parts, Rectangle canvas, IReadOnlyList<(BoardSpot Spot, Size Size, bool Inside)> texts)
    {
        const int gap = 6;
        var pills = new Dictionary<BoardSpot, Rectangle>();
        // What's only a text is nowhere else in its place.
        var things = parts.Where(p => !texts.Any(t => t.Inside && t.Spot == p.Key)).Select(p => p.Value).ToList();
        canvas.Inflate(-2, -2);
        foreach (var (spot, size, inside) in texts.OrderBy(t => !t.Inside))
        {
            var place = parts[spot];
            Rectangle At(int x, int y) => new(new Point(Math.Clamp(x, canvas.Left, Math.Max(canvas.Left, canvas.Right - size.Width)), Math.Clamp(y, canvas.Top, Math.Max(canvas.Top, canvas.Bottom - size.Height))), size);
            int middle = place.X + (place.Width - size.Width) / 2, center = place.Y + (place.Height - size.Height) / 2;
            Rectangle over = At(middle, place.Top - gap - size.Height), under = At(middle, place.Bottom + gap), at = At(middle, center);
            if (inside)
            {
                // On the board's edge it would be half beside it.
                if (place.Left >= 0 && place.Right <= BoardPlace.Board)
                    at.X = Math.Clamp(at.X, 8, Math.Max(8, BoardPlace.Board - 8 - size.Width));
                pills[spot] = at;
                continue;
            }
            Rectangle[] beside = [At(place.Right + gap, center), At(place.Left - gap - size.Width, center)];
            var (left, right) = (place.Left, place.Right - size.Width);
            Rectangle[] ways = [.. spot is BoardSpot.Cpu or BoardSpot.Ram ? new[] { over, under } : [under, over],
                At(left, under.Y), At(right, under.Y), At(left, over.Y), At(right, over.Y), .. beside, at];
            // The first that's clear of everything else, or the one that covers least.
            pills[spot] = ways.MinBy(way => things.Sum(p => Covered(way, p)) + 2L * pills.Values.Sum(p => Covered(way, p)));
        }
        return pills;

        static long Covered(Rectangle a, Rectangle b)
        {
            var both = Rectangle.Intersect(a, b);
            return (long)both.Width * both.Height;
        }
    }

    // ---- light and dark --------------------------------------------------------------------

    /// <summary>The board, darker, and with less color of its own.</summary>
    private static Bitmap Darker(Pixels photo, double light)
    {
        var data = new int[photo.Data.Length];
        for (int i = 0; i < data.Length; i++)
        {
            int v = photo.Data[i], a = v >>> 24;
            if (a == 0)
                continue;
            double r = v >> 16 & 255, g = v >> 8 & 255, b = v & 255, gray = 0.299 * r + 0.587 * g + 0.114 * b;
            int C(double c, int cool) => (int)Math.Clamp(((c * 0.4 + gray * 0.6) * light + cool * (1 - light) * 2.4) * a / 255 + 0.5, 0, a);
            data[i] = a << 24 | C(r, 11) << 16 | C(g, 15) << 8 | C(b, 24);
        }
        return Multiplied(photo.Width, photo.Height, data);
    }

    private static Bitmap Multiplied(int width, int height, int[] data)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        var bits = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(data, 0, bits.Scan0, data.Length);
        bitmap.UnlockBits(bits);
        return bitmap;
    }

    /// <summary>The light around a part: its color, in the picture's shape, and weaker with the distance.</summary>
    private Bitmap? LightOf(BoardSpot spot, string picture, bool turned, Size inner, int around, Color color, Func<string, Pixels?> source)
    {
        string key = $"{picture} {turned} {inner} {around}";
        bool known = _lights.TryGetValue(spot, out var ready) && ready.Key == key;
        if (known && ready.Color == color)
            return ready.Light;
        int width = inner.Width + 2 * around, height = inner.Height + 2 * around;
        byte[] shape;
        if (known)
            shape = ready.Shape;
        else
        {
            if (source(picture) is not { } photo)
                return null;
            var sized = (turned ? photo.Turned(1) : photo).Sized(inner.Width, inner.Height);
            shape = new byte[width * height];
            for (int y = 0; y < inner.Height; y++)
                for (int x = 0; x < inner.Width; x++)
                    shape[(y + around) * width + x + around] = (byte)(sized.Data[y * inner.Width + x] >>> 24);
            shape = Blurred(shape, width, height, Math.Max(1, around / 3));
        }
        if (_lights.Remove(spot, out var old))
            old.Light.Dispose();
        var data = new int[width * height];
        for (int i = 0; i < data.Length; i++)
        {
            // Half of it reaches the edge: that's to be bright still.
            double strong = 0.85 * Math.Min(1, shape[i] / 160.0);
            int C(int c) => (int)(c * strong + 0.5);
            data[i] = C(255) << 24 | C(color.R) << 16 | C(color.G) << 8 | C(color.B);
        }
        var light = Multiplied(width, height, data);
        _lights[spot] = (key, shape, color, light);
        return light;
    }

    /// <summary>Three times the average of what's around each pixel: that's nearly how light spreads.</summary>
    private static byte[] Blurred(byte[] shape, int width, int height, int radius)
    {
        var to = new byte[shape.Length];
        for (int pass = 0; pass < 6; pass++) // along the rows, and along the columns
        {
            bool rows = pass % 2 == 0;
            var (lines, length, step, next) = rows ? (height, width, 1, width) : (width, height, width, 1);
            for (int line = 0; line < lines; line++)
            {
                int start = line * next, sum = 0, all = 2 * radius + 1;
                int At(int i) => i < 0 || i >= length ? 0 : shape[start + i * step];
                for (int i = -radius; i <= radius; i++)
                    sum += At(i);
                for (int i = 0; i < length; i++)
                {
                    to[start + i * step] = (byte)(sum / all);
                    sum += At(i + radius + 1) - At(i - radius);
                }
            }
            (shape, to) = (to, shape);
        }
        return shape;
    }
}
