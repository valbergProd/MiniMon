using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MiniMon;

/// <summary>
/// MiniMon's own pictures of hardware: what's shown until there's a photo of it, or if the user wants none. Drawn by
/// what's known of it: how many fans a card has, what a processor of its socket looks like, how many memory modules there are,
/// what kind of drive it is, how large a motherboard. None has a maker's look or sign.
/// </summary>
internal static partial class Drawings
{
    private static readonly Color Gold = Color.FromArgb(0xD2, 0xA8, 0x4C), Board = Color.FromArgb(0x20, 0x3A, 0x33);

    /// <summary>Changes with everything the drawing depends on.</summary>
    public static string IdOf(HardwarePart part) => $"drawn {part.Kind} {part.Family} {part.Count} {part.Name}";

    public static Size SizeOf(HardwarePart part) => part.Kind switch
    {
        PictureKind.GraphicsCard => part.Family == "1 fan" ? new(620, 400) : new(900, 400),
        PictureKind.Laptop => new(900, 580),
        PictureKind.Memory => new((part.Family == HardwarePart.Short ? 540 : 860) + 30 * (Modules(part) - 1), 236 + 58 * (Modules(part) - 1)),
        PictureKind.Drive => part.Family switch { DriveModels.Stick => new(900, 250), DriveModels.Box => new(900, 630), DriveModels.SmallDisk => new(640, 900), _ => new(640, 926) },
        PictureKind.Motherboard => part.Family switch { HardwareParts.MiniItx => new(720, 720), HardwareParts.MicroAtx => new(800, 800), _ => new(800, 990) },
        _ => part.Family switch { "LGA1700" or "LGA1851" => new(620, 744), "chip" => new(860, 560), _ => new(680, 680) },
    };

    private static int Modules(HardwarePart part) => Math.Clamp(part.Count, 1, 4);

    public static Pixels Draw(HardwarePart part)
    {
        var size = SizeOf(part);
        using var bitmap = new Bitmap(size.Width, size.Height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            switch (part.Kind)
            {
                case PictureKind.GraphicsCard: Card(g, size, part.Family switch { "1 fan" => 1, "2 fans" => 2, _ => 3 }); break;
                case PictureKind.Memory: Memory(g, size, Modules(part), part.Family); break;
                case PictureKind.Laptop: Laptop(g); break;
                case PictureKind.Drive when part.Family == DriveModels.Stick: Stick(g, size, part.Name); break;
                case PictureKind.Drive when part.Family == DriveModels.Box: FlatDrive(g, size, part.Name); break;
                case PictureKind.Drive: HardDisk(g, size); break;
                case PictureKind.Motherboard: Motherboard(g, size, part.Family); break;
                default: Processor(g, size, part.Family, part.Name); break;
            }
        }
        return Pixels.From(bitmap);
    }

    // ---- brushes and shapes ----------------------------------------------------------------

    private static Color Gray(int light, int alpha = 255) => Color.FromArgb(alpha, light, Math.Min(255, light + 1), Math.Min(255, light + 4));

    private static void Fill(Graphics g, GraphicsPath shape, Color top, Color bottom, float angle = 90)
    {
        var area = shape.GetBounds();
        area.Inflate(1, 1);
        using var brush = new LinearGradientBrush(area, top, bottom, angle);
        g.FillPath(brush, shape);
    }

    private static void Outline(Graphics g, GraphicsPath shape, Color color, float width)
    {
        using var pen = new Pen(color, width) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, shape);
    }

    private static GraphicsPath Polygon(params float[] xy)
    {
        var path = new GraphicsPath();
        path.AddPolygon(xy.Chunk(2).Select(p => new PointF(p[0], p[1])).ToArray());
        return path;
    }

    private static GraphicsPath Rounded(float x, float y, float width, float height, float radius) => Chrome.Rounded(new RectangleF(x, y, width, height), radius);

    private static GraphicsPath Circle(float x, float y, float radius)
    {
        var path = new GraphicsPath();
        path.AddEllipse(x - radius, y - radius, 2 * radius, 2 * radius);
        return path;
    }

    private static void Box(Graphics g, Color color, float x, float y, float width, float height)
    {
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, x, y, width, height);
    }

    /// <summary>An edge connector: a strip of the board, with its contacts and the gap that shows which way it goes in.</summary>
    private static void Contacts(Graphics g, float x, float y, float width, float height, float gapAt, float step)
    {
        Box(g, Board, x, y, width, height);
        for (float at = x + step / 2; at + step * 0.6f < x + width; at += step)
        {
            if (Math.Abs(at - x - gapAt) < step * 1.1f)
                continue;
            Box(g, Gold, at, y + height * 0.16f, step * 0.62f, height * 0.84f);
        }
        g.CompositingMode = CompositingMode.SourceCopy;
        Box(g, Color.Transparent, x + gapAt - step * 0.35f, y + height * 0.25f, step * 0.9f, height);
        g.CompositingMode = CompositingMode.SourceOver;
    }

    // ---- a graphics card -------------------------------------------------------------------

    private static void Card(Graphics g, Size size, int fans)
    {
        float w = size.Width, right = w - 14, top = 34, bottom = 338, middle = (top + bottom) / 2;
        // The bracket it's screwed to the case with.
        using (var bracket = Polygon(16, 6, 34, 6, 34, 366, 28, 394, 18, 394, 16, 366))
            Fill(g, bracket, Gray(0xC8), Gray(0x7C));
        using (var ear = Polygon(0, 6, 34, 6, 34, 16, 0, 16))
            Fill(g, ear, Gray(0xD4), Gray(0x9A));
        Contacts(g, 150, bottom - 4, Math.Min(330, w * 0.42f), 34, 74, 11);
        Box(g, Gray(0x1C), right - 210, top - 15, 104, 22); // where the power goes in
        Box(g, Gray(0x55), right - 200, top - 15, 84, 4);

        // The board behind, then the cover with its slanted corners.
        using (var back = Polygon(34, top - 8, right - 34, top - 8, right - 6, top + 16, right - 6, bottom - 6, 34, bottom - 6))
            Fill(g, back, Gray(0x66), Gray(0x30));
        using (var cover = Polygon(34, top, right - 46, top, right, top + 42, right, bottom - 34, right - 40, bottom, 62, bottom, 34, bottom - 26))
        {
            Fill(g, cover, Gray(0x62), Gray(0x2C));
            Outline(g, cover, Gray(0x86), 2.5f);
        }

        float span = right - 34;
        var at = FansOf(size, fans);
        for (int i = 0; i < fans; i++)
        {
            float x = at[i].X, y = at[i].Y, radius = at[i].Radius;
            // Between two fans, a wedge above and one below.
            if (i > 0)
            {
                float between = 34 + span * i / fans;
                using var above = Polygon(between - 58, top + 7, between + 58, top + 7, between + 20, top + 62, between - 20, top + 62);
                Fill(g, above, Gray(0xA2), Gray(0x58));
                using var below = Polygon(between - 58, bottom - 7, between + 58, bottom - 7, between + 20, bottom - 62, between - 20, bottom - 62);
                Fill(g, below, Gray(0x3C), Gray(0x70));
            }
            Fan(g, x, y, radius, turned: i * 0.31f);
        }
        // Light along the upper edge.
        using var light = new Pen(Gray(0xE8, 130), 3);
        g.DrawLine(light, 40, top + 3, right - 50, top + 3);
    }

    /// <summary>Where the fans of a drawn card are, and how large with their rings.</summary>
    private static FanAt[] FansOf(Size size, int fans) =>
        Enumerable.Range(0, fans).Select(i => new FanAt(34 + (size.Width - 14 - 34) * (i + 0.5f) / fans, (34 + 338) / 2f, fans == 1 ? 138 : 134)).ToArray();

    /// <summary>What turns of them in the drawing of a card: the blades and the hub, inside the ring.</summary>
    public static IReadOnlyList<FanAt> FansOf(HardwarePart card) => card.Kind != PictureKind.GraphicsCard ? []
        : FansOf(SizeOf(card), card.Family switch { "1 fan" => 1, "2 fans" => 2, _ => 3 }).Select(f => f with { Radius = f.Radius - 3.5f }).ToArray();

    private static void Fan(Graphics g, float x, float y, float radius, float turned)
    {
        using (var ring = Circle(x, y, radius))
        {
            Fill(g, ring, Gray(0x22), Gray(0x10));
            Outline(g, ring, Gray(0x8C), 5);
        }
        const int blades = 11;
        float hub = radius * 0.33f, tip = radius * 0.95f;
        for (int b = 0; b < blades; b++)
        {
            double start = turned + b * 2 * Math.PI / blades;
            PointF At(double r, double angle) => new((float)(x + r * Math.Cos(angle)), (float)(y + r * Math.Sin(angle)));
            // Each blade leans forward, more the further out.
            var front = Enumerable.Range(0, 13).Select(i => i / 12.0).Select(t => At(hub * 0.8 + (tip - hub * 0.8) * t, start + 0.62 * Math.Pow(t, 1.5))).ToList();
            var behind = Enumerable.Range(0, 13).Select(i => 1 - i / 12.0).Select(t => At(hub * 0.8 + (tip - hub * 0.8) * t, start + 0.36 + 0.62 * Math.Pow(t, 1.25) + 0.06 * t)).ToList();
            using var blade = new GraphicsPath();
            blade.AddPolygon(front.Concat(behind).ToArray());
            // The light is up and to the left.
            double facing = (Math.Cos(start + 0.6 + 2.36) + 1) / 2;
            using var brush = new LinearGradientBrush(front[0], front[^1], Gray((int)(0x34 + 0x2C * facing)), Gray((int)(0x62 + 0x46 * facing)));
            brush.WrapMode = WrapMode.TileFlipXY;
            g.FillPath(brush, blade);
            using var edge = new Pen(Gray((int)(0x80 + 0x4C * facing), 210), 2.2f);
            g.DrawLines(edge, front.ToArray());
        }
        using (var center = Circle(x, y, hub))
        {
            Fill(g, center, Gray(0x74), Gray(0x26), 60);
            Outline(g, center, Gray(0x9C), 3);
        }
        using var cap = Circle(x, y, hub * 0.62f);
        Fill(g, cap, Gray(0x2C), Gray(0x5C), 60);
    }

    // ---- memory ----------------------------------------------------------------------------

    private static void Memory(Graphics g, Size size, int modules, string family)
    {
        for (int i = modules - 1; i >= 0; i--)
        {
            var before = g.Save();
            g.TranslateTransform(30 * i, 58 * (modules - 1 - i));
            if (family == HardwarePart.Short)
                ShortModule(g, i * 0x0A);
            else
                Module(g, family, i * 0x0A);
            g.Restore(before);
        }
    }

    /// <summary>One for laptops: its chips can be seen, and there's a label across them.</summary>
    private static void ShortModule(Graphics g, int darker)
    {
        const float w = 540, h = 236;
        Contacts(g, 12, h - 34, w - 24, 34, (w - 24) * 0.46f, 9.5f);
        using (var board = Rounded(2, 2, w - 5, h - 34, 6))
        {
            Fill(g, board, Board, Look.Mix(Board, Color.Black, 0.3));
            Outline(g, board, Look.Mix(Board, Color.White, 0.28), 2.5f);
        }
        for (int i = 0; i < 4; i++)
        {
            using var chip = Rounded(32 + i * 122, 34, 108, 118, 4);
            Fill(g, chip, Gray(0x50 - darker), Gray(0x2A - darker), 60);
            Outline(g, chip, Gray(0x74 - darker), 2);
        }
        for (int i = 0; i < 14; i++)
            Box(g, Gray(0xA8 - darker), 34 + i * 34, 166, 17, 9);
        using (var label = Rounded(74, 60, 392, 66, 4))
            Fill(g, label, Gray(0xEC - darker), Gray(0xC4 - darker));
        foreach (var (y, wide) in new[] { (74, 236), (90, 190), (106, 212) })
            Box(g, Gray(0x6A - darker), 92, y, wide, 6);
        Box(g, Gray(0x3C - darker), 404, 70, 46, 46);
    }

    private static void Module(Graphics g, string family, int darker)
    {
        const float w = 860, h = 236;
        Contacts(g, 14, h - 34, w - 28, 34, family == "DDR5" ? (w - 28) * 0.5f : (w - 28) * 0.54f, 9.5f);
        using (var board = Polygon(4, 60, w - 4, 60, w - 4, h - 30, 4, h - 30))
            Fill(g, board, Board, Look.Mix(Board, Color.Black, 0.3));
        using (var cooler = Polygon(0, 46, 120, 46, 158, 12, 330, 12, 352, 30, w - 352, 30, w - 330, 12, w - 158, 12, w - 120, 46, w, 46, w, h - 52, w - 26, h - 36, 26, h - 36, 0, h - 52))
        {
            Fill(g, cooler, Gray(0x72 - darker), Gray(0x30 - darker));
            Outline(g, cooler, Gray(0x9A - darker), 2.5f);
        }
        // A lighter field in the middle, and grooves on both sides of it.
        using (var field = Polygon(286, 62, w - 286, 62, w - 330, h - 66, 330, h - 66))
        {
            Fill(g, field, Gray(0xA8 - darker), Gray(0x5C - darker));
            Outline(g, field, Gray(0xBE - darker), 2);
        }
        for (int i = 0; i < 4; i++)
        {
            float x = 60 + i * 52;
            foreach (bool mirrored in new[] { false, true })
            {
                float M(float at) => mirrored ? w - at : at;
                using var groove = Polygon(M(x), 72, M(x + 22), 72, M(x + 62), h - 62, M(x + 40), h - 62);
                Fill(g, groove, Gray(0x26 - darker / 2), Gray(0x44 - darker / 2));
            }
        }
        Engrave(g, family, new RectangleF(330, 66, w - 660, h - 136), Gray(0x2A), 46);
        using var light = new Pen(Gray(0xF0, 120), 3);
        g.DrawLines(light, new PointF[] { new(4, 49), new(121, 49), new(159, 15), new(329, 15), new(351, 33), new(w - 351, 33), new(w - 329, 15), new(w - 159, 15), new(w - 121, 49), new(w - 4, 49) });
    }

    // ---- processors ------------------------------------------------------------------------

    private static void Processor(Graphics g, Size size, string family, string name)
    {
        if (family == "chip")
        {
            Chip(g, size);
            return;
        }
        float w = size.Width, h = size.Height;
        using (var board = Rounded(2, 2, w - 5, h - 5, 14))
        {
            Fill(g, board, Color.FromArgb(0x2E, 0x6B, 0x5C), Color.FromArgb(0x17, 0x40, 0x37), 65);
            Outline(g, board, Color.FromArgb(0x5C, 0x9A, 0x8A), 3);
        }
        using (var corner = Polygon(20, h - 20, 66, h - 20, 20, h - 66))
        using (var gold = new SolidBrush(Gold))
            g.FillPath(gold, corner);
        // Small parts along the edges.
        for (int i = 0; i < 7; i++)
        {
            float along = h * (0.28f + 0.072f * i);
            Box(g, Gray(0xB0), 14, along, 20, 11);
            Box(g, Gray(0xB0), w - 34, along, 20, 11);
        }

        using var lid = LidOf(family, w, h);
        if (family == "AM5") // the parts that stand in the lid's gaps
        {
            foreach (var (x, y) in new[] { (w / 2 - 34, 48f), (w / 2 - 34, h - 84), (48f, h / 2 - 26), (w - 92, h / 2 - 26) })
                for (int i = 0; i < 4; i++)
                    Box(g, Gray(0xA0), x + i % 2 * 36, y + i / 2 * 24, 26, 13);
        }
        Fill(g, lid, Gray(0xE2), Gray(0x86), 55);
        Outline(g, lid, Gray(0x66), 3);
        // The raised part in the middle, with its name as if by laser.
        float edge = family is "AM4" or "AM3" ? 66 : family == "AM5" ? 150 : 96;
        using (var plate = Rounded(edge, edge * 0.9f, w - 2 * edge, h - 1.8f * edge, 20))
        {
            Fill(g, plate, Gray(0xCC), Gray(0xF0), 55);
            Outline(g, plate, Gray(0xFA, 170), 3);
        }
        Engrave(g, name.Replace(" Core ", " Core\n").Replace(" Ryzen ", " Ryzen\n").Replace("Threadripper ", "Threadripper\n"), new RectangleF(edge + 22, edge, w - 2 * edge - 44, h - 2 * edge), Gray(0x3E), 58);
    }

    private static GraphicsPath LidOf(string family, float w, float h) => family switch
    {
        "LGA1700" or "LGA1851" => Polygon(80, 44, w - 80, 44, w - 62, 62, w - 62, 184, w - 40, 206, w - 40, h - 206, w - 62, h - 184, w - 62, h - 62, w - 80, h - 44,
            80, h - 44, 62, h - 62, 62, h - 184, 40, h - 206, 40, 206, 62, 184, 62, 62),
        "LGA1200" or "LGA1151" or "LGA1155" or "LGA2011" => Polygon(92, 62, 196, 62, 214, 40, w - 214, 40, w - 196, 62, w - 92, 62, w - 74, 80, w - 74, h - 80, w - 92, h - 62,
            w - 196, h - 62, w - 214, h - 40, 214, h - 40, 196, h - 62, 92, h - 62, 74, h - 80, 74, 80),
        "AM5" => Octopus(w, h),
        _ => Rounded(38, 38, w - 77, h - 77, 26),
    };

    /// <summary>The lid of an AM5 processor: eight arms with gaps between them.</summary>
    private static GraphicsPath Octopus(float w, float h)
    {
        const float o = 40, gap = 92, deep = 58;
        float cx = w / 2, cy = h / 2, a = (w - 2 * o) / 2;
        // One side, from its left corner to its right, seen from the middle; then turned for the other three.
        var side = new PointF[]
        {
            new(-a + 26, -a), new(-a + 96, -a), new(-a + 96, -a + 30), new(-a + 138, -a + 30), new(-a + 138, -a),
            new(-gap / 2, -a), new(-gap / 2, -a + deep), new(gap / 2, -a + deep), new(gap / 2, -a),
            new(a - 138, -a), new(a - 138, -a + 30), new(a - 96, -a + 30), new(a - 96, -a), new(a - 26, -a), new(a, -a + 26),
        };
        var all = new List<PointF>();
        for (int turn = 0; turn < 4; turn++)
            all.AddRange(side.Select(p => turn switch { 0 => p, 1 => new PointF(-p.Y, p.X), 2 => new PointF(-p.X, -p.Y), _ => new PointF(p.Y, -p.X) }));
        var path = new GraphicsPath();
        path.AddPolygon(all.Select(p => new PointF(p.X + cx, p.Y + cy)).ToArray());
        return path;
    }

    /// <summary>A processor that's soldered in: its silicon can be seen.</summary>
    private static void Chip(Graphics g, Size size)
    {
        float w = size.Width, h = size.Height;
        using (var board = Rounded(2, 2, w - 5, h - 5, 12))
        {
            Fill(g, board, Color.FromArgb(0x2A, 0x5E, 0x52), Color.FromArgb(0x15, 0x38, 0x30), 65);
            Outline(g, board, Color.FromArgb(0x55, 0x90, 0x80), 3);
        }
        using (var corner = Polygon(20, h - 20, 60, h - 20, 20, h - 60))
        using (var gold = new SolidBrush(Gold))
            g.FillPath(gold, corner);
        for (int i = 0; i < 10; i++)
        {
            Box(g, Gray(0xA8), w * (0.16f + 0.07f * i), 34, 24, 13);
            Box(g, Gray(0xA8), w * (0.16f + 0.07f * i), h - 47, 24, 13);
        }
        using var frame = Rounded(w * 0.14f, h * 0.19f, w * 0.72f, h * 0.62f, 8);
        Fill(g, frame, Gray(0x3A), Gray(0x20));
        foreach (var (x, wide) in new[] { (0.17f, 0.42f), (0.61f, 0.22f) })
        {
            using var die = Rounded(w * x, h * 0.24f, w * wide, h * 0.52f, 4);
            Fill(g, die, Gray(0xC4), Gray(0x62), 35);
            Outline(g, die, Gray(0xDC), 2);
        }
    }

    // ---- a laptop --------------------------------------------------------------------------

    private static void Laptop(Graphics g)
    {
        using (var lid = Rounded(112, 4, 676, 440, 18))
        {
            Fill(g, lid, Gray(0x6C), Gray(0x3A));
            Outline(g, lid, Gray(0x92), 3);
        }
        using (var screen = Rounded(130, 22, 640, 398, 6))
        {
            Fill(g, screen, Gray(0x9C), Gray(0x34), 40);
            var before = g.Save();
            g.SetClip(screen);
            // Hills, one behind the other.
            foreach (var (y, light) in new[] { (250, 0x7E), (300, 0x5E), (352, 0x3E) })
            {
                using var hill = new GraphicsPath();
                hill.AddCurve(new PointF[] { new(120, y + 40), new(250, y - 30), new(400, y + 22), new(560, y - 46), new(690, y + 6), new(790, y - 24) }, 0.5f);
                hill.AddLine(790, 430, 120, 430);
                hill.CloseFigure();
                Fill(g, hill, Gray(light + 0x18), Gray(light - 0x10));
            }
            using var sun = Circle(612, 118, 40);
            Fill(g, sun, Gray(0xF4), Gray(0xC6));
            g.Restore(before);
        }
        using (var hinge = Polygon(150, 442, 750, 442, 756, 456, 144, 456))
            Fill(g, hinge, Gray(0x24), Gray(0x3C));
        using (var deck = Polygon(116, 454, 784, 454, 884, 546, 16, 546))
        {
            Fill(g, deck, Gray(0x8E), Gray(0x62));
            Outline(g, deck, Gray(0xA8), 2);
        }
        // The keys, narrower further away, and the touchpad.
        for (int row = 0; row < 4; row++)
        {
            float y = 461 + row * 11.5f, inset = 100 - (y - 454) * 100 / 92 + 16, left = inset + 44, width = 900 - 2 * left;
            for (int key = 0; key < 14; key++)
                Box(g, Gray(0x26), left + width * key / 14 + 2, y, width / 14 - 4, 8.5f);
        }
        using (var pad = Polygon(364, 512, 536, 512, 544, 540, 356, 540))
            Outline(g, pad, Gray(0x50), 2);
        using var front = Polygon(16, 546, 884, 546, 880, 566, 862, 576, 38, 576, 20, 566);
        Fill(g, front, Gray(0x7E), Gray(0x36));
    }

    // ---- drives ----------------------------------------------------------------------------

    /// <summary>An SSD that's plugged straight into the motherboard: its chips under a label, contacts on the left, a gap for the screw on the right.</summary>
    private static void Stick(Graphics g, Size size, string name)
    {
        float w = size.Width, h = size.Height;
        // The contacts, with the gap that only lets it in the right way. They're on the right when its label can be read.
        Box(g, Board, w - 48, 14, 44, h - 28);
        for (float y = 20; y < h - 26; y += 11)
            if (y < h - 73 || y > h - 47)
                Box(g, Gold, w - 42, y, 38, 7);
        using (var board = Rounded(4, 3, w - 44, h - 7, 7))
        {
            Fill(g, board, Board, Look.Mix(Board, Color.Black, 0.35));
            Outline(g, board, Look.Mix(Board, Color.White, 0.3), 2.5f);
        }
        // Small parts beside the chips.
        for (int i = 0; i < 7; i++)
        {
            Box(g, Gray(0xA6), w - 73, 28 + i * 29, 11, 17);
            Box(g, Gray(0x7C), w - 88, 32 + i * 29, 8, 12);
        }
        // What controls it, and what it stores in.
        foreach (var (x, wide, light) in new[] { (w - 258, 158f, 0x58), (w - 526, 226f, 0x4A), (w - 782, 226f, 0x4A) })
        {
            using var chip = Rounded(x, 30, wide, h - 60, 6);
            Fill(g, chip, Gray(light), Gray(light - 0x26), 60);
            Outline(g, chip, Gray(light + 0x26), 2.5f);
        }
        using (var die = Rounded(w - 234, 62, 110, h - 124, 4))
        {
            Fill(g, die, Gray(0xBE), Gray(0x74), 45);
            Outline(g, die, Gray(0xD8), 2);
        }
        using (var label = Rounded(w - 800, 48, 516, h - 96, 5))
        {
            Fill(g, label, Gray(0xDE), Gray(0xA2), 70);
            Outline(g, label, Gray(0xF2), 2);
        }
        Box(g, Gray(0x3A), w - 786, 60, 13, h - 120);
        Engrave(g, name.Length > 0 && name != "SSD" ? name : "M.2 SSD", new RectangleF(w - 764, 54, 470, h - 108), Gray(0x26), 58);

        g.CompositingMode = CompositingMode.SourceCopy;
        using (var gone = new SolidBrush(Color.Transparent))
        {
            g.FillEllipse(gone, -20, h / 2 - 22, 44, 44);
            g.FillRectangle(gone, w - 46, h - 64, 46, 21);
        }
        g.CompositingMode = CompositingMode.SourceOver;
        using var ring = new Pen(Gold, 9);
        g.DrawArc(ring, -30, h / 2 - 32, 64, 64, -84, 168);
    }

    /// <summary>An SSD in a case of its own, as large as a laptop's hard disk.</summary>
    private static void FlatDrive(Graphics g, Size size, string name)
    {
        float w = size.Width, h = size.Height;
        // Where the cables go in.
        Box(g, Gray(0x20), w - 26, 96, 24, 292);
        Box(g, Gold, w - 14, 108, 8, 150);
        Box(g, Gold, w - 14, 282, 8, 94);
        using (var body = Rounded(3, 3, w - 24, h - 7, 26))
        {
            Fill(g, body, Gray(0x70), Gray(0x2E), 60);
            Outline(g, body, Gray(0x98), 4);
        }
        using (var top = Rounded(34, 34, w - 86, h - 69, 16))
        {
            Fill(g, top, Gray(0x46), Gray(0x70), 60);
            Outline(g, top, Gray(0x8A), 2.5f);
        }
        // Light that falls across it.
        using (var light = Polygon(470, 35, 640, 35, 330, h - 35, 160, h - 35))
            Fill(g, light, Gray(0xFF, 34), Gray(0xFF, 14));
        using (var stripe = Polygon(34, 424, w - 52, 424, w - 52, 496, 34, 496))
            Fill(g, stripe, Gray(0xCC), Gray(0x92), 0);
        foreach (var (x, y) in new[] { (22f, 22f), (w - 40, 22f), (22f, h - 23), (w - 40, h - 23) })
        {
            using var screw = Circle(x, y, 9);
            Fill(g, screw, Gray(0xB4), Gray(0x5E), 60);
        }
        Engrave(g, name.Length > 0 && name != "SSD" ? name.Replace(' ', '\n') is { } lines && name.Count(c => c == ' ') == 1 ? lines : name : "SSD", new RectangleF(70, 90, w - 160, 300), Gray(0xE6), 118);
        Engrave(g, "SOLID STATE DRIVE", new RectangleF(70, 428, w - 160, 66), Gray(0x26), 46);
    }

    /// <summary>A hard disk without its lid: the disk that spins, and the arm that reads from it.</summary>
    private static void HardDisk(Graphics g, Size size)
    {
        float w = size.Width, h = size.Height, cx = w / 2, cy = 330, radius = w / 2 - 34;
        using (var body = Rounded(3, 3, w - 7, h - 7, 24))
        {
            Fill(g, body, Gray(0xA4), Gray(0x52), 60);
            Outline(g, body, Gray(0xC4), 4);
        }
        using (var inside = Rounded(22, 22, w - 45, h - 45, 40))
        {
            Fill(g, inside, Gray(0x26), Gray(0x3E));
            Outline(g, inside, Gray(0x1A), 4);
        }
        foreach (var (x, y) in new[] { (24f, 24f), (w - 25, 24f), (24f, h - 25), (w - 25, h - 25), (24f, h * 0.55f), (w - 25, h * 0.55f) })
        {
            using var hole = Circle(x, y, 13);
            Fill(g, hole, Gray(0xDC), Gray(0x7E), 60);
            using var slot = Circle(x, y, 6);
            Fill(g, slot, Gray(0x34), Gray(0x4C));
        }

        using (var disk = Circle(cx, cy, radius))
        {
            Fill(g, disk, Gray(0xC6), Gray(0x8C), 60);
            // It's a mirror: light and dark run from its middle outwards.
            var before = g.Save();
            g.SetClip(disk);
            foreach (var (from, sweep, light) in new[] { (196f, 34f, 0xFF), (230f, 26f, 0x70), (16f, 34f, 0xFF), (50f, 26f, 0x70), (120f, 40f, 0x5C), (300f, 40f, 0x5C) })
                for (int i = 0; i < 12; i++) // softly
                {
                    using var beam = new SolidBrush(Gray(light, 11));
                    g.FillPie(beam, cx - radius, cy - radius, 2 * radius, 2 * radius, from + i * sweep / 26, sweep - i * sweep / 13);
                }
            g.Restore(before);
            Outline(g, disk, Gray(0xEE), 3);
        }
        foreach (var (r, top, bottom) in new[] { (92f, 0x7C, 0xB4), (80f, 0xE0, 0x8E), (34f, 0x5A, 0x92) })
        {
            using var hub = Circle(cx, cy, r);
            Fill(g, hub, Gray(top), Gray(bottom), 60);
        }
        for (int i = 0; i < 6; i++)
        {
            double at = i * Math.PI / 3 + 0.3;
            using var screw = Circle((float)(cx + 57 * Math.Cos(at)), (float)(cy + 57 * Math.Sin(at)), 9);
            Fill(g, screw, Gray(0x3C), Gray(0x6A));
        }

        // The arm turns about a point below, between two magnets.
        float px = w - 168, py = h - 208;
        using (var magnet = Polygon(px - 40, py + 26, px + 116, py - 24, w - 44, h - 118, w - 70, h - 52, px - 96, h - 52, px - 128, h - 96))
        {
            Fill(g, magnet, Gray(0xB8), Gray(0x62), 60);
            Outline(g, magnet, Gray(0xD0), 3);
        }
        PointF tip = new(cx + 62, cy + 118);
        using (var arm = Polygon(px - 46, py + 20, px + 40, py - 44, tip.X + 28, tip.Y - 14, tip.X - 4, tip.Y + 2))
        {
            Fill(g, arm, Gray(0xEC), Gray(0x92), 20);
            Outline(g, arm, Gray(0x4A), 3);
        }
        using (var gap = Polygon(px - 26, py - 26, px + 10, py - 52, tip.X + 40, tip.Y + 52, tip.X + 28, tip.Y + 58))
            Fill(g, gap, Gray(0x46), Gray(0x5E));
        using (var head = Polygon(tip.X - 10, tip.Y - 14, tip.X + 26, tip.Y - 30, tip.X + 34, tip.Y - 8, tip.X - 2, tip.Y + 10))
            Fill(g, head, Gray(0x30), Gray(0x50));
        foreach (var (r, top, bottom) in new[] { (52f, 0xD8, 0x7C), (34f, 0x5E, 0xA6), (16f, 0x30, 0x4C) })
        {
            using var pivot = Circle(px, py, r);
            Fill(g, pivot, Gray(top), Gray(bottom), 60);
        }
        // The board's cable.
        using var cable = Polygon(46, h - 196, 126, h - 196, px - 70, py + 28, px - 80, py + 50, 126, h - 150, 126, h - 60, 46, h - 60);
        Fill(g, cable, Color.FromArgb(0xB4, 0x86, 0x3A), Color.FromArgb(0x7C, 0x58, 0x22));
        for (int i = 0; i < 5; i++)
            Box(g, Gold, 58, h - 142 + i * 16, 56, 8);
    }

    // ---- a motherboard ---------------------------------------------------------------------

    private static void Motherboard(Graphics g, Size size, string family)
    {
        float w = size.Width, h = size.Height;
        bool small = family == HardwareParts.MiniItx;
        using (var board = Rounded(2, 2, w - 5, h - 5, 10))
        {
            Fill(g, board, Gray(0x3C), Gray(0x22), 60);
            Outline(g, board, Gray(0x66), 3);
            // Lines that run across it.
            var before = g.Save();
            g.SetClip(board);
            using var trace = new Pen(Gray(0x56), 2.5f);
            for (int i = 0; i < 9; i++)
                g.DrawLines(trace, new PointF[] { new(w * 0.56f + i * 9, h * 0.30f), new(w * 0.56f + i * 9, h * 0.44f + i * 4), new(w * 0.30f + i * 9, h * 0.62f + i * 4), new(w * 0.30f + i * 9, h) });
            g.Restore(before);
        }

        float sx = small ? 236 : 262, sy = small ? 172 : 176, socket = small ? 212 : 216; // the processor's place
        // What the sockets at the back are under, and the coolers around the processor.
        Block(g, 14, 20, small ? 118 : 138, small ? 398 : 420, 0x7E, 0x34, cut: 34);
        Block(g, small ? 148 : 170, sy - 40, 62, socket + 84, 0xA0, 0x4A, cut: 12, ribs: 6);
        Block(g, sx - 26, 26, socket + 58, 92, 0xA0, 0x4A, cut: 14, ribs: 0, across: 7);

        // The socket: its frame, and the contacts in it.
        using (var frame = Rounded(sx - 12, sy - 12, socket + 24, socket + 24, 10))
        {
            Fill(g, frame, Gray(0xDA), Gray(0x86), 55);
            Outline(g, frame, Gray(0x5E), 3);
        }
        Box(g, Gray(0x2E), sx + 22, sy + 22, socket - 44, socket - 44);
        for (int row = 0; row < 11; row++)
            for (int column = 0; column < 11; column++)
                if (row is < 4 or > 6 || column is < 4 or > 6)
                    Box(g, Gold, sx + 31 + column * (socket - 62) / 11, sy + 31 + row * (socket - 62) / 11, 7.5f, 7.5f);
        using (var lever = new Pen(Gray(0xE8), 7) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(lever, sx + socket + 24, sy + 6, sx + socket + 24, sy + socket + 2);

        // Memory slots, and where the power goes in.
        int slots = small ? 2 : 4;
        float mx = sx + socket + (small ? 52 : 50), tall = small ? 414 : 420;
        for (int i = 0; i < slots; i++)
            Slot(g, mx + i * (small ? 40 : 33), 34, small ? 26 : 22, tall, light: i % 2 == 0 ? 0xB4 : 0x74, isUpright: true);
        Box(g, Gray(0x1A), w - 58, small ? 60 : 210, 42, 206);
        for (int i = 0; i < 12; i++)
            foreach (float x in new[] { w - 53, w - 34 })
                Box(g, Gray(0x74), x, (small ? 66 : 216) + i * 16.4f, 13, 11);

        // Slots for cards. Between them lie the SSDs, under covers.
        float y = small ? 470 : 492;
        if (!small)
        {
            Block(g, 176, y, 330, 56, 0x8E, 0x4C, cut: 10);
            y += 78;
        }
        else
        {
            Block(g, 170, y, 344, 108, 0x9C, 0x4C, cut: 16);
            y += 134;
        }
        Slot(g, small ? 100 : 118, y, small ? 430 : 414, 34, light: 0xD6, isUpright: false);
        if (!small)
        {
            int more = family == HardwareParts.MicroAtx ? 1 : 3;
            for (int i = 0; i < more; i++)
            {
                float at = y + 56 + i * 104;
                if (more == 3)
                    Block(g, 176, at - 6, 330, 50, 0x86, 0x46, cut: 10);
                Slot(g, 118, at + (more == 3 ? 58 : 66), i == 1 ? 140 : 414, 27, light: 0x74, isUpright: false);
            }
        }

        // What keeps the chipset cool, the drives' sockets, and the rows of pins along the lower edge.
        float cx = w - (small ? 176 : 238), cy = small ? h - 220 : family == HardwareParts.MicroAtx ? h - 246 : h - 372, side = small ? 118 : 166;
        Block(g, cx, cy, side, side, 0xAC, 0x4C, cut: 28);
        using (var field = Polygon(cx + side * 0.2f, cy + side * 0.74f, cx + side * 0.74f, cy + side * 0.2f, cx + side * 0.84f, cy + side * 0.3f, cx + side * 0.3f, cy + side * 0.84f))
            Fill(g, field, Gray(0xE0), Gray(0xA0));
        for (int i = 0; i < (small ? 2 : 3); i++)
        {
            float at = cy + 4 + i * 58;
            Box(g, Gray(0x18), w - 50, at, 44, 46);
            Box(g, Gray(0x8A), w - 42, at + 8, 36, 8);
            Box(g, Gray(0x8A), w - 42, at + 29, 36, 8);
        }
        for (int i = 0; i < (small ? 5 : 7); i++)
        {
            float x = 60 + i * (small ? 92 : 98);
            Box(g, Gray(0x16), x, h - 38, 66, 24);
            for (int pin = 0; pin < 5; pin++)
            {
                Box(g, Gold, x + 6 + pin * 12, h - 34, 6, 6);
                Box(g, Gold, x + 6 + pin * 12, h - 24, 6, 6);
            }
        }
        // Capacitors for the sound, and the battery.
        for (int i = 0; i < (small ? 3 : 5); i++)
        {
            using var can = Circle(52, h - (small ? 96 : 104) - i * 38, 14);
            Fill(g, can, Gray(0xE4), Gray(0x92), 60);
            Outline(g, can, Gray(0x44), 2.5f);
        }
        if (!small)
        {
            using var battery = Circle(w - 190, 492 + 16, 38);
            Fill(g, battery, Gray(0xF0), Gray(0xA2), 60);
            Outline(g, battery, Gray(0x70), 3);
        }
        foreach (var (x, at) in new[] { (22f, h - 24), (w - 24, h - 24), (w - 24, 24f), (small ? 150f : 172f, 24f) }.Concat(family == HardwareParts.Atx ? [(22f, 470f), (w - 24, 470f)] : []))
        {
            using var hole = Circle(x, at, 12);
            Fill(g, hole, Gray(0xDA), Gray(0xAA));
            g.CompositingMode = CompositingMode.SourceCopy;
            using (var gone = new SolidBrush(Color.Transparent))
                g.FillEllipse(gone, x - 6, at - 6, 12, 12);
            g.CompositingMode = CompositingMode.SourceOver;
        }
    }

    /// <summary>A piece of metal with slanted corners, and with grooves if it's there to cool.</summary>
    private static void Block(Graphics g, float x, float y, float width, float height, int top, int bottom, float cut, int ribs = 0, int across = 0)
    {
        using (var block = Polygon(x + cut, y, x + width, y, x + width, y + height - cut, x + width - cut, y + height, x, y + height, x, y + cut))
        {
            Fill(g, block, Gray(top), Gray(bottom), 60);
            Outline(g, block, Gray(Math.Min(0xFF, top + 0x22)), 2.5f);
        }
        for (int i = 1; i <= ribs; i++)
            Box(g, Gray(0x20, 150), x + 7, y + height * i / (ribs + 1) - 3, width - 14, 7);
        for (int i = 1; i <= across; i++)
            Box(g, Gray(0x20, 150), x + width * i / (across + 1) - 3, y + 9, 7, height - 18);
    }

    /// <summary>A long slot with a groove in it, and a clip at its end.</summary>
    private static void Slot(Graphics g, float x, float y, float width, float height, int light, bool isUpright)
    {
        using (var slot = Rounded(x, y, width, height, 4))
        {
            Fill(g, slot, Gray(light), Gray(light - 0x34), isUpright ? 0 : 90);
            Outline(g, slot, Gray(Math.Min(0xFF, light + 0x20)), 2);
        }
        if (isUpright)
        {
            Box(g, Gray(0x14), x + width / 2 - 3.5f, y + 14, 7, height * 0.5f - 18);
            Box(g, Gray(0x14), x + width / 2 - 3.5f, y + height * 0.5f + 4, 7, height * 0.5f - 18);
            Box(g, Gray(0x9C), x + 3, y - 9, width - 6, 12);
        }
        else
        {
            Box(g, Gray(0x14), x + 12, y + height / 2 - 4, width * 0.16f, 8);
            Box(g, Gray(0x14), x + 20 + width * 0.16f, y + height / 2 - 4, width * 0.84f - 34, 8);
            Box(g, Gray(0x9C), x + width - 3, y + 3, 14, height - 6);
        }
    }

    // ---- lettering -------------------------------------------------------------------------

    private static void Engrave(Graphics g, string text, RectangleF area, Color color, float most)
    {
        using var middle = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
        for (float px = most; px > 16; px -= 3)
        {
            using var font = Readout.MakeFont(new TextStyle("Bahnschrift", Bold: false), italic: false, px);
            var needed = g.MeasureString(text, font, PointF.Empty, middle);
            if (needed.Width > area.Width && px > 19)
                continue;
            using var brush = new SolidBrush(color);
            g.DrawString(text, font, brush, area, middle);
            return;
        }
    }
}
