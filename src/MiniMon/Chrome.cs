using System.Drawing.Drawing2D;
using System.Globalization;

namespace MiniMon;

/// <summary>Pixels to add on each side of something, at 100% scaling; below 0 takes off.</summary>
internal readonly record struct Edges(int Left, int Top, int Right, int Bottom)
{
    public const int Min = -50, Max = 200;

    public Edges Scaled(float scale)
    {
        int S(int px) => (int)Math.Round(px * scale);
        return new Edges(S(Left), S(Top), S(Right), S(Bottom));
    }

    /// <summary>The larger of two on each side.</summary>
    public static Edges Larger(Edges a, Edges b) =>
        new(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top), Math.Max(a.Right, b.Right), Math.Max(a.Bottom, b.Bottom));

    /// <summary>A rectangle made larger by this.</summary>
    public Rectangle Around(Rectangle r) =>
        Rectangle.FromLTRB(r.Left - Left, r.Top - Top, Math.Max(r.Left - Left + 1, r.Right + Right), Math.Max(r.Top - Top + 1, r.Bottom + Bottom));

    public string Save() => FormattableString.Invariant($"{Left}|{Top}|{Right}|{Bottom}");

    public static Edges Parse(string text)
    {
        var n = text.Split('|').Select(p => int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? Math.Clamp(v, Min, Max) : 0).ToArray();
        return n.Length == 4 ? new Edges(n[0], n[1], n[2], n[3]) : default;
    }
}

/// <summary>
/// A window's background and frame (minimal design), each of which the user can make larger or
/// smaller than what's in the window, side by side (Settings → Appearance → Background, Frame).
/// </summary>
internal static class Chrome
{
    /// <summary>How much larger than its content a window must be to have room for both, px.</summary>
    public static Edges Around(Look look, bool minimal, float scale) =>
        !minimal ? default : Edges.Larger(default, Edges.Larger(look.BackgroundEdges.Scaled(scale), look.BorderWidth > 0 ? look.FrameEdges.Scaled(scale) : default));

    /// <summary>Whether the background fills the whole window, or there's something see-through around it.</summary>
    public static bool Fills(Look look, bool minimal, float scale) => !minimal || look.BackgroundEdges.Scaled(scale) == Around(look, minimal, scale);

    /// <summary>Where the background is in a window of a size.</summary>
    public static Rectangle Background(Look look, bool minimal, float scale, Size window) =>
        minimal ? look.BackgroundEdges.Scaled(scale).Around(Content(look, minimal, scale, window)) : new Rectangle(Point.Empty, window);

    /// <summary>Where the frame is.</summary>
    public static Rectangle Frame(Look look, bool minimal, float scale, Size window) =>
        minimal ? look.FrameEdges.Scaled(scale).Around(Content(look, minimal, scale, window)) : new Rectangle(Point.Empty, window);

    private static Rectangle Content(Look look, bool minimal, float scale, Size window)
    {
        var around = Around(look, minimal, scale);
        return Rectangle.FromLTRB(around.Left, around.Top, window.Width - around.Right, window.Height - around.Bottom);
    }

    /// <summary>What can be seen of a window of a size: what others snap to.</summary>
    public static Rectangle Visible(Look look, bool minimal, float scale, Size window)
    {
        var background = Background(look, minimal, scale, window);
        return look.BorderWidth > 0 ? Rectangle.Union(background, Frame(look, minimal, scale, window)) : background;
    }

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(2 * radius, Math.Min(r.Width, r.Height));
        if (d < 1)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Draws the user's own frame, if any, just inside an area.</summary>
    public static void PaintFrame(Graphics g, Rectangle r, int width, Color color, int radius)
    {
        if (width == 0 || r.Width <= 0 || r.Height <= 0)
            return;
        if (radius > 0)
        {
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using var pen = new Pen(color, width);
            using var path = Rounded(RectangleF.Inflate(r, -width / 2f, -width / 2f), radius - width / 2f);
            g.DrawPath(pen, path);
            g.Restore(state);
            return;
        }
        // Four solid bars: sharp at any thickness.
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, r.X, r.Y, r.Width, width);
        g.FillRectangle(brush, r.X, r.Bottom - width, r.Width, width);
        g.FillRectangle(brush, r.X, r.Y, width, r.Height);
        g.FillRectangle(brush, r.Right - width, r.Y, width, r.Height);
    }
}
