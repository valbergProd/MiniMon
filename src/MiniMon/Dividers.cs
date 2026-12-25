using System.Drawing.Drawing2D;
using System.Globalization;

namespace MiniMon;

/// <summary>What the dividers between the components look like. Stored by name.</summary>
internal enum DividerStyle { Line, None, Neon, Lightsaber, Lightning, Flames, RacingStripes, Gem, Sword, Dna, StarFlare, Rainbow }

/// <summary>
/// The dividers between the components, where those are all in one line: their style, width (px at the standard text
/// size) and height (px; 0 follows the background, and some styles go beyond it).
/// </summary>
internal readonly record struct DividerLook(DividerStyle Style, int Width, int Height)
{
    public static readonly DividerLook Default = new(DividerStyle.Line, 1, 0);
    public const int MaxWidth = 60, MinHeight = 4, MaxHeight = 200;

    /// <summary>All styles, in the order they're offered.</summary>
    /// <param name="Width">The width that suits it.</param>
    /// <param name="Above">How far it goes above the background, px; and below it.</param>
    /// <param name="Color">Its own color, until the user picks one; null is that of quiet text.</param>
    public static readonly (DividerStyle Style, string Name, int Width, int Above, int Below, Color? Color)[] Styles =
    {
        (DividerStyle.None, "None", 1, 0, 0, null),
        (DividerStyle.Line, "Thin line", 1, 0, 0, null),
        (DividerStyle.Neon, "Neon tube", 14, 2, 2, Color.FromArgb(0x19, 0xE3, 0xFF)),
        (DividerStyle.Lightsaber, "Lightsaber", 14, 14, 8, Color.FromArgb(0x3B, 0xFF, 0x6A)),
        (DividerStyle.Lightning, "Lightning", 18, 10, 10, Color.FromArgb(0x7F, 0xA8, 0xFF)),
        (DividerStyle.Flames, "Flames", 20, 16, 0, Color.FromArgb(0xFF, 0x6A, 0x14)),
        (DividerStyle.RacingStripes, "Racing stripes", 20, 3, 3, Color.FromArgb(0xFF, 0x3B, 0x3B)),
        (DividerStyle.Gem, "Gem", 14, 4, 4, Color.FromArgb(0xC6, 0x5B, 0xFF)),
        (DividerStyle.Sword, "Sword", 18, 10, 12, Color.FromArgb(0xC4, 0xD2, 0xE4)),
        (DividerStyle.Dna, "DNA", 14, 6, 6, Color.FromArgb(0x27, 0xD3, 0xF5)),
        (DividerStyle.StarFlare, "Star flare", 28, 14, 14, Color.FromArgb(0xFF, 0xC8, 0x4A)),
        (DividerStyle.Rainbow, "Rainbow", 10, 5, 5, Color.FromArgb(0xFF, 0x4F, 0xA0)),
    };

    public static (DividerStyle Style, string Name, int Width, int Above, int Below, Color? Color) About(DividerStyle style) => Array.Find(Styles, s => s.Style == style);

    /// <summary>What decides how far apart the components are.</summary>
    public int Space => Style == DividerStyle.None ? 1 : Width;

    /// <summary>It stops short of the background's edges, as the thin line always has.</summary>
    public bool Inside => Height == 0 && Style == DividerStyle.Line;

    /// <summary>The least there is above and below the texts together, px: what's known of the content's height before it's laid out.</summary>
    private const int LeastContent = 20;

    /// <summary>How far it can go beyond what's in the window, above and below, when the background adds this to that.</summary>
    public Edges Beyond(Edges background)
    {
        if (Style == DividerStyle.None || Inside)
            return default;
        if (Height == 0)
        {
            var about = About(Style);
            return Edges.Larger(default, new Edges(0, background.Top + about.Above, 0, background.Bottom + about.Below));
        }
        int more = Height - LeastContent, lower = background.Bottom - background.Top; // it's in the middle of the background
        return Edges.Larger(default, new Edges(0, (more - lower + 1) / 2, 0, (more + lower + 1) / 2));
    }

    /// <summary>Where one is, for a line that's as tall as the texts.</summary>
    public Rectangle Place(Rectangle line, DividerRoom room)
    {
        int S(int px) => (int)Math.Round(px * room.Scale);
        if (Inside)
            return Chrome.Follow(line, room.Content, room.Background);
        var background = room.Background.Around(room.Content);
        if (Height > 0)
        {
            int height = Math.Max(1, S(Height));
            return new Rectangle(line.X, background.Top + (background.Height - height) / 2, line.Width, height);
        }
        var about = About(Style);
        return Rectangle.FromLTRB(line.Left, background.Top - S(about.Above), line.Right, background.Bottom + S(about.Below));
    }

    public string Save() => FormattableString.Invariant($"{Style}|{Width}|{Height}");

    public static DividerLook Parse(string text)
    {
        var parts = text.Split('|');
        if (parts.Length != 3 || !Enum.TryParse<DividerStyle>(parts[0], out var style) || !Enum.IsDefined(style)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int width)
            || !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int height))
            return Default;
        return new DividerLook(style, Math.Clamp(width, 1, MaxWidth), height <= 0 ? 0 : Math.Clamp(height, MinHeight, MaxHeight));
    }
}

/// <summary>What the dividers' height goes by.</summary>
/// <param name="Content">The part of the window the readings are in.</param>
/// <param name="Background">What the background adds to that on each side, px.</param>
/// <param name="Limit">Where they can be seen.</param>
/// <param name="Scale">The screen's.</param>
internal readonly record struct DividerRoom(Rectangle Content, Edges Background, Rectangle Limit, float Scale);

/// <summary>Draws the dividers.</summary>
internal static class DividerPainter
{
    /// <param name="own">Whether the color is one the user picked: then the whole divider goes by it.</param>
    /// <param name="index">Which divider it is: every other one is mirrored where that looks more alive.</param>
    public static void Paint(Graphics g, Rectangle area, DividerStyle style, Color color, bool own, int index)
    {
        if (area.Width <= 0 || area.Height <= 0 || style == DividerStyle.None)
            return;
        if (style == DividerStyle.Line)
        {
            using var line = new SolidBrush(own ? color : Color.FromArgb(0x60, color));
            g.FillRectangle(line, area);
            return;
        }
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        var r = new RectangleF(area.X, area.Y, area.Width, area.Height);
        bool mirrored = index % 2 == 1;
        switch (style)
        {
            case DividerStyle.Neon: Tube(g, r, color); break;
            case DividerStyle.Lightsaber: Lightsaber(g, r, color); break;
            case DividerStyle.Lightning: Lightning(g, r, color, mirrored); break;
            case DividerStyle.Flames: Flames(g, r, color, own, mirrored); break;
            case DividerStyle.RacingStripes: Stripes(g, r, color); break;
            case DividerStyle.Gem: Gem(g, r, color); break;
            case DividerStyle.Sword: Sword(g, r, color); break;
            case DividerStyle.Dna: Dna(g, r, color, own, mirrored); break;
            case DividerStyle.StarFlare: Flare(g, r, color); break;
            case DividerStyle.Rainbow: Rainbow(g, r, color, own); break;
        }
        g.Restore(state);
    }

    private static Color Light(Color c, double share) => Look.Mix(c, Color.White, share);
    private static Color Dark(Color c, double share) => Look.Mix(c, Color.Black, share);
    private static float Middle(RectangleF r) => r.X + r.Width / 2;

    private static void Fill(Graphics g, Color color, params PointF[] shape)
    {
        using var brush = new SolidBrush(color);
        g.FillPolygon(brush, shape);
    }

    /// <summary>A brush that goes from one color to another down an area, with others between.</summary>
    private static LinearGradientBrush Down(RectangleF r, params Color[] colors)
    {
        // A little larger, so the colors don't start over at the edges.
        r = RectangleF.Inflate(r, 1, 1);
        return new LinearGradientBrush(new PointF(r.X, r.Top), new PointF(r.X, r.Bottom), colors[0], colors[^1])
        {
            InterpolationColors = new ColorBlend { Colors = colors, Positions = Enumerable.Range(0, colors.Length).Select(i => i / (colors.Length - 1f)).ToArray() },
        };
    }

    /// <summary>A line of light: a glow as wide as the area, and a bright core.</summary>
    private static void Glow(Graphics g, PointF[] line, float width, Color color)
    {
        void Stroke(float share, int alpha, Color c)
        {
            using var pen = new Pen(Color.FromArgb(alpha, c), Math.Max(0.8f, width * share)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, line);
        }
        Stroke(1, 26, color);
        Stroke(0.78f, 38, color);
        Stroke(0.56f, 60, color);
        Stroke(0.36f, 255, color);
        Stroke(0.16f, 255, Light(color, 0.85));
    }

    private static void Tube(Graphics g, RectangleF r, Color color)
    {
        float x = Middle(r), end = Math.Min(r.Width, r.Height) / 2 * 0.95f;
        Glow(g, new[] { new PointF(x, r.Top + end), new PointF(x, Math.Max(r.Top + end + 0.1f, r.Bottom - end)) }, r.Width, color);
    }

    private static void Lightsaber(Graphics g, RectangleF r, Color color)
    {
        float hilt = r.Height * 0.27f, x = Middle(r), w = r.Width * 0.44f;
        Tube(g, new RectangleF(r.X, r.Y, r.Width, r.Height - hilt + r.Width * 0.3f), color);
        var grip = new RectangleF(x - w / 2, r.Bottom - hilt, w, hilt);
        using (var steel = new LinearGradientBrush(new PointF(grip.Left - 1, 0), new PointF(grip.Right + 1, 0), Color.FromArgb(0xF2, 0xF4, 0xF7), Color.FromArgb(0x55, 0x5B, 0x66)))
            g.FillRectangle(steel, grip);
        using var dark = new SolidBrush(Color.FromArgb(0x24, 0x27, 0x2D));
        for (int i = 0; i < 3; i++)
            g.FillRectangle(dark, grip.X, grip.Y + hilt * (0.42f + i * 0.18f), w, hilt * 0.08f);
        g.FillRectangle(dark, grip.X - w * 0.14f, grip.Y, w * 1.28f, hilt * 0.12f);
        using var button = new SolidBrush(color);
        g.FillEllipse(button, x - w * 0.2f, grip.Y + hilt * 0.19f, w * 0.4f, hilt * 0.15f);
    }

    private static void Lightning(Graphics g, RectangleF r, Color color, bool mirrored)
    {
        float x = Middle(r), side = (mirrored ? -1 : 1) * r.Width * 0.36f, glow = Math.Min(r.Width * 0.5f, r.Height * 0.5f);
        PointF At(float across, float down) => new(x + side * across, r.Y + glow / 2 + (r.Height - glow) * down);
        var bolt = new[] { At(0.5f, 0), At(-0.45f, 0.2f), At(0.35f, 0.33f), At(-0.7f, 0.52f), At(0.55f, 0.6f), At(-0.25f, 0.8f), At(0.1f, 1) };
        Glow(g, new[] { bolt[2], At(0.95f, 0.44f), At(0.8f, 0.5f) }, glow * 0.5f, color);
        Glow(g, new[] { bolt[4], At(0.95f, 0.74f), At(0.75f, 0.83f) }, glow * 0.5f, color);
        Glow(g, bolt, glow, color);
    }

    private static void Flames(Graphics g, RectangleF r, Color color, bool own, bool mirrored)
    {
        float x = Middle(r), side = mirrored ? -1 : 1;
        void Tongue(float wide, float tall, float lean, Color top, Color bottom)
        {
            float h = r.Height * tall, w = r.Width / 2 * wide;
            PointF At(float across, float up) => new(x + side * w * across, r.Bottom - h * up);
            using var path = new GraphicsPath();
            path.AddBezier(At(0, 0), At(-1.25f, 0), At(-1.1f, 0.3f), At(-0.5f, 0.52f));
            path.AddBezier(At(-0.5f, 0.52f), At(-0.15f, 0.68f), At(-0.35f + lean, 0.85f), At(lean, 1));
            path.AddBezier(At(lean, 1), At(0.75f + lean, 0.8f), At(0.1f, 0.62f), At(0.6f, 0.42f));
            path.AddBezier(At(0.6f, 0.42f), At(1.2f, 0.2f), At(1.1f, 0), At(0, 0));
            using var fill = Down(new RectangleF(r.X, r.Bottom - h, r.Width, h), top, bottom);
            g.FillPath(fill, path);
        }
        var (deep, hot, bright) = own ? (Dark(color, 0.35), Light(color, 0.35), Light(color, 0.8)) : (Color.FromArgb(0xD9, 0x1E, 0x0B), Color.FromArgb(0xFF, 0xB0, 0x1F), Color.FromArgb(0xFF, 0xF3, 0xA8));
        Tongue(1, 1, 0.3f, Color.FromArgb(200, deep), color);
        Tongue(0.74f, 0.72f, -0.35f, color, hot);
        Tongue(0.46f, 0.46f, 0.2f, hot, bright);
        using var spark = new SolidBrush(hot);
        float s = Math.Max(1, r.Width * 0.09f);
        g.FillEllipse(spark, x - side * r.Width * 0.34f, r.Y + r.Height * 0.2f, s, s);
        g.FillEllipse(spark, x + side * r.Width * 0.3f, r.Y + r.Height * 0.09f, s * 0.8f, s * 0.8f);
    }

    private static void Stripes(Graphics g, RectangleF r, Color color)
    {
        float slant = r.Width * 0.42f, one = (r.Width - slant) / 4.2f;
        for (int i = 0; i < 3; i++)
        {
            float left = r.X + i * one * 1.6f;
            Fill(g, i switch { 0 => color, 1 => Light(color, 0.55), _ => Color.FromArgb(150, color) },
                new(left + slant, r.Top), new(left + slant + one, r.Top), new(left + one, r.Bottom), new(left, r.Bottom));
        }
    }

    private static void Gem(Graphics g, RectangleF r, Color color)
    {
        float x = Middle(r), y = r.Y + r.Height / 2, w = r.Width / 2, h = Math.Min(r.Height * 0.3f, r.Width * 0.8f), thin = Math.Max(0.6f, r.Width * 0.07f);
        using (var chain = Down(r, Color.FromArgb(0, color), color, Color.FromArgb(0, color)))
            g.FillPolygon(chain, new PointF[] { new(x, r.Top), new(x + thin, y), new(x, r.Bottom), new(x - thin, y) });
        foreach (int way in new[] { -1, 1 }) // a small bead above and below
        {
            float at = y + way * (h + r.Width * 0.3f), b = r.Width * 0.14f;
            Fill(g, Light(color, 0.3), new(x, at - b), new(x + b, at), new(x, at + b), new(x - b, at));
        }
        PointF top = new(x, y - h), bottom = new(x, y + h), left = new(x - w, y), right = new(x + w, y), inLeft = new(x - w * 0.4f, y), inRight = new(x + w * 0.4f, y);
        Fill(g, Light(color, 0.45), top, inLeft, left);
        Fill(g, Light(color, 0.8), top, inRight, inLeft);
        Fill(g, Light(color, 0.15), top, right, inRight);
        Fill(g, color, bottom, left, inLeft);
        Fill(g, Light(color, 0.3), bottom, inLeft, inRight);
        Fill(g, Dark(color, 0.4), bottom, inRight, right);
    }

    private static void Sword(Graphics g, RectangleF r, Color color)
    {
        float x = Middle(r), hilt = r.Height * 0.24f, guard = r.Y + hilt, blade = r.Width * 0.17f, tip = Math.Min(r.Width * 0.6f, r.Height * 0.2f);
        Color gold = Color.FromArgb(0xE8, 0xB4, 0x3A), shade = Color.FromArgb(0x9A, 0x6A, 0x14);
        // The blade, point down, a light and a dark side.
        Fill(g, Light(color, 0.45), new(x - blade, guard), new(x, guard), new(x, r.Bottom), new(x - blade, r.Bottom - tip));
        Fill(g, Dark(color, 0.35), new(x, guard), new(x + blade, guard), new(x + blade, r.Bottom - tip), new(x, r.Bottom));
        using (var leather = new SolidBrush(Color.FromArgb(0x7A, 0x3B, 0x22)))
            g.FillRectangle(leather, x - blade * 0.7f, r.Y + hilt * 0.2f, blade * 1.4f, hilt * 0.8f);
        using (var wire = new Pen(gold, Math.Max(0.6f, r.Width * 0.04f)))
        {
            for (int i = 1; i <= 3; i++)
                g.DrawLine(wire, x - blade * 0.7f, r.Y + hilt * (0.3f + i * 0.16f), x + blade * 0.7f, r.Y + hilt * (0.22f + i * 0.16f));
        }
        float bar = Math.Max(1, hilt * 0.2f), w = r.Width / 2, knob = Math.Max(0.8f, Math.Min(r.Width * 0.17f, hilt * 0.24f));
        Fill(g, gold, new(x - w, guard - bar * 0.9f), new(x, guard - bar * 0.5f), new(x + w, guard - bar * 0.9f), new(x + w * 0.85f, guard + bar * 0.5f), new(x, guard + bar * 0.9f), new(x - w * 0.85f, guard + bar * 0.5f));
        using var pommel = new SolidBrush(gold);
        g.FillEllipse(pommel, x - knob, r.Y, knob * 2, knob * 2);
        using var edge = new Pen(shade, Math.Max(0.5f, r.Width * 0.03f));
        g.DrawEllipse(edge, x - knob, r.Y + 0.3f, knob * 2, knob * 2);
        using var ruby = new SolidBrush(Color.FromArgb(0xE0, 0x1F, 0x3D));
        g.FillEllipse(ruby, x - bar * 0.45f, guard - bar * 0.35f, bar * 0.9f, bar * 0.9f);
    }

    private static void Dna(Graphics g, RectangleF r, Color color, bool own, bool mirrored)
    {
        float x = Middle(r), thick = Math.Max(1, r.Width * 0.15f), swing = Math.Max(0.1f, r.Width / 2 - thick / 2 - 0.3f);
        double turns = Math.Max(1, Math.Round(r.Height / (r.Width * 1.9f) * 2) / 2);
        int points = Math.Clamp((int)r.Height, 8, 400);
        var other = own ? Light(color, 0.6) : Color.FromArgb(0xFF, 0x4F, 0xB8);
        float Swing(float down, bool second) => (float)(Math.Sin(down * turns * 2 * Math.PI + (mirrored ? Math.PI : 0)) * swing * (second ? -1 : 1));
        PointF[] Strand(bool second) => Enumerable.Range(0, points + 1).Select(i => new PointF(x + Swing(i / (float)points, second), r.Y + thick / 2 + (r.Height - thick) * i / points)).ToArray();
        int rungs = Math.Clamp((int)(turns * 6), 3, 80);
        using (var rung = new Pen(Color.FromArgb(150, Look.Mix(color, other, 0.5)), Math.Max(0.7f, thick * 0.5f)))
        {
            for (int i = 0; i < rungs; i++)
            {
                float down = (i + 0.5f) / rungs, y = r.Y + r.Height * down;
                g.DrawLine(rung, x + Swing(down, false), y, x + Swing(down, true), y);
            }
        }
        foreach (bool second in new[] { true, false })
        {
            using var pen = new Pen(second ? other : color, thick) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, Strand(second));
        }
    }

    private static void Flare(Graphics g, RectangleF r, Color color)
    {
        float x = Middle(r), y = r.Y + r.Height / 2, w = r.Width / 2;
        void Halo(float size, int alpha)
        {
            using var round = new GraphicsPath();
            round.AddEllipse(x - size, y - size, size * 2, size * 2);
            using var brush = new PathGradientBrush(round) { CenterPoint = new PointF(x, y), CenterColor = Color.FromArgb(alpha, color), SurroundColors = new[] { Color.FromArgb(0, color) } };
            g.FillPath(brush, round);
        }
        // Four points: a tall one, and a wide one; and two short ones across.
        void Star(float across, float along, float waist, Color c) => Fill(g, c, new(x, y - along), new(x + waist, y - waist), new(x + across, y), new(x + waist, y + waist), new(x, y + along), new(x - waist, y + waist), new(x - across, y), new(x - waist, y - waist));
        Halo(w, 170);
        float waist = Math.Max(0.5f, w * 0.1f), tall = r.Height / 2, cross = w * 0.42f;
        Fill(g, Color.FromArgb(170, Light(color, 0.3)), new(x - cross, y - cross), new(x + waist * 0.5f, y - waist * 0.5f), new(x + cross, y + cross), new(x - waist * 0.5f, y + waist * 0.5f));
        Fill(g, Color.FromArgb(170, Light(color, 0.3)), new(x + cross, y - cross), new(x + waist * 0.5f, y + waist * 0.5f), new(x - cross, y + cross), new(x - waist * 0.5f, y - waist * 0.5f));
        Star(w, tall, waist, color);
        Star(w * 0.62f, tall * 0.7f, waist * 0.7f, Light(color, 0.8));
        using var core = new SolidBrush(Color.White);
        g.FillEllipse(core, x - w * 0.16f, y - w * 0.16f, w * 0.32f, w * 0.32f);
    }

    private static void Rainbow(Graphics g, RectangleF r, Color color, bool own)
    {
        var colors = own
            ? new[] { Light(color, 0.75), Light(color, 0.35), color, Dark(color, 0.35), color, Light(color, 0.35), Light(color, 0.75) }
            : new[] { "#FF3B5C", "#FF9A2E", "#FFE93B", "#3BE477", "#2EC4FF", "#6A6BFF", "#D94BFF" }.Select(c => Look.ParseColor(c)!.Value).ToArray();
        void Bar(float wide, int alpha)
        {
            var bar = new RectangleF(Middle(r) - r.Width * wide / 2, r.Y + r.Width * (1 - wide) / 2, r.Width * wide, Math.Max(0.5f, r.Height - r.Width * (1 - wide)));
            float round = Math.Min(bar.Width, bar.Height);
            using var path = new GraphicsPath();
            path.AddArc(bar.X, bar.Y, round, round, 180, 90);
            path.AddArc(bar.Right - round, bar.Y, round, round, 270, 90);
            path.AddArc(bar.Right - round, bar.Bottom - round, round, round, 0, 90);
            path.AddArc(bar.X, bar.Bottom - round, round, round, 90, 90);
            path.CloseFigure();
            using var fill = Down(r, colors.Select(c => Color.FromArgb(alpha, c)).ToArray());
            g.FillPath(fill, path);
        }
        Bar(1, 50);
        Bar(0.76f, 70);
        Bar(0.5f, 255);
        using var shine = new Pen(Color.FromArgb(120, Color.White), Math.Max(0.5f, r.Width * 0.08f));
        float inset = r.Width * 0.6f;
        if (r.Height > inset * 2)
            g.DrawLine(shine, Middle(r) - r.Width * 0.1f, r.Top + inset, Middle(r) - r.Width * 0.1f, r.Bottom - inset);
    }
}
