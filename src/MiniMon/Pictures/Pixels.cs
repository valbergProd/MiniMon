using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>A picture as plain pixels: 32 bits each (alpha, red, green, blue), the colors not multiplied by alpha.</summary>
internal sealed record Pixels(int Width, int Height, int[] Data)
{
    public Bitmap ToBitmap()
    {
        var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        var bits = bitmap.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(Data, 0, bits.Scan0, Data.Length);
        bitmap.UnlockBits(bits);
        return bitmap;
    }

    public static Pixels From(Bitmap bitmap)
    {
        var data = new int[bitmap.Width * bitmap.Height];
        var bits = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(bits.Scan0, data, 0, data.Length);
        bitmap.UnlockBits(bits);
        return new Pixels(bitmap.Width, bitmap.Height, data);
    }

    /// <summary>With a part of it the other way round, left for right.</summary>
    public Pixels Mirrored(Rectangle part)
    {
        var to = (int[])Data.Clone();
        part.Intersect(new Rectangle(0, 0, Width, Height));
        for (int y = part.Top; y < part.Bottom; y++)
            Array.Reverse(to, y * Width + part.Left, part.Width);
        return new Pixels(Width, Height, to);
    }

    /// <summary>Only this part of it.</summary>
    public Pixels Part(Rectangle r)
    {
        r.Intersect(new Rectangle(0, 0, Width, Height));
        if (r.IsEmpty || r.Size == new Size(Width, Height))
            return this;
        var to = new int[r.Width * r.Height];
        for (int y = 0; y < r.Height; y++)
            Array.Copy(Data, (r.Y + y) * Width + r.X, to, y * r.Width, r.Width);
        return new Pixels(r.Width, r.Height, to);
    }

    /// <summary>Whether it's the same photo, maybe in another size: seen from so far away that there are only 16 by 16 fields.</summary>
    public bool LooksLike(Pixels other)
    {
        const int fields = 16;
        static double[] FromAfar(Pixels p)
        {
            var (sum, count) = (new double[fields * fields * 4], new int[fields * fields]);
            for (int i = 0; i < p.Data.Length; i++)
            {
                int v = p.Data[i], a = v >>> 24, field = i / p.Width * fields / p.Height * fields + i % p.Width * fields / p.Width;
                count[field]++;
                sum[field * 4] += a;
                for (int c = 0; c < 3; c++)
                    sum[field * 4 + 1 + c] += (v >> 8 * c & 255) * a / 255.0; // what can't be seen has no color
            }
            return sum.Select((s, i) => s / Math.Max(1, count[i / 4])).ToArray();
        }
        // Tried with shops' pictures: smaller and poorer copies are mostly less than 5 away, other products more than 8. A copy too many is better than another product missing.
        return Math.Abs((double)Width * other.Height / Height / other.Width - 1) < 0.03 && FromAfar(this).Zip(FromAfar(other), (a, b) => Math.Abs(a - b)).Average() < 5;
    }

    /// <summary>Turned to the right by so many quarters.</summary>
    public Pixels Turned(int quarters)
    {
        if (quarters == 0)
            return this;
        var to = new int[Data.Length];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                to[x * Height + Height - 1 - y] = Data[y * Width + x];
        return new Pixels(Height, Width, to).Turned(quarters - 1);
    }

    /// <summary>At most this wide and high.</summary>
    public Pixels Within(int most)
    {
        double zoom = Math.Min(1, most / (double)Math.Max(Width, Height));
        return zoom >= 1 ? this : Sized(Math.Max(1, (int)Math.Round(Width * zoom)), Math.Max(1, (int)Math.Round(Height * zoom)));
    }

    public Pixels Sized(int width, int height)
    {
        using var from = ToBitmap();
        using var to = new Bitmap(width, height, PixelFormat.Format32bppPArgb); // multiplied while it's scaled, or see-through pixels would lend the rest their color
        using (var g = Graphics.FromImage(to))
        using (var edges = new ImageAttributes())
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            edges.SetWrapMode(WrapMode.TileFlipXY);
            g.DrawImage(from, new Rectangle(0, 0, width, height), 0, 0, Width, Height, GraphicsUnit.Pixel, edges);
        }
        return From(to);
    }
}
