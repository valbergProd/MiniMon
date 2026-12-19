using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// Draws text, and what goes around it (its outline, or the edge that keeps the two apart), as a shape
/// in one color. That can be drawn on anything, also where there's no background to smooth it against.
/// </summary>
internal static class OutlinedText
{
    /// <summary>
    /// Fills the text's shape, grown by <paramref name="radius"/> px in every direction, with one
    /// color. The text itself is drawn over it afterwards, at the same place.
    /// </summary>
    public static void DrawAround(Graphics g, string text, Font font, Rectangle area, TextFormatFlags flags, Color color, int radius)
    {
        int margin = radius + 2;
        int w = area.Width + 2 * margin, h = area.Height + 2 * margin;
        var pixels = ShapeOf(text, font, area.Size, flags, margin);

        // Grow it: each covered pixel covers its neighbors too, fading at the rim so it looks round.
        // Inside a stroke it's enough to cover the pixel itself: those at the stroke's edge reach further.
        var around = new float[w * h];
        float CoveredAt(int x, int y)
        {
            int p = pixels[y * w + x], sum = ((p >> 16) & 0xFF) + ((p >> 8) & 0xFF) + (p & 0xFF);
            return sum < 60 ? 0 : Math.Min(1, sum / 765f * 1.6f); // thin, smoothed strokes count as full ones
        }
        int reach = radius + 1, across = 2 * reach + 1;
        var brush = new float[across * across];
        for (int dy = -reach; dy <= reach; dy++)
        {
            for (int dx = -reach; dx <= reach; dx++)
                brush[(dy + reach) * across + dx + reach] = Math.Clamp(reach - MathF.Sqrt(dx * dx + dy * dy), 0, 1);
        }
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float covered = CoveredAt(x, y);
                if (covered == 0)
                    continue;
                if (covered == 1 && x > 0 && y > 0 && x < w - 1 && y < h - 1
                    && CoveredAt(x - 1, y) == 1 && CoveredAt(x + 1, y) == 1 && CoveredAt(x, y - 1) == 1 && CoveredAt(x, y + 1) == 1)
                {
                    around[y * w + x] = 1;
                    continue;
                }
                for (int dy = -reach; dy <= reach; dy++)
                {
                    for (int dx = -reach; dx <= reach; dx++)
                    {
                        float strength = covered * brush[(dy + reach) * across + dx + reach];
                        int nx = x + dx, ny = y + dy;
                        if (strength > 0 && nx >= 0 && ny >= 0 && nx < w && ny < h && strength > around[ny * w + nx])
                            around[ny * w + nx] = strength;
                    }
                }
            }
        }

        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = (int)(around[i] * 255 + 0.5f);
        Fill(g, pixels, color, new Rectangle(area.X - margin, area.Y - margin, w, h));
    }

    /// <summary>Draws a text as Windows does on black, in a color, but on whatever is there.</summary>
    public static void Draw(Graphics g, string text, Font font, Rectangle area, TextFormatFlags flags, Color color)
    {
        const int margin = 2;
        var pixels = ShapeOf(text, font, area.Size, flags, margin);
        for (int i = 0; i < pixels.Length; i++)
        {
            int p = pixels[i];
            pixels[i] = (((p >> 16) & 0xFF) + ((p >> 8) & 0xFF) + (p & 0xFF)) / 3;
        }
        Fill(g, pixels, color, Rectangle.Inflate(area, margin, margin));
    }

    /// <summary>A text in white on black, with a margin around: how much it covers of each pixel.</summary>
    private static int[] ShapeOf(string text, Font font, Size size, TextFormatFlags flags, int margin)
    {
        int w = size.Width + 2 * margin, h = size.Height + 2 * margin;
        var pixels = new int[w * h];
        using var shape = new Bitmap(w, h, PixelFormat.Format32bppRgb);
        using (var sg = Graphics.FromImage(shape))
        {
            sg.Clear(Color.Black);
            TextRenderer.DrawText(sg, text, font, new Rectangle(margin, margin, size.Width, size.Height), Color.White, flags);
        }
        var data = shape.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        shape.UnlockBits(data);
        return pixels;
    }

    /// <summary>Draws one color, as solid as the pixels say: 0 to 255.</summary>
    private static void Fill(Graphics g, int[] pixels, Color color, Rectangle area)
    {
        int rgb = color.ToArgb() & 0xFFFFFF;
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = pixels[i] << 24 | rgb;
        using var bitmap = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
        var target = bitmap.LockBits(new Rectangle(0, 0, area.Width, area.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(pixels, 0, target.Scan0, pixels.Length);
        bitmap.UnlockBits(target);
        g.DrawImage(bitmap, area, 0, 0, area.Width, area.Height, GraphicsUnit.Pixel);
    }
}
