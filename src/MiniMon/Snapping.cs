namespace MiniMon;

internal enum Side { Left, Top, Right, Bottom }

/// <summary>How MiniMon's windows click together: where one lands next to others, and which belong together then.</summary>
internal static class Snapping
{
    /// <summary>Moves a window that's close to others the last bit, edge to edge, and in line with the one it's at.</summary>
    /// <param name="reach">How close is close, px.</param>
    public static Rectangle Move(Rectangle window, IReadOnlyCollection<Rectangle> others, int reach)
    {
        var (dx, dy) = Snap(window, others, reach);
        return new Rectangle(window.X + (dx ?? 0), window.Y + (dy ?? 0), window.Width, window.Height);
    }

    /// <summary>
    /// How far windows that are dragged together move the last bit: as far as the one of them that's
    /// closest to another window would on its own.
    /// </summary>
    public static Size MoveGroup(IReadOnlyCollection<Rectangle> group, IReadOnlyCollection<Rectangle> others, int reach) =>
        SnapGroup(group, others, reach) is var (x, y) ? new Size(x ?? 0, y ?? 0) : default;

    /// <summary>As <see cref="MoveGroup"/>, with null where they don't snap (0 is that they're already in place).</summary>
    public static (int? X, int? Y) SnapGroup(IReadOnlyCollection<Rectangle> group, IReadOnlyCollection<Rectangle> others, int reach)
    {
        int? dx = null, dy = null;
        foreach (var window in group)
        {
            var (x, y) = Snap(window, others, reach);
            if (x is int a && (dx is not int b || Math.Abs(a) < Math.Abs(b)))
                dx = a;
            if (y is int c && (dy is not int d || Math.Abs(c) < Math.Abs(d)))
                dy = c;
        }
        return (dx, dy);
    }

    /// <summary>How far a window snaps across and down, or null where it doesn't (0 is that it's already in place).</summary>
    private static (int? X, int? Y) Snap(Rectangle window, IReadOnlyCollection<Rectangle> others, int reach)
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
        return (dx, dy);
    }

    /// <summary>
    /// Where a window goes to come loose from the others: the shortest way out, until it's a gap away
    /// from all of them, on the screen if it can be.
    /// </summary>
    public static Point Free(Rectangle window, IReadOnlyCollection<Rectangle> others, Rectangle screen, int gap)
    {
        foreach (bool onScreen in new[] { true, false })
        {
            Point? best = null;
            int shortest = int.MaxValue;
            foreach (var (x, y) in new[] { (0, -1), (0, 1), (-1, 0), (1, 0) })
            {
                for (int d = gap; d < shortest && d < 5000; d++)
                {
                    var moved = new Rectangle(window.X + x * d, window.Y + y * d, window.Width, window.Height);
                    if (onScreen && !screen.Contains(moved))
                        break;
                    var room = Rectangle.Inflate(moved, gap, gap);
                    if (others.Any(o => o.IntersectsWith(room)))
                        continue;
                    (best, shortest) = (moved.Location, d);
                    break;
                }
            }
            if (best is Point found)
                return found;
        }
        return window.Location;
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

    /// <summary>
    /// Where a window touches others it's attached to: on which side, and from where to where along it,
    /// on the screen (x along the top and bottom, y along the sides).
    /// </summary>
    public static List<(Side Side, int From, int To)> Touching(Rectangle window, IEnumerable<Rectangle> others)
    {
        var touching = new List<(Side, int, int)>();
        foreach (var o in others)
        {
            switch (Attached(window, o))
            {
                case Side side and (Side.Top or Side.Bottom):
                    touching.Add((side, Math.Max(window.Left, o.Left), Math.Min(window.Right, o.Right)));
                    break;
                case Side side:
                    touching.Add((side, Math.Max(window.Top, o.Top), Math.Min(window.Bottom, o.Bottom)));
                    break;
            }
        }
        return touching;
    }

    /// <summary>How far something on a side of a window moves when that window moves or changes size.</summary>
    public static Size Along(Side side, Rectangle before, Rectangle after) => side switch
    {
        Side.Right => new Size(after.Right - before.Right, after.Top - before.Top),
        Side.Bottom => new Size(after.Left - before.Left, after.Bottom - before.Bottom),
        _ => new Size(after.Left - before.Left, after.Top - before.Top),
    };
}
