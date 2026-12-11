namespace MiniMon;

internal enum Side { Left, Top, Right, Bottom }

/// <summary>How MiniMon's windows click together: where one lands next to others, and which belong together then.</summary>
internal static class Snapping
{
    /// <summary>Moves a window that's close to others the last bit, edge to edge, and in line with the one it's at.</summary>
    /// <param name="reach">How close is close, px.</param>
    public static Rectangle Move(Rectangle window, IReadOnlyCollection<Rectangle> others, int reach)
    {
        int? dx = null, dy = null;
        void X(int d) => dx = Math.Abs(d) <= reach && (dx is not int x || Math.Abs(d) < Math.Abs(x)) ? d : dx;
        void Y(int d) => dy = Math.Abs(d) <= reach && (dy is not int y || Math.Abs(d) < Math.Abs(y)) ? d : dy;

        // Edge to edge.
        foreach (var o in others)
        {
            if (window.Top <= o.Bottom + reach && window.Bottom >= o.Top - reach)
            {
                X(o.Right - window.Left);
                X(o.Left - window.Right);
            }
            if (window.Left <= o.Right + reach && window.Right >= o.Left - reach)
            {
                Y(o.Bottom - window.Top);
                Y(o.Top - window.Bottom);
            }
        }

        // In line with what it's now at, unless it's already held that way.
        var snapped = new Rectangle(window.X + (dx ?? 0), window.Y + (dy ?? 0), window.Width, window.Height);
        bool freeX = dx is null, freeY = dy is null;
        foreach (var o in others)
        {
            if (freeX && (snapped.Top == o.Bottom || snapped.Bottom == o.Top))
            {
                X(o.Left - window.Left);
                X(o.Right - window.Right);
                X(o.Left + o.Width / 2 - window.Left - window.Width / 2);
            }
            if (freeY && (snapped.Left == o.Right || snapped.Right == o.Left))
            {
                Y(o.Top - window.Top);
                Y(o.Bottom - window.Bottom);
                Y(o.Top + o.Height / 2 - window.Top - window.Height / 2);
            }
        }
        return new Rectangle(window.X + (dx ?? 0), window.Y + (dy ?? 0), window.Width, window.Height);
    }

    /// <summary>Moves the edge that's being dragged the last bit to an edge of another window.</summary>
    public static Rectangle Resize(Rectangle window, bool left, bool top, bool right, bool bottom, IReadOnlyCollection<Rectangle> others, int reach)
    {
        int Nearest(int edge, IEnumerable<int> edges) => edges.Where(e => Math.Abs(e - edge) <= reach).DefaultIfEmpty(edge).MinBy(e => Math.Abs(e - edge));
        var beside = others.Where(o => window.Top <= o.Bottom + reach && window.Bottom >= o.Top - reach).SelectMany(o => new[] { o.Left, o.Right }).ToList();
        var above = others.Where(o => window.Left <= o.Right + reach && window.Right >= o.Left - reach).SelectMany(o => new[] { o.Top, o.Bottom }).ToList();
        return Rectangle.FromLTRB(
            left ? Nearest(window.Left, beside) : window.Left, top ? Nearest(window.Top, above) : window.Top,
            right ? Nearest(window.Right, beside) : window.Right, bottom ? Nearest(window.Bottom, above) : window.Bottom);
    }

    /// <summary>The side of one window another is attached to, if it is.</summary>
    public static Side? Attached(Rectangle to, Rectangle window)
    {
        const int near = 2;
        bool besideY = window.Top < to.Bottom && window.Bottom > to.Top, besideX = window.Left < to.Right && window.Right > to.Left;
        return besideY && Math.Abs(window.Left - to.Right) <= near ? Side.Right
            : besideY && Math.Abs(window.Right - to.Left) <= near ? Side.Left
            : besideX && Math.Abs(window.Top - to.Bottom) <= near ? Side.Bottom
            : besideX && Math.Abs(window.Bottom - to.Top) <= near ? Side.Top
            : null;
    }

    /// <summary>Every window attached to one, directly or through others, with the side of that one it hangs on.</summary>
    public static List<(T Window, Side Side)> AttachedTo<T>(Rectangle to, IEnumerable<(T Window, Rectangle Bounds)> windows)
    {
        var left = windows.ToList();
        var found = new List<(T, Side)>();
        var next = new Queue<(Rectangle Bounds, Side? Side)>();
        next.Enqueue((to, null));
        while (next.Count > 0)
        {
            var (bounds, side) = next.Dequeue();
            foreach (var w in left.ToList())
            {
                if (Attached(bounds, w.Bounds) is not Side at)
                    continue;
                left.Remove(w);
                found.Add((w.Window, side ?? at));
                next.Enqueue((w.Bounds, side ?? at));
            }
        }
        return found;
    }

    /// <summary>How far something on a side of a window moves when that window moves or changes size.</summary>
    public static Size Along(Side side, Rectangle before, Rectangle after) => side switch
    {
        Side.Right => new Size(after.Right - before.Right, after.Top - before.Top),
        Side.Bottom => new Size(after.Left - before.Left, after.Bottom - before.Bottom),
        _ => new Size(after.Left - before.Left, after.Top - before.Top),
    };
}
