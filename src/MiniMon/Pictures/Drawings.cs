using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace MiniMon;

/// <summary>
/// MiniMon's own pictures of hardware: what's shown until there's a photo of it, or if the user wants none. Drawn by
/// what's known of it: how many fans a card has, what a processor of its socket looks like, how many memory modules there are.
/// </summary>
internal static class Drawings
{
    private static readonly Color Gold = Color.FromArgb(0xD2, 0xA8, 0x4C), Board = Color.FromArgb(0x20, 0x3A, 0x33);

    /// <summary>Changes with everything the drawing depends on.</summary>
    public static string IdOf(HardwarePart part) => $"drawn {part.Kind} {part.Family} {part.Count} {part.Name}";

    public static Size SizeOf(HardwarePart part) => part.Kind switch
    {
        PictureKind.GraphicsCard => part.Family == "1 fan" ? new(620, 400) : new(900, 400),
        PictureKind.Laptop => new(900, 580),
        PictureKind.Memory => new((part.Family == HardwarePart.Short ? 540 : 860) + 30 * (Modules(part) - 1), 236 + 58 * (Modules(part) - 1)),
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

        float radius = fans == 1 ? 138 : 134, span = right - 34;
        for (int i = 0; i < fans; i++)
        {
            float x = 34 + span * (i + 0.5f) / fans, y = middle;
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

        using var lid = family switch
        {
            "LGA1700" or "LGA1851" => Polygon(80, 44, w - 80, 44, w - 62, 62, w - 62, 184, w - 40, 206, w - 40, h - 206, w - 62, h - 184, w - 62, h - 62, w - 80, h - 44,
                80, h - 44, 62, h - 62, 62, h - 184, 40, h - 206, 40, 206, 62, 184, 62, 62),
            "LGA1200" or "LGA1151" or "LGA1155" or "LGA2011" => Polygon(92, 62, 196, 62, 214, 40, w - 214, 40, w - 196, 62, w - 92, 62, w - 74, 80, w - 74, h - 80, w - 92, h - 62,
                w - 196, h - 62, w - 214, h - 40, 214, h - 40, 196, h - 62, 92, h - 62, 74, h - 80, 74, 80),
            "AM5" => Octopus(w, h),
            _ => Rounded(38, 38, w - 77, h - 77, 26),
        };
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
