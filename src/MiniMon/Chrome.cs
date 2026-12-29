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

    public static Edges operator +(Edges a, Edges b) => new(a.Left + b.Left, a.Top + b.Top, a.Right + b.Right, a.Bottom + b.Bottom);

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
/// What a window's background and frame are like: the frame's thickness (0 is none) and corners, and how
/// much larger or smaller than what's in the window the background is, and the frame than the background. The MiniMon window's are the look's
/// (Window → Background and Frame); a module has its own frame, and a background just as large as it is.
/// </summary>
internal readonly record struct WindowShape(int Border, bool Rounded, Edges BackgroundEdges, Edges FrameEdges)
{
    /// <summary>The dividers in it, which may go beyond the background; a frame setup has none.</summary>
    public DividerLook Dividers { get; init; } = DividerLook.Default;

    public static WindowShape Of(Look look) => new(look.BorderWidth, look.Rounded, look.BackgroundEdges, look.FrameEdges) { Dividers = look.Grid.On ? DividerLook.Default : look.Divider };

    public static WindowShape Of(TextFrame frame) => new(frame.Width, frame.Rounded, default, frame.IsOn ? frame.Edges : default);
}

/// <summary>
/// A window's background and frame (minimal design), each of which the user can make larger or
/// smaller than what's in the window, side by side (Settings → Appearance → Background, Frame).
/// </summary>
internal static class Chrome
{
    /// <summary>How much larger than its content a window must be to have room for both, px.</summary>
    public static Edges Around(Look look, bool minimal, float scale) => Around(WindowShape.Of(look), minimal, scale);

    public static Edges Around(WindowShape shape, bool minimal, float scale) =>
        !minimal ? default : Edges.Larger(WithoutDividers(shape, scale), shape.Dividers.Beyond(shape.BackgroundEdges).Scaled(scale));

    private static Edges WithoutDividers(WindowShape shape, float scale) =>
        Edges.Larger(default, Edges.Larger(BackgroundEdges(shape, scale), shape.Border > 0 ? FrameEdges(shape, scale) : default));

    /// <summary>How much of that only the dividers need: the window's edge is that far from what looks like it.</summary>
    public static Edges ForDividers(Look look, bool minimal, float scale)
    {
        if (!minimal)
            return default;
        var (all, rest) = (Around(look, minimal, scale), WithoutDividers(WindowShape.Of(look), scale));
        return new Edges(0, all.Top - rest.Top, 0, all.Bottom - rest.Bottom);
    }

    /// <summary>The thickest frame that fits in the space there is around the text anyway, px.</summary>
    private const int Slim = 5;

    /// <summary>How much of a frame needs room of its own, so it doesn't cover the text.</summary>
    public static int Thick(int border, float scale) => Math.Max(0, border - Math.Max(Slim, (int)(Slim * scale)));

    /// <summary>
    /// How much of the user's frame around the window is there, from 0 to 1. Around a live motherboard it goes with the background: whole
    /// while most of that is there, fainter with the last quarter of it, and gone when the background is, or it would be a line around
    /// nothing. Another window can be just a frame and its text.
    /// </summary>
    /// <param name="backgroundOpacity">How much of the background is there, from 0 to 1.</param>
    public static double FrameStrength(Look look, bool minimal, bool liveBoard, double backgroundOpacity) =>
        look.BorderWidth <= 0 ? 0 : !(minimal && liveBoard) ? 1 : look.BackgroundHidden ? 0 : Math.Clamp(backgroundOpacity * 4, 0, 1);

    /// <summary>How thick a frame can be drawn: the classic design has no room for a thick one.</summary>
    public static int FrameWidth(int border, bool minimal) => minimal ? border : Math.Min(border, Slim);

    private static Edges Plus(Edges e, int more) => new(e.Left + more, e.Top + more, e.Right + more, e.Bottom + more);
    private static Edges BackgroundEdges(WindowShape shape, float scale) => Plus(shape.BackgroundEdges.Scaled(scale), Thick(shape.Border, scale));
    private static Edges FrameEdges(WindowShape shape, float scale) => Plus((shape.BackgroundEdges + shape.FrameEdges).Scaled(scale), Thick(shape.Border, scale));

    /// <summary>
    /// A line between readings, as tall as it should be for the background: it takes up the same share of the
    /// background's height as it does of the content's, so it follows when the background is made larger or smaller.
    /// </summary>
    /// <param name="edges">What the background adds to the content, px.</param>
    public static Rectangle Follow(Rectangle line, Rectangle content, Edges edges)
    {
        if (content.Height <= 0 || edges is { Top: 0, Bottom: 0 })
            return line;
        var background = edges.Around(content);
        int At(int y) => background.Top + (int)Math.Round((y - content.Top) * (double)background.Height / content.Height);
        int top = At(line.Top);
        return new Rectangle(line.X, top, line.Width, Math.Max(1, At(line.Bottom) - top));
    }

    /// <summary>Whether the background fills the whole window, or there's something see-through around it.</summary>
    public static bool Fills(Look look, bool minimal, float scale) => !minimal || BackgroundEdges(WindowShape.Of(look), scale) == Around(look, minimal, scale);

    /// <summary>Where the background is in a window of a size.</summary>
    public static Rectangle Background(Look look, bool minimal, float scale, Size window) => Background(WindowShape.Of(look), minimal, scale, window);

    public static Rectangle Background(WindowShape shape, bool minimal, float scale, Size window) =>
        minimal ? BackgroundEdges(shape, scale).Around(Content(shape, minimal, scale, window)) : new Rectangle(Point.Empty, window);

    /// <summary>Where the frame is.</summary>
    public static Rectangle Frame(Look look, bool minimal, float scale, Size window) => Frame(WindowShape.Of(look), minimal, scale, window);

    public static Rectangle Frame(WindowShape shape, bool minimal, float scale, Size window) =>
        minimal ? FrameEdges(shape, scale).Around(Content(shape, minimal, scale, window)) : new Rectangle(Point.Empty, window);

    private static Rectangle Content(WindowShape shape, bool minimal, float scale, Size window)
    {
        var around = Around(shape, minimal, scale);
        return Rectangle.FromLTRB(around.Left, around.Top, window.Width - around.Right, window.Height - around.Bottom);
    }

    /// <summary>What can be seen of a window of a size: what others snap to.</summary>
    public static Rectangle Visible(Look look, bool minimal, float scale, Size window) => Visible(WindowShape.Of(look), minimal, scale, window);

    public static Rectangle Visible(WindowShape shape, bool minimal, float scale, Size window)
    {
        var background = Background(shape, minimal, scale, window);
        return shape.Border > 0 ? Rectangle.Union(background, Frame(shape, minimal, scale, window)) : background;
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

    /// <summary>
    /// Draws a frame that's one with the frames of the windows next to it: open where it touches them
    /// (<paramref name="open"/>, from where to where along each side, in the area's coordinates), so
    /// together they have one frame around them. Its corners are only rounded where nothing touches.
    /// </summary>
    public static void PaintFrame(Graphics g, Rectangle r, int width, Color color, int radius, IReadOnlyList<(Side Side, int From, int To)> open)
    {
        if (open.Count == 0)
        {
            PaintFrame(g, r, width, color, radius);
            return;
        }
        if (width == 0 || r.Width <= 0 || r.Height <= 0)
            return;
        var state = g.Save();
        // Neighbors side by side along one side are one opening.
        var merged = new List<(Side Side, int From, int To)>();
        foreach (var o in open.OrderBy(o => o.Side).ThenBy(o => o.From))
        {
            if (merged.Count > 0 && merged[^1].Side == o.Side && o.From <= merged[^1].To + 1)
                merged[^1] = merged[^1] with { To = Math.Max(merged[^1].To, o.To) };
            else
                merged.Add(o);
        }
        open = merged;
        // Left out along each open side, but not at its ends: there the frame turns into the neighbor's.
        using var clip = new Region(Rectangle.Inflate(r, 2, 2));
        foreach (var (side, from, to) in open)
        {
            bool across = side is Side.Top or Side.Bottom;
            int start = Math.Max(from + width, across ? r.Left + width : r.Top + width), end = Math.Min(to - width, across ? r.Right - width : r.Bottom - width);
            if (end <= start)
                continue;
            clip.Exclude(side switch
            {
                Side.Top => Rectangle.FromLTRB(start, r.Top - 2, end, r.Top + width),
                Side.Bottom => Rectangle.FromLTRB(start, r.Bottom - width, end, r.Bottom + 2),
                Side.Left => Rectangle.FromLTRB(r.Left - 2, start, r.Left + width, end),
                _ => Rectangle.FromLTRB(r.Right - width, start, r.Right + 2, end),
            });
        }
        // A corner with neighbors on both its sides is inside the group: no frame there either.
        bool Reaches(Side side, int at) => open.Any(o => o.Side == side && o.From <= at + width && o.To >= at - width);
        foreach (var (horizontal, vertical, x, y) in new[] { (Side.Top, Side.Left, r.Left, r.Top), (Side.Top, Side.Right, r.Right - width, r.Top), (Side.Bottom, Side.Right, r.Right - width, r.Bottom - width), (Side.Bottom, Side.Left, r.Left, r.Bottom - width) })
        {
            if (Reaches(horizontal, horizontal == Side.Top && vertical == Side.Left || horizontal == Side.Bottom && vertical == Side.Left ? r.Left : r.Right)
                && Reaches(vertical, horizontal == Side.Top ? r.Top : r.Bottom))
                clip.Exclude(new Rectangle(x - (vertical == Side.Left ? 2 : 0), y - (horizontal == Side.Top ? 2 : 0), width + 2, width + 2));
        }
        g.SetClip(clip, CombineMode.Intersect);
        // A corner where something touches near it goes on square.
        bool Near(Side side, int at) => open.Any(o => o.Side == side && o.From <= at + radius + width && o.To >= at - radius - width);
        float Corner(Side a, int atA, Side b, int atB) => radius > 0 && !Near(a, atA) && !Near(b, atB) ? radius : 0;
        float topLeft = Corner(Side.Top, r.Left, Side.Left, r.Top), topRight = Corner(Side.Top, r.Right, Side.Right, r.Top);
        float bottomRight = Corner(Side.Bottom, r.Right, Side.Right, r.Bottom), bottomLeft = Corner(Side.Bottom, r.Left, Side.Left, r.Bottom);
        if (topLeft + topRight + bottomRight + bottomLeft == 0)
        {
            using var brush = new SolidBrush(color);
            g.FillRectangle(brush, r.X, r.Y, r.Width, width);
            g.FillRectangle(brush, r.X, r.Bottom - width, r.Width, width);
            g.FillRectangle(brush, r.X, r.Y, width, r.Height);
            g.FillRectangle(brush, r.Right - width, r.Y, width, r.Height);
        }
        else
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using var pen = new Pen(color, width);
            float half = width / 2f;
            using var path = Rounded(RectangleF.Inflate(r, -half, -half), Math.Max(0, topLeft - half), Math.Max(0, topRight - half), Math.Max(0, bottomRight - half), Math.Max(0, bottomLeft - half));
            g.DrawPath(pen, path);
        }
        g.Restore(state);
    }

    /// <summary>A rectangle with a radius of its own at each corner; 0 is square.</summary>
    public static GraphicsPath Rounded(RectangleF r, float topLeft, float topRight, float bottomRight, float bottomLeft)
    {
        var path = new GraphicsPath();
        float D(float radius) => Math.Min(2 * radius, Math.Min(r.Width, r.Height));
        void Arc(float x, float y, float d, float start, PointF square)
        {
            if (d >= 1)
                path.AddArc(x, y, d, d, start, 90);
            else
                path.AddLine(square, square);
        }
        float tl = D(topLeft), tr = D(topRight), br = D(bottomRight), bl = D(bottomLeft);
        Arc(r.X, r.Y, tl, 180, new PointF(r.X, r.Y));
        Arc(r.Right - tr, r.Y, tr, 270, new PointF(r.Right, r.Y));
        Arc(r.Right - br, r.Bottom - br, br, 0, new PointF(r.Right, r.Bottom));
        Arc(r.X, r.Bottom - bl, bl, 90, new PointF(r.X, r.Bottom));
        path.CloseFigure();
        return path;
    }

    /// <summary>Draws the user's own frame, if any, just inside an area.</summary>
    public static void PaintFrame(Graphics g, Rectangle r, int width, Color color, int radius)
    {
        if (width == 0 || r.Width <= 0 || r.Height <= 0)
            return;
        width = Math.Min(width, (Math.Min(r.Width, r.Height) + 1) / 2); // then it's filled
        if (radius > 0)
        {
            var state = g.Save();
            if (width >= radius)
            {
                // Thicker than its corner is round: round outside, square inside.
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                using var ring = Rounded((RectangleF)r, radius);
                var inside = Rectangle.Inflate(r, -width, -width);
                if (inside.Width > 0 && inside.Height > 0)
                    ring.AddRectangle(inside);
                using var fill = new SolidBrush(color);
                g.FillPath(fill, ring);
                g.Restore(state);
                return;
            }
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
