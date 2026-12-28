using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Text.RegularExpressions;

namespace MiniMon;

/// <summary>What the drawings don't show, for the models in 3D (see <see cref="ModelMaker"/>): the back of a card, of a processor, and so on.</summary>
internal static partial class Drawings
{
    private static Pixels Drawn(int width, int height, Action<Graphics> draw)
    {
        using var bitmap = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            draw(g);
        }
        return Pixels.From(bitmap);
    }

    /// <summary>The plate on a graphics card's back, as it's seen from there, with what the card is called.</summary>
    /// <param name="open">Whether there are slits near its end that the air of the last fan goes through.</param>
    public static Pixels CardBack(int width, int height, string name, bool open) => Drawn(width, height, g =>
    {
        using (var all = Rounded(0, 0, width, height, 0))
            Fill(g, all, Gray(0x5C), Gray(0x34), 65);
        // Its end is on the left, seen from behind.
        float end = open ? width * 0.3f : 40;
        if (open)
        {
            for (int i = 0; i < 13; i++)
            {
                float x = 30 + i * (end - 40) / 13;
                using var slit = Polygon(x + 26, 34, x + 36, 34, x + 10, height - 34, x, height - 34);
                Fill(g, slit, Gray(0x16), Gray(0x26));
            }
        }
        for (int i = 0; i < 4; i++)
        {
            float x = end + 40 + i * 34;
            using var stripe = Polygon(x + 70, 0, x + 84, 0, x + 14, height, x, height);
            Fill(g, stripe, Gray(0x7E - i * 8), Gray(0x46 - i * 4));
        }
        string brief = Regex.Match(name, @"\b(RTX|GTX|GT|RX|Arc)\s*[AB]?\d+(\s*(Ti|XTX|XT|GRE|SUPER))*", RegexOptions.IgnoreCase).Value;
        Engrave(g, brief.Length > 0 ? brief : name.Length is > 0 and < 22 ? name : "GRAPHICS", new RectangleF(end + 190, height * 0.3f, width - end - 290, height * 0.4f), Gray(0xD8), 74);
        foreach (var (x, y) in new[] { (14f, 14f), (width - 14, 14f), (14f, height - 14), (width - 14, height - 14), (end + 60, height / 2f), (width - 60, height / 2f) })
        {
            using var screw = Circle(x, y, 7);
            Fill(g, screw, Gray(0xB0), Gray(0x58), 60);
        }
    });

    /// <summary>The edges of many thin sheets of metal, one next to the other.</summary>
    public static Pixels Fins(int width, int height) => Drawn(width, height, g =>
    {
        g.Clear(Gray(0x26));
        for (float x = 2; x < width; x += 9)
            Box(g, Gray(0x8E), x, 0, 4, height);
        for (int i = 0; i < 2; i++) // the pipes through them
            Box(g, Color.FromArgb(0xA8, 0x7A, 0x52), 0, height * (0.28f + 0.36f * i), width, height * 0.09f);
    });

    /// <summary>Only the metal lid of a processor, on nothing. Null for one without.</summary>
    public static Pixels? Lid(HardwarePart part)
    {
        if (part.Kind != PictureKind.Processor || part.Family == "chip")
            return null;
        var size = SizeOf(part);
        using var whole = Draw(part).ToBitmap();
        using var brush = new TextureBrush(whole);
        return Drawn(size.Width, size.Height, g =>
        {
            using var lid = LidOf(part.Family, size.Width, size.Height);
            g.PixelOffsetMode = PixelOffsetMode.Default; // or the picture would be half a pixel off
            g.FillPath(brush, lid);
        });
    }

    /// <summary>Its underside: rows of gold contacts, or of pins.</summary>
    public static Pixels ProcessorBack(HardwarePart part)
    {
        var size = SizeOf(part);
        float w = size.Width, h = size.Height;
        return Drawn(size.Width, size.Height, g =>
        {
            using (var board = Rounded(2, 2, w - 5, h - 5, 14))
                Fill(g, board, Color.FromArgb(0x2E, 0x6B, 0x5C), Color.FromArgb(0x17, 0x40, 0x37), 65);
            bool pins = part.Family is "AM4" or "AM3";
            float step = pins ? 19 : 17, side = pins ? 7 : 11;
            using var gold = new SolidBrush(Gold);
            for (float y = 26; y < h - 34; y += step)
            {
                for (float x = 26; x < w - 34; x += step)
                {
                    if (Math.Abs(x + side / 2 - w / 2) < w * 0.17f && Math.Abs(y + side / 2 - h / 2) < h * 0.17f)
                        continue; // small parts are there
                    if (pins)
                        g.FillEllipse(gold, x, y, side, side);
                    else
                        g.FillRectangle(gold, x, y, side, side);
                }
            }
            for (int i = 0; i < 24; i++)
                Box(g, Gray(0x9A), w * 0.36f + i % 6 * w * 0.05f, h * 0.38f + i / 6 * h * 0.065f, w * 0.032f, h * 0.034f);
        });
    }

    /// <summary>What's below a laptop's screen, seen from above: the keys and the touchpad.</summary>
    public static Pixels Deck(int width, int height) => Drawn(width, height, g =>
    {
        using (var all = Rounded(0, 0, width, height, 0))
            Fill(g, all, Gray(0x90), Gray(0x74));
        float left = width * 0.07f, wide = width - 2 * left, key = wide / 14, tall = height * 0.092f;
        for (int row = 0; row < 5; row++)
            for (int i = 0; i < 14; i++)
                Box(g, Gray(0x24), left + i * key + 2.5f, height * 0.1f + row * tall + 2.5f, key - 5, tall - 5);
        Box(g, Gray(0x24), left + 4 * key + 2.5f, height * 0.1f + 5 * tall + 2.5f, 5 * key - 5, tall - 5);
        using var pad = Rounded(width * 0.36f, height * 0.7f, width * 0.28f, height * 0.24f, 8);
        Fill(g, pad, Gray(0x7C), Gray(0x86));
        Outline(g, pad, Gray(0x52), 2);
    });

    /// <summary>
    /// The other side of something that there's only a picture of: the same shape, in one color with a little of the picture's light and dark. What's gold
    /// goes through to there: those are contacts.
    /// </summary>
    /// <param name="detail">How much of its light and dark, 0 to 1.</param>
    public static Pixels Behind(Pixels front, Color color, double detail, bool gold)
    {
        var to = new int[front.Data.Length];
        for (int i = 0; i < to.Length; i++)
        {
            int v = front.Data[i], r = v >> 16 & 255, g = v >> 8 & 255, b = v & 255;
            if (v >>> 24 == 0)
                continue;
            if (gold && r - b > 90 && r > 160)
            {
                to[i] = v;
                continue;
            }
            double light = 1 + detail * ((r * 0.3 + g * 0.59 + b * 0.11) / 128 - 1);
            int C(int c) => Math.Clamp((int)(c * light), 0, 255);
            to[i] = v & unchecked((int)0xFF000000) | C(color.R) << 16 | C(color.G) << 8 | C(color.B);
        }
        return new Pixels(front.Width, front.Height, to);
    }
}
