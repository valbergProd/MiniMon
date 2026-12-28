namespace MiniMon;

/// <summary>What goes around a picture's shape: an outline, a glow, or both, with the glow beginning where the outline ends.</summary>
internal static class Surround
{
    /// <summary>How many pixels it reaches beyond the picture; 0 if there's neither.</summary>
    public static int ReachOf(PictureLook look, float scale) => look.Outline == 0 && look.Glow == 0 ? 0 : (int)MathF.Ceiling(WidthOf(look, scale) + look.Glow * scale) + 1;

    /// <summary>How wide the outline is, in pixels on the screen: never too thin to be seen.</summary>
    public static float WidthOf(PictureLook look, float scale) => look.Outline == 0 ? 0 : Math.Max(1, look.Outline * scale);

    /// <summary>Draws it into a field of that size: premultiplied pixels, over nothing.</summary>
    /// <param name="outline">In pixels; 0 for none.</param>
    /// <param name="glow">How far it shines from there, in pixels; 0 for not at all.</param>
    /// <param name="strength">In percent: a stronger one is brighter, and stays bright for longer.</param>
    public static void Paint(float[] far, int[] to, int count, float outline, Color outlineColor, float glow, int strength, Color glowColor)
    {
        float bright = 0.35f + 0.65f * strength / 100, falls = 2.6f - 1.5f * strength / 100, end = outline + Math.Max(glow, 0) + 1;
        // How bright it is so far out, in eighths of a pixel.
        const int steps = 8;
        Span<float> lights = stackalloc float[Math.Clamp((int)(glow * steps) + 2, 2, 4000)];
        for (int i = 0; i < lights.Length; i++)
            lights[i] = glow > 0 ? bright * MathF.Pow(Math.Max(0, 1 - i / (glow * steps)), falls) : 0;
        for (int i = 0; i < count; i++)
        {
            float d = far[i];
            if (d >= end)
            {
                to[i] = 0;
                continue;
            }
            float line = outline > 0 ? Math.Clamp(outline + 0.5f - d, 0, 1) : 0, light = 0;
            if (glow > 0 && line < 1)
                light = d <= outline ? bright : lights[Math.Min((int)((d - outline) * steps + 0.5f), lights.Length - 1)];
            light *= 1 - line;
            float a = line + light;
            if (a < 0.004f)
            {
                to[i] = 0;
                continue;
            }
            int C(int l, int g) => (int)(l * line + g * light + 0.5f);
            to[i] = Math.Min(255, (int)(a * 255 + 0.5f)) << 24 | C(outlineColor.R, glowColor.R) << 16 | C(outlineColor.G, glowColor.G) << 8 | C(outlineColor.B, glowColor.B);
        }
    }

    /// <summary>Puts one premultiplied pixel over another.</summary>
    public static int Over(int top, int below)
    {
        int a = top >>> 24;
        if (a == 255 || below == 0)
            return top;
        if (a == 0)
            return below;
        int through = 255 - a;
        uint rb = (uint)(below & 0x00FF00FF) * (uint)through + 0x00800080, ag = (uint)(below >>> 8 & 0x00FF00FF) * (uint)through + 0x00800080;
        rb = rb + (rb >> 8 & 0x00FF00FF) >> 8 & 0x00FF00FF;
        ag = ag + (ag >> 8 & 0x00FF00FF) & 0xFF00FF00;
        return top + (int)(rb | ag);
    }

    /// <summary>A pixel's colors multiplied by its alpha.</summary>
    public static int Multiplied(int v)
    {
        int a = v >>> 24;
        return a == 255 ? v : a == 0 ? 0 : a << 24 | (v >> 16 & 255) * a / 255 << 16 | (v >> 8 & 255) * a / 255 << 8 | (v & 255) * a / 255;
    }
}

/// <summary>
/// How far each pixel is from the nearest one of a picture. The field is larger than the picture on each side, by what's asked for.
/// What it needs for that is kept for the next time.
/// </summary>
internal sealed class DistanceField
{
    private const float Far = 1e12f;

    private float[] _far = [], _from = [], _to = [], _start = [];
    private int[] _nearest = [], _inRow = [], _at = [], _which = [], _half = [];
    private DistanceField? _coarse;

    /// <summary>In pixels: 0 where the picture is opaque.</summary>
    public float[] Values => _far;

    /// <param name="alpha">The picture's pixels: only how opaque they are counts. An edge that's half there is half a pixel further away, so what's around it is as smooth.</param>
    public void Measure(int[] alpha, int width, int height, int reach)
    {
        int w = width + 2 * reach, h = height + 2 * reach, most = Math.Max(w, h);
        Room(w * h);
        if (_from.Length < most)
            (_from, _to, _at, _start, _which, _inRow) = (new float[most], new float[most], new int[most], new float[most + 1], new int[most], new int[most]);
        if (_nearest.Length < w * h)
            _nearest = new int[w * h]; // the pixel it's nearest to: first in its row, then of all, as y << 16 | x
        var (far, from, to, nearest) = (_far, _from, _to, _nearest);
        // Along the rows, and from that along the columns: that makes it the distance in every direction (Felzenszwalb and Huttenlocher).
        for (int y = 0; y < h; y++)
        {
            int row = y * w;
            bool any = false;
            if (y >= reach && y < h - reach)
            {
                Array.Fill(from, Far, 0, w);
                int its = (y - reach) * width;
                for (int x = 0; x < width; x++)
                {
                    int a = alpha[its + x] >>> 24;
                    if (a < 12)
                        continue;
                    float less = 1 - a / 255f;
                    from[x + reach] = less * less;
                    any = true;
                }
            }
            if (!any)
            {
                Array.Fill(far, Far, row, w);
                continue;
            }
            Nearest(w);
            Array.Copy(to, 0, far, row, w);
            Array.Copy(_which, 0, nearest, row, w);
        }
        float furthest = reach + 2, limit = furthest * furthest;
        for (int x = 0; x < w; x++)
        {
            for (int y = 0, i = x; y < h; y++, i += w)
                (from[y], _inRow[y]) = (far[i], nearest[i]);
            Nearest(h);
            for (int y = 0, i = x; y < h; y++, i += w)
            {
                if (to[y] >= limit)
                {
                    far[i] = furthest;
                    continue;
                }
                // To the edge itself: that's further away by what the pixel isn't covered.
                int row = _which[y], column = _inRow[row], dx = column - x, dy = row - y;
                far[i] = MathF.Sqrt(dx * dx + dy * dy) + 1 - (alpha[(row - reach) * width + column - reach] >>> 24) / 255f;
            }
        }
        // Along a slanted edge that goes in small steps, which would be seen in a glow: they're evened out.
        Even(w, h, 1, w);
        Even(h, w, w, 1);
    }

    /// <summary>The same for something that moves: from half the pixels each way, which is enough for a wide glow, and takes a quarter of the time.</summary>
    /// <param name="reach">An even number.</param>
    public void MeasureQuickly(int[] alpha, int width, int height, int reach)
    {
        int w = (width + 1) / 2, h = (height + 1) / 2;
        if (_half.Length < w * h)
            _half = new int[w * h];
        for (int y = 0; y < h; y++)
        {
            int upper = 2 * y * width, lower = 2 * y + 1 < height ? upper + width : -1;
            for (int x = 0; x < w; x++)
            {
                int left = 2 * x, right = left + 1 < width ? left + 1 : -1;
                int sum = (alpha[upper + left] >>> 24) + (right > 0 ? alpha[upper + right] >>> 24 : 0) + (lower > 0 ? (alpha[lower + left] >>> 24) + (right > 0 ? alpha[lower + right] >>> 24 : 0) : 0);
                _half[y * w + x] = sum / 4 << 24;
            }
        }
        _coarse ??= new DistanceField();
        _coarse.Measure(_half, w, h, reach / 2);
        int coarse = w + reach, rows = h + reach, wide = width + 2 * reach, high = height + 2 * reach;
        Room(wide * high);
        var (values, far) = (_coarse._far, _far);
        for (int y = 0; y < high; y++)
        {
            // Each pixel is a quarter of the way from the middle of a coarse one to the next. What's taken off is half a pixel, and as
            // much again for slanted edges, which come out a little too far away, the more so the coarser it is.
            int near = y / 2 * coarse, other = Math.Clamp(y / 2 + (y % 2 == 0 ? -1 : 1), 0, rows - 1) * coarse;
            for (int x = 0, i = y * wide; x < wide; x++, i++)
            {
                int at = x >> 1, next = Math.Clamp(at + ((x & 1) == 0 ? -1 : 1), 0, coarse - 1);
                far[i] = Math.Max(0, 1.125f * values[near + at] + 0.375f * (values[near + next] + values[other + at]) + 0.125f * values[other + next] - 0.95f);
            }
        }
    }

    private void Room(int count)
    {
        if (_far.Length < count)
            _far = new float[count];
    }

    /// <summary>Only the distances are kept: for a picture that's still.</summary>
    public void Trim() => (_nearest, _half, _coarse) = ([], [], null);

    /// <summary>For each place along a line: the least of what's at any other, and the square of how far away that is.</summary>
    private void Nearest(int count)
    {
        var (from, to, at, start, which) = (_from, _to, _at, _start, _which);
        int last = -1;
        for (int q = 0; q < count; q++)
        {
            if (from[q] >= Far)
                continue;
            while (true)
            {
                if (last < 0)
                {
                    (last, at[0], start[0]) = (0, q, float.NegativeInfinity);
                    break;
                }
                int p = at[last];
                float meet = (from[q] + (float)q * q - from[p] - (float)p * p) / (2 * (q - p));
                if (meet > start[last])
                {
                    last++;
                    (at[last], start[last]) = (q, meet);
                    break;
                }
                last--;
            }
        }
        if (last < 0)
        {
            Array.Fill(to, Far, 0, count);
            return;
        }
        for (int q = 0, j = 0; q < count; q++)
        {
            while (j < last && start[j + 1] < q)
                j++;
            int away = q - at[j];
            to[q] = (float)away * away + from[at[j]];
            which[q] = at[j];
        }
    }

    /// <summary>Makes each of the values in a line the mean of it and the two on either side.</summary>
    private void Even(int count, int lines, int step, int next)
    {
        var (values, was) = (_far, _from);
        for (int line = 0; line < lines; line++)
        {
            int first = line * next;
            for (int i = 0, at = first; i < count; i++, at += step)
                was[i] = values[at];
            for (int i = 2, at = first + 2 * step; i < count - 2; i++, at += step)
                values[at] = (was[i - 2] + 2 * was[i - 1] + 3 * was[i] + 2 * was[i + 1] + was[i + 2]) * (1 / 9f);
        }
    }
}
