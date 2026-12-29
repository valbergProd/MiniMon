using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>Gives a picture the color of a temperature or a load. Black, white and colored hardware all come out in it, with their shapes and lettering.</summary>
internal static class Tint
{
    /// <summary>How light the darkest, the middle and the lightest parts are (0 to 255), without the few most extreme pixels.</summary>
    public readonly record struct Tones(int Low, int Middle, int High)
    {
        public static Tones Of(Pixels p)
        {
            var count = new int[256];
            int all = 0;
            foreach (int v in p.Data)
            {
                if (v >>> 24 <= 200)
                    continue;
                count[Light(v)]++;
                all++;
            }
            int At(double share)
            {
                int i = 0;
                for (long sum = count[0]; i < 255 && sum < all * share; sum += count[++i]) { }
                return i;
            }
            int low = At(0.03);
            return new Tones(low, At(0.5), Math.Min(255, Math.Max(low + 40, At(0.97))));
        }
    }

    private static int Light(int v) => (299 * (v >> 16 & 255) + 587 * (v >> 8 & 255) + 114 * (v & 255)) / 1000;

    /// <summary>The color for a temperature (°C) or load (%): the automatic ones, but little by little. From where the medium one starts it's just that, and likewise the high one.</summary>
    public static Color ColorOf(int value, int warmFrom, int hotAbove, Palette palette)
    {
        const int before = 20;
        if (value >= hotAbove && hotAbove >= warmFrom)
            return palette.Hot;
        if (value >= warmFrom)
            return Toward(palette.Warm, palette.Hot, (value - warmFrom) / (double)Math.Max(1, hotAbove - warmFrom));
        return Toward(palette.Cool, palette.Warm, Math.Max(0, value - warmFrom + before) / (double)before);
    }

    /// <summary>The color for what a part shows, if it gets one.</summary>
    public static Color? ColorOf(Level now, PictureColor from, int warmFrom, int hotAbove, Palette palette) =>
        ByOf(now, from, warmFrom, hotAbove) is var (value, warm, hot) ? ColorOf(value, warm, hot, palette) : null;

    /// <summary>What a part's color goes by, and from where that's medium and high.</summary>
    private static (int Value, int WarmFrom, int HotAbove)? ByOf(Level now, PictureColor from, int warmFrom, int hotAbove)
    {
        int? by = from switch { PictureColor.None or PictureColor.Fixed => null, PictureColor.Load => now.Load ?? now.Temp, _ => now.Temp ?? now.Load };
        if (now.IsDrive && (from == PictureColor.Load ? now.Load is not null : now.Temp is null))
            (warmFrom, hotAbove) = (hotAbove, View.FullFrom(hotAbove)); // it's by how full it is
        return by is int value ? (value, warmFrom, hotAbove) : null;
    }

    /// <summary>
    /// Which level a part is at, by what its color goes by: 0 for low, 1 for medium, 2 for high. And the one it would be at with a little
    /// more: it has left a level only when it's that far below it, or one that stays right at the edge would get to it again and again.
    /// One that has a color of its own, or none, goes by its temperature.
    /// </summary>
    public static (int Now, int Nearly)? StepOf(Level now, PictureLook look, int warmFrom, int hotAbove)
    {
        var from = look.Color is PictureColor.None or PictureColor.Fixed ? PictureColor.Temperature : look.Color;
        if (ByOf(now, from, warmFrom, hotAbove) is not var (value, warm, hot))
            return null;
        int Step(int v) => v >= hot && hot >= warm ? 2 : v >= warm ? 1 : 0;
        return (Step(value), Step(value + 2));
    }

    /// <summary>The same for a look, which may have a color of its own.</summary>
    public static Color? ColorOf(Level now, PictureLook look, int warmFrom, int hotAbove, Palette palette) =>
        look.Color == PictureColor.Fixed ? look.Tint ?? palette.Cool : ColorOf(now, look.Color, warmFrom, hotAbove, palette);

    /// <summary>The color of its outline and its glow, if they have none of their own: that of what it shows, also where the picture itself doesn't.</summary>
    public static Color AroundOf(Level now, PictureLook look, int warmFrom, int hotAbove, Palette palette) =>
        ColorOf(now, look, warmFrom, hotAbove, palette) ?? ColorOf(now, PictureColor.Temperature, warmFrom, hotAbove, palette) ?? palette.Cool;

    /// <summary>The colors of its outline and its glow, each by the load if that's chosen, else its own if it has one, else the automatic one.</summary>
    public static (Color Outline, Color Glow) AroundOf(PictureNow now)
    {
        var usual = AroundOf(now.Level, now.Look, now.WarmFrom, now.HotAbove, now.Palette);
        var byLoad = now.Busy is int busy ? ColorOf(busy, now.WarmFrom, now.HotAbove, now.Palette) : usual;
        return (now.Look.OutlineByLoad ? byLoad : now.Look.OutlineColor ?? usual, now.Look.GlowByLoad ? byLoad : now.Look.GlowColor ?? usual);
    }

    /// <summary>From one color to another the way they are in a rainbow: green gets to amber by yellow, not by the mud between the two. White and gray aren't in it: they're mixed.</summary>
    private static Color Toward(Color a, Color b, double share)
    {
        if (Math.Min(a.GetSaturation(), b.GetSaturation()) < 0.25f || share is <= 0 or >= 1)
            return Look.Mix(a, b, share);
        double way = (b.GetHue() - a.GetHue() + 540) % 360 - 180; // the shorter one
        double hue = (a.GetHue() + way * share + 360) % 360, light = a.GetBrightness() + (b.GetBrightness() - a.GetBrightness()) * share;
        double strong = (a.GetSaturation() + (b.GetSaturation() - a.GetSaturation()) * share) * (1 - Math.Abs(2 * light - 1));
        int C(int offset) // of red, green and blue
        {
            double at = (offset + hue / 30) % 12;
            return (int)Math.Round(255 * Math.Clamp(light - strong / 2 * Math.Max(-1, Math.Min(Math.Min(at - 3, 9 - at), 1)), 0, 1));
        }
        return Color.FromArgb(C(0), C(8), C(4));
    }

    private static readonly Color Idle = Color.FromArgb(0x74, 0x76, 0x7C);
    private const double IdleShare = 0.9, IdleColor = 0.32;

    /// <summary>The picture in a color.</summary>
    /// <param name="color">Null for its own.</param>
    /// <param name="share">How much of the color it takes, 0 to 1; the rest is its own.</param>
    /// <param name="level">Up to where it has it, from below (0 to 1); above that it's gray, with just a touch of it.</param>
    public static Pixels Of(Pixels p, Tones tones, Color? color, double share, double level = 1)
    {
        var to = new int[p.Data.Length];
        Rows(p, tones, color, share, level, (y, row) => row.CopyTo(to, y * p.Width));
        return new Pixels(p.Width, p.Height, to);
    }

    /// <summary>The same, straight into a picture of that size: that's done whenever a reading changes, so it leaves nothing to clear up.</summary>
    public static void Into(Bitmap to, Pixels p, Tones tones, Color? color, double share, double level = 1)
    {
        var bits = to.LockBits(new Rectangle(0, 0, p.Width, p.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Rows(p, tones, color, share, level, (y, row) => Marshal.Copy(row, 0, bits.Scan0 + y * bits.Stride, p.Width));
        to.UnlockBits(bits);
    }

    /// <summary>The same, into plain pixels that are there already.</summary>
    public static void Into(int[] to, Pixels p, Tones tones, Color? color, double share, double level = 1) =>
        Rows(p, tones, color, share, level, (y, row) => row.CopyTo(to, y * p.Width));

    private static void Rows(Pixels p, Tones tones, Color? color, double share, double level, Action<int, int[]> done)
    {
        int[] ramp = Ramp(tones, color ?? Idle), idle = level >= 1 ? ramp : Ramp(tones, color is Color c ? Look.Mix(Idle, c, IdleColor) : Idle);
        if (color is null)
            share = 0;
        double edge = p.Height * (1 - Math.Clamp(level, 0, 1));
        int[] row = new int[p.Width], below = new int[p.Width];
        for (int y = 0; y < p.Height; y++)
        {
            // The row the level goes through is a little of both, so it moves smoothly.
            double colored = Math.Clamp(y + 1 - edge, 0, 1);
            if (colored < 1)
                Row(p, y, row, idle, IdleShare);
            if (colored > 0)
                Row(p, y, colored < 1 ? below : row, ramp, share);
            if (colored is > 0 and < 1)
                for (int x = 0; x < row.Length; x++)
                    row[x] = Between(row[x], below[x], (int)(colored * 256));
            done(y, row);
        }
    }

    private static int Between(int a, int b, int share)
    {
        int C(int shift) => ((a >> shift & 255) * (256 - share) + (b >> shift & 255) * share >> 8) << shift;
        return a & unchecked((int)0xFF000000) | C(16) | C(8) | C(0);
    }

    /// <summary>
    /// The color for each lightness there is in the picture. Its middle tone goes to the middle, whether the thing is
    /// black or white: there it takes as much color as it can, and what's darker and lighter on it stays so.
    /// </summary>
    private static int[] Ramp(Tones tones, Color color)
    {
        double low = tones.Low / 255.0, high = tones.High / 255.0, middle = tones.Middle / 255.0;
        double bend = Math.Clamp(Math.Log(0.5) / Math.Log(Math.Clamp((middle - low) / (high - low), 0.05, 0.95)), 0.35, 3.5);
        double own = Math.Clamp((0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255, 0.01, 0.99);
        var ramp = new int[256];
        for (int i = 0; i < 256; i++)
        {
            double light = 0.17 + 0.68 * Math.Pow(Math.Clamp((i / 255.0 - low) / (high - low), 0, 1), bend);
            int C(int c)
            {
                double v = c / 255.0;
                return (int)Math.Round(255 * Math.Clamp(light <= own ? v * light / own : v + (1 - v) * (light - own) / (1 - own), 0, 1));
            }
            ramp[i] = C(color.R) << 16 | C(color.G) << 8 | C(color.B);
        }
        return ramp;
    }

    private static void Row(Pixels p, int y, int[] to, int[] ramp, double share)
    {
        int s = (int)Math.Round(Math.Clamp(share, 0, 1) * 256), keep = 256 - s;
        for (int x = 0; x < to.Length; x++)
        {
            int v = p.Data[y * p.Width + x], c = ramp[Light(v)];
            to[x] = v >>> 24 == 0 ? 0 : v & unchecked((int)0xFF000000)
                | ((v >> 16 & 255) * keep + (c >> 16 & 255) * s >> 8) << 16
                | ((v >> 8 & 255) * keep + (c >> 8 & 255) * s >> 8) << 8
                | (v & 255) * keep + (c & 255) * s >> 8;
        }
    }
}
