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
