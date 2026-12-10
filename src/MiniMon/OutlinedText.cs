using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>Draws what goes around a text: its outline, or the edge that keeps the two apart.</summary>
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
        var pixels = new int[w * h];
        using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);

        // The text's shape: how much of each pixel it covers.
        using (var shape = new Bitmap(w, h, PixelFormat.Format32bppRgb))
        {
            using (var sg = Graphics.FromImage(shape))
            {
                sg.Clear(Color.Black);
                TextRenderer.DrawText(sg, text, font, new Rectangle(margin, margin, area.Width, area.Height), Color.White, flags);
            }
            var data = shape.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            shape.UnlockBits(data);
        }

        // Grow it: each covered pixel covers its neighbors too, fading at the rim so it looks round.
        var around = new float[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int p = pixels[y * w + x];
                int sum = ((p >> 16) & 0xFF) + ((p >> 8) & 0xFF) + (p & 0xFF);
                if (sum < 60)
                    continue;
                float covered = Math.Min(1, sum / 765f * 1.6f); // thin, smoothed strokes count as full ones
                for (int dy = -radius - 1; dy <= radius + 1; dy++)
                {
                    for (int dx = -radius - 1; dx <= radius + 1; dx++)
                    {
                        float strength = covered * Math.Clamp(radius + 1 - MathF.Sqrt(dx * dx + dy * dy), 0, 1);
                        int nx = x + dx, ny = y + dy;
                        if (strength > 0 && nx >= 0 && ny >= 0 && nx < w && ny < h && strength > around[ny * w + nx])
                            around[ny * w + nx] = strength;
                    }
                }
            }
        }

        int rgb = color.ToArgb() & 0xFFFFFF;
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = (int)(around[i] * 255 + 0.5f) << 24 | rgb;
        var target = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(pixels, 0, target.Scan0, pixels.Length);
        bitmap.UnlockBits(target);
        g.DrawImage(bitmap, new Rectangle(area.X - margin, area.Y - margin, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
    }
}
