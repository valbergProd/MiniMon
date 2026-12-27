using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MiniMon;

/// <summary>Opens a picture file: bytes in, pixels out. The first bytes decide what it is, not its name.
/// Files from elsewhere are only opened in the closed-off helper (<see cref="PictureHelper"/>), never by the MiniMon that shows the readings.</summary>
internal static class PictureFile
{
    public const int MostBytes = 25_000_000, MostPixels = 50_000_000, MostSide = 2048;

    public static string KindOf(ReadOnlySpan<byte> b) =>
        b.Length < 12 ? "?" :
        b[0] == 0x89 && b[1] == 'P' && b[2] == 'N' && b[3] == 'G' ? "PNG" :
        b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? "JPEG" :
        b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P' ? "WebP" :
        b[4] == 'f' && b[5] == 't' && b[6] == 'y' && b[7] == 'p' ? (b[8] == 'a' && b[9] == 'v' ? "AVIF" : b[8] == 'h' && b[9] == 'e' ? "HEIC" : "?") : "?";

    public static Pixels Read(byte[] file, int mostSide = MostSide)
    {
        if (file.Length > MostBytes)
            throw new InvalidDataException("larger than 25 MB");
        return (KindOf(file) switch
        {
            "PNG" or "JPEG" => ByWindows(file),
            var other => throw new InvalidDataException($"can't open {other}"),
        }).Within(mostSide);
    }

    private static Pixels ByWindows(byte[] file)
    {
        using var stream = new MemoryStream(file);
        using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false); // reads only the header
        if ((long)image.Width * image.Height > MostPixels)
            throw new InvalidDataException("more than 50 megapixels");
        if (image.PropertyIdList.Contains(0x0112) && image.GetPropertyItem(0x0112)?.Value is { Length: >= 1 } turned)
            image.RotateFlip(turned[0] switch
            {
                2 => RotateFlipType.RotateNoneFlipX, 3 => RotateFlipType.Rotate180FlipNone, 4 => RotateFlipType.Rotate180FlipX, 5 => RotateFlipType.Rotate90FlipX,
                6 => RotateFlipType.Rotate90FlipNone, 7 => RotateFlipType.Rotate270FlipX, 8 => RotateFlipType.Rotate270FlipNone, _ => RotateFlipType.RotateNoneFlipNone,
            });
        using var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(image, new Rectangle(0, 0, image.Width, image.Height), new Rectangle(0, 0, image.Width, image.Height), GraphicsUnit.Pixel);
        }
        return Pixels.From(bitmap);
    }
}
