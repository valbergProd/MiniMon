namespace MiniMon;

/// <summary>
/// Takes the background away from a picture of a product: when it's one color or a soft gradient, by following it in
/// from the edges; when the picture is transparent already, by tidying the edge. Says no to everything else.
/// Colors are compared in Oklab times 100, where 1 is about the smallest difference one can see.
/// </summary>
internal sealed class CutOut
{
    public enum Backdrop { Clear, Checkered, Plain, Photo }

    /// <param name="Where">What isn't empty of it.</param>
    /// <param name="Doubts">Why it may not have gone well.</param>
    public sealed record Result(Pixels Picture, Rectangle Where, IReadOnlyList<string> Doubts);

    private const int Levels = 256;
    private const float PerUnit = 8; // the maps count in eighths of a unit

    private readonly int _w, _h, _n;
    private readonly int[] _px;
    private readonly float[] _l, _a, _b;
    private readonly Surface _back = new();
    private readonly byte[] _cost = [], _level = [], _costSoft = [], _levelSoft = [];

    public Backdrop Kind { get; }
    /// <summary>How much of the picture's frame has the background's color, and how even that is.</summary>
    public float FrameShare { get; private set; }
    public float Sigma { get; private set; }
    /// <summary>The background is pure white, as the shops make it.</summary>
    public bool PureWhite { get; private set; }
    /// <summary>What's cut: the picture without such strips.</summary>
    public Pixels Source { get; }

    public CutOut(Pixels picture)
    {
        picture = Source = Unpadded(picture);
        (_w, _h, _n) = (picture.Width, picture.Height, picture.Width * picture.Height);
        _px = picture.Data;
        _l = _a = _b = [];
        if (IsClear())
        {
            Kind = Backdrop.Clear;
            return;
        }
        _px = Flat(_px);
        (_l, _a, _b) = (new float[_n], new float[_n], new float[_n]);
        ToLab();
        if (IsDark())
            Closer();
        if (IsCheckered())
        {
            Kind = Backdrop.Checkered;
            return;
        }
        if (!FitBackground())
        {
            Kind = Backdrop.Photo;
            return;
        }
        Kind = Backdrop.Plain;
        (_cost, _costSoft) = (new byte[_n], new byte[_n]);
        MapCost();
        Parallel.Invoke(() => _levelStrict = MapLevels(_cost), () => _levelBold = MapLevels(_costSoft));
        if (!PureWhite && LookAgain(_levelStrict!))
        {
            MapCost();
            Parallel.Invoke(() => _levelStrict = MapLevels(_cost), () => _levelBold = MapLevels(_costSoft));
        }
        (_level, _levelSoft) = (_levelStrict!, _levelBold!);
    }

    private byte[]? _levelStrict, _levelBold;

    // ---- What kind of background -----------------------------------------------------------

    /// <summary>How much of the frame has to be pure white, for white to be the background.</summary>
    private const float LeastWhite = 0.15f;

    /// <summary>
    /// Some shops add see-through strips beside a picture that has a white background of its own. The strips go. A processor fills
    /// its rectangle just as well, but its edge isn't white: there, what's see-through is the background.
    /// </summary>
    private static Pixels Unpadded(Pixels p)
    {
        int left = p.Width, top = p.Height, right = -1, bottom = -1, solid = 0;
        for (int y = 0, i = 0; y < p.Height; y++)
            for (int x = 0; x < p.Width; x++, i++)
                if ((p.Data[i] >>> 24) >= 128)
                {
                    solid++;
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
                }
        var inner = Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
        bool IsWhite(int x, int y) => (p.Data[y * p.Width + x] & 0xFCFCFC) == 0xFCFCFC;
        if (solid == p.Data.Length || right < left || solid < inner.Width * (double)inner.Height * 0.995 ||
            Enumerable.Range(left, inner.Width).Sum(x => (IsWhite(x, top) ? 1 : 0) + (IsWhite(x, bottom) ? 1 : 0)) + Enumerable.Range(top, inner.Height).Sum(y => (IsWhite(left, y) ? 1 : 0) + (IsWhite(right, y) ? 1 : 0)) < (inner.Width + inner.Height) * 2 * LeastWhite)
            return p;
        var to = new int[inner.Width * inner.Height];
        for (int y = 0; y < inner.Height; y++)
            for (int x = 0; x < inner.Width; x++)
                to[y * inner.Width + x] = p.Data[(top + y) * p.Width + left + x] | unchecked((int)0xFF000000);
        return new Pixels(inner.Width, inner.Height, to);
    }

    private bool IsClear()
    {
        int clear = 0, frame = 0, frameClear = 0;
        for (int y = 0, i = 0; y < _h; y++)
            for (int x = 0; x < _w; x++, i++)
            {
                bool c = (_px[i] >>> 24) < 16;
                if (c)
                    clear++;
                if (x == 0 || y == 0 || x == _w - 1 || y == _h - 1)
                {
                    frame++;
                    if (c)
                        frameClear++;
                }
            }
        return clear > _n * 0.04 || (clear > _n * 0.004 && frameClear > frame * 0.25);
    }

    /// <summary>On white, if a few pixels are see-through anyway.</summary>
    private static int[] Flat(int[] px)
    {
        if (!px.Any(p => (p >>> 24) != 255))
            return px;
        var flat = new int[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            int p = px[i], a = p >>> 24;
            int On(int shift) => (((p >> shift) & 255) * a + 255 * (255 - a) + 127) / 255;
            flat[i] = unchecked((int)0xFF000000) | On(16) << 16 | On(8) << 8 | On(0);
        }
        return flat;
    }

    /// <summary>A gray checkerboard painted into the picture: two even grays along the frame that change at the same distance all the time.</summary>
    private bool IsCheckered()
    {
        int found = 0, looked = 0;
        foreach (int y in new[] { 1, _h - 2 })
        {
            looked++;
            // Where the lightness jumps, along the row
            var jumps = new List<int>();
            int last = 0;
            float level = _l[y * _w];
            for (int x = 1; x < _w; x++)
            {
                int i = y * _w + x;
                if (MathF.Abs(_a[i]) + MathF.Abs(_b[i]) > 3 || _l[i] < 45)
                {
                    jumps.Clear();
                    last = x;
                    level = _l[i];
                    continue;
                }
                if (MathF.Abs(_l[i] - level) > 4 && x - last >= 3)
                {
                    jumps.Add(x - last);
                    last = x;
                    level = _l[i];
                }
                else if (x - last == 2)
                    level = _l[i]; // past the blurred edge
            }
            if (jumps.Count >= 8)
            {
                var steps = jumps.Skip(1).Order().ToArray();
                int mid = steps[steps.Length / 2];
                if (mid is >= 4 and <= 64 && steps.Count(s => Math.Abs(s - mid) <= 1) > steps.Length * 0.8)
                    found++;
            }
        }
        return found == looked;
    }

    // ---- Colors ----------------------------------------------------------------------------

    private static readonly float[] Linear = Enumerable.Range(0, 256).Select(v => v <= 10 ? v / 255f / 12.92f : MathF.Pow((v / 255f + 0.055f) / 1.055f, 2.4f)).ToArray();

    public static void Lab(int p, out float l, out float a, out float b)
    {
        float r = Linear[(p >> 16) & 255], g = Linear[(p >> 8) & 255], u = Linear[p & 255];
        float x = MathF.Cbrt(0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * u),
              y = MathF.Cbrt(0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * u),
              z = MathF.Cbrt(0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * u);
        l = 100 * (0.2104542553f * x + 0.7936177850f * y - 0.0040720468f * z);
        a = 100 * (1.9779984951f * x - 2.4285922050f * y + 0.4505937099f * z);
        b = 100 * (0.0259040371f * x + 0.7827717662f * y - 0.8086757660f * z);
    }

    private void ToLab() => Parallel.For(0, _h, y =>
    {
        int last = 0;
        float l = 0, a = 0, b = 0;
        for (int i = y * _w, end = i + _w; i < end; i++)
        {
            if (_px[i] != last)
                Lab(last = _px[i], out l, out a, out b);
            (_l[i], _a[i], _b[i]) = (l, a, b);
        }
    });

    private bool IsDark()
    {
        var frame = Enumerable.Range(0, _w).SelectMany(x => new[] { x, _n - _w + x }).Concat(Enumerable.Range(0, _h).SelectMany(y => new[] { y * _w, y * _w + _w - 1 })).Select(i => _l[i]).Order().ToArray();
        return frame[frame.Length / 2] < 30;
    }

    /// <summary>
    /// Oklab keeps the darkest tones far apart, though they all look black. On a black background the noise that JPEG leaves along the outline would
    /// count as product. This is the correction its author gives for it.
    /// </summary>
    private void Closer() => Parallel.For(0, _h, y =>
    {
        const float k1 = 0.206f, k2 = 0.03f, k3 = (1 + k1) / (1 + k2);
        for (int i = y * _w, end = i + _w; i < end; i++)
        {
            float l = _l[i] / 100, at = k3 * l - k1, share = l < 1e-4f ? 0 : 0.5f * (at + MathF.Sqrt(at * at + 4 * k2 * k3 * l)) / l;
            (_l[i], _a[i], _b[i]) = (_l[i] * share, _a[i] * share, _b[i] * share);
        }
    });

    // ---- The background's color --------------------------------------------------------------

    /// <summary>A smooth surface for each of the three channels: 1, x, y, xy, x², y².</summary>
    private sealed class Surface
    {
        public readonly double[,] C = new double[3, 6];
        public bool Flat = true;
        private float[,]? _grid;
        private int _across, _down;
        private float _cellX, _cellY;

        /// <summary>From now on measured in a grid instead.</summary>
        public void Set(float[,] grid, int across, int down, float cellX, float cellY) => (_grid, _across, _down, _cellX, _cellY) = (grid, across, down, cellX, cellY);

        public void At(float x, float y, out float l, out float a, out float b)
        {
            if (Flat)
            {
                (l, a, b) = ((float)C[0, 0], (float)C[1, 0], (float)C[2, 0]);
                return;
            }
            if (_grid is { } g)
            {
                float gx = Math.Clamp(x / _cellX - 0.5f, 0, _across - 1), gy = Math.Clamp(y / _cellY - 0.5f, 0, _down - 1);
                int x0 = (int)gx, y0 = (int)gy, x1 = Math.Min(_across - 1, x0 + 1), y1 = Math.Min(_down - 1, y0 + 1);
                gx -= x0;
                gy -= y0;
                float Mix(int k) => (g[y0 * _across + x0, k] * (1 - gx) + g[y0 * _across + x1, k] * gx) * (1 - gy) + (g[y1 * _across + x0, k] * (1 - gx) + g[y1 * _across + x1, k] * gx) * gy;
                (l, a, b) = (Mix(0), Mix(1), Mix(2));
                return;
            }
            double xy = x * y, xx = x * x, yy = y * y;
            l = (float)(C[0, 0] + C[0, 1] * x + C[0, 2] * y + C[0, 3] * xy + C[0, 4] * xx + C[0, 5] * yy);
            a = (float)(C[1, 0] + C[1, 1] * x + C[1, 2] * y + C[1, 3] * xy + C[1, 4] * xx + C[1, 5] * yy);
            b = (float)(C[2, 0] + C[2, 1] * x + C[2, 2] * y + C[2, 3] * xy + C[2, 4] * xx + C[2, 5] * yy);
        }
    }

    private float FromBack(int i)
    {
        _back.At(i % _w / (float)_w, i / _w / (float)_h, out float l, out float a, out float b);
        return Far(_l[i] - l, _a[i] - a, _b[i] - b);
    }

    private static float Far(float l, float a, float b) => MathF.Sqrt(l * l + a * a + b * b);

    /// <summary>Is there one color, or a soft gradient, along the picture's frame?</summary>
    private bool FitBackground()
    {
        int thick = Math.Clamp(Math.Min(_w, _h) / 250, 2, 6);
        var frame = new List<int>();
        for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
            {
                if (x == thick && y >= thick && y < _h - thick)
                    x = _w - thick;
                if ((x + y) % 3 == 0)
                    frame.Add(y * _w + x);
            }

        // Pure white is what shops deliver. Then the product may reach the frame too, on several sides.
        float white = frame.Count(i => (_px[i] & 0xFCFCFC) == 0xFCFCFC) / (float)frame.Count;
        if (white >= LeastWhite)
        {
            Lab(-1, out float l, out float a, out float b);
            (_back.C[0, 0], _back.C[1, 0], _back.C[2, 0]) = (l, a, b);
            var near = frame.Select(FromBack).Where(d => d < 1.5f).ToList();
            var (share, sigma) = (near.Count / (float)frame.Count, MathF.Sqrt(near.Sum(d => d * d) / near.Count));
            // Unless the white fades into something else, softly, all the way around
            if (share < 0.85f && FitSurface(frame) && FrameShare >= 0.9f && FrameShare > share + 0.12f)
                return true;
            _back.Flat = true;
            (_back.C[0, 0], _back.C[1, 0], _back.C[2, 0]) = (l, a, b);
            (FrameShare, Sigma, PureWhite) = (share, sigma, true);
            return true;
        }
        return FitSurface(frame);
    }

    /// <summary>Starts from the color that's most common there, and fits a soft surface to all that's near it.</summary>
    private bool FitSurface(List<int> frame)
    {
        int Bin(int i) => (int)(_l[i] / 3) << 16 | (int)((_a[i] + 60) / 3) << 8 | (int)((_b[i] + 60) / 3);
        var bins = frame.GroupBy(Bin).ToDictionary(g => g.Key, g => g.Count());
        int best = 0, most = -1;
        foreach (int bin in bins.Keys)
        {
            int sum = 0;
            for (int l = -1; l <= 1; l++)
                for (int a = -1; a <= 1; a++)
                    for (int b = -1; b <= 1; b++)
                        sum += bins.GetValueOrDefault(bin + (l << 16) + (a << 8) + b);
            if (sum > most)
                (best, most) = (bin, sum);
        }
        var start = frame.Where(i => Math.Abs((Bin(i) >> 16) - (best >> 16)) <= 1 && Math.Abs(((Bin(i) >> 8) & 255) - ((best >> 8) & 255)) <= 1 && Math.Abs((Bin(i) & 255) - (best & 255)) <= 1).ToList();
        (_back.C[0, 0], _back.C[1, 0], _back.C[2, 0]) = (start.Average(i => _l[i]), start.Average(i => _a[i]), start.Average(i => _b[i]));

        float within = 12;
        _back.Flat = false;
        for (int round = 0; round < 6; round++)
        {
            var ata = new double[6, 6];
            var atb = new double[3, 6];
            var v = new double[6];
            int used = 0;
            foreach (int i in frame)
            {
                if (FromBack(i) > within)
                    continue;
                used++;
                double x = i % _w / (double)_w, y = i / _w / (double)_h;
                (v[0], v[1], v[2], v[3], v[4], v[5]) = (1, x, y, x * y, x * x, y * y);
                for (int p = 0; p < 6; p++)
                {
                    for (int q = 0; q < 6; q++)
                        ata[p, q] += v[p] * v[q];
                    atb[0, p] += v[p] * _l[i];
                    atb[1, p] += v[p] * _a[i];
                    atb[2, p] += v[p] * _b[i];
                }
            }
            if (used < 60)
                return false;
            for (int p = 1; p < 6; p++)
                ata[p, p] += 1e-4 * used; // no wild curves where there's little to hold on to
            for (int c = 0; c < 3; c++)
                Solve(ata, atb, c);
            double sum = 0;
            int near = 0;
            foreach (int i in frame)
                if (FromBack(i) is var d && d <= within)
                {
                    sum += d * d;
                    near++;
                }
            Sigma = (float)Math.Sqrt(sum / Math.Max(1, near));
            within = Math.Clamp(4 * Sigma + 0.8f, 1.5f, 10);
        }
        FrameShare = frame.Count(i => FromBack(i) <= Math.Max(2.5f, 4 * Sigma)) / (float)frame.Count;
        return FrameShare >= 0.80f && Sigma < 3;
    }

    /// <summary>
    /// The frame only tells so much about what the light does in the middle. With the background roughly found, its color is measured everywhere it
    /// is, and guessed from there under the product. Then smaller differences count.
    /// </summary>
    private bool LookAgain(byte[] level)
    {
        int lo = (int)(PerUnit * Low), cell = Math.Max(8, Math.Max(_w, _h) / 64), across = (_w + cell - 1) / cell, down = (_h + cell - 1) / cell;
        var sum = new double[across * down, 3];
        var count = new double[across * down];
        const int apart = 4; // not right beside the product
        for (int y = apart; y < _h - apart; y++)
            for (int x = apart; x < _w - apart; x++)
            {
                int i = y * _w + x;
                if (level[i] > lo || level[i - apart] > lo || level[i + apart] > lo || level[i - apart * _w] > lo || level[i + apart * _w] > lo)
                    continue;
                int c = y / cell * across + x / cell;
                sum[c, 0] += _l[i];
                sum[c, 1] += _a[i];
                sum[c, 2] += _b[i];
                count[c]++;
            }
        var grid = new float[across * down, 3];
        var known = new bool[across * down];
        int left = 0;
        for (int c = 0; c < count.Length; c++)
            if (count[c] > cell)
            {
                known[c] = true;
                for (int k = 0; k < 3; k++)
                    grid[c, k] = (float)(sum[c, k] / count[c]);
            }
            else
                left++;
        if (left == count.Length)
            return false;
        // Inwards from what's known, ring by ring
        while (left > 0)
        {
            var more = new List<(int At, float L, float A, float B)>();
            for (int y = 0; y < down; y++)
                for (int x = 0; x < across; x++)
                {
                    int c = y * across + x, n = 0;
                    if (known[c])
                        continue;
                    float l = 0, a = 0, b = 0;
                    for (int yy = Math.Max(0, y - 2); yy <= Math.Min(down - 1, y + 2); yy++)
                        for (int xx = Math.Max(0, x - 2); xx <= Math.Min(across - 1, x + 2); xx++)
                            if (known[yy * across + xx])
                            {
                                l += grid[yy * across + xx, 0];
                                a += grid[yy * across + xx, 1];
                                b += grid[yy * across + xx, 2];
                                n++;
                            }
                    if (n > 0)
                        more.Add((c, l / n, a / n, b / n));
                }
            foreach (var (c, l, a, b) in more)
            {
                known[c] = true;
                (grid[c, 0], grid[c, 1], grid[c, 2]) = (l, a, b);
            }
            left -= more.Count;
        }
        _back.Set(grid, across, down, cell / (float)_w, cell / (float)_h);
        double off = 0;
        int seen = 0;
        for (int y = apart; y < _h - apart; y += 2)
            for (int x = apart; x < _w - apart; x += 2)
            {
                int i = y * _w + x;
                if (level[i] > lo || level[i - apart] > lo || level[i + apart] > lo || level[i - apart * _w] > lo || level[i + apart * _w] > lo)
                    continue;
                float d = FromBack(i);
                off += d * d;
                seen++;
            }
        Sigma = Math.Min(Sigma, (float)Math.Sqrt(off / Math.Max(1, seen)));
        return true;
    }

    /// <summary>What's surely background is no further from its color than this.</summary>
    private float Low => Math.Max(0.8f, 0.5f + 2.5f * Sigma);

    private void Solve(double[,] of, double[,] to, int channel)
    {
        var a = (double[,])of.Clone();
        var x = new double[6];
        for (int i = 0; i < 6; i++)
            x[i] = to[channel, i];
        for (int i = 0; i < 6; i++)
        {
            int p = i;
            for (int r = i + 1; r < 6; r++)
                if (Math.Abs(a[r, i]) > Math.Abs(a[p, i]))
                    p = r;
            if (p != i)
            {
                for (int k = 0; k < 6; k++)
                    (a[i, k], a[p, k]) = (a[p, k], a[i, k]);
                (x[i], x[p]) = (x[p], x[i]);
            }
            for (int r = 0; r < 6; r++)
            {
                if (r == i)
                    continue;
                double f = a[r, i] / a[i, i];
                for (int k = i; k < 6; k++)
                    a[r, k] -= f * a[i, k];
                x[r] -= f * x[i];
            }
        }
        for (int i = 0; i < 6; i++)
            _back.C[channel, i] = x[i] / a[i, i];
    }

    // ---- How far from the background, and how far one must go to get there ---------------------

    /// <summary>
    /// For every pixel how far its color is from the background's. In the second map a soft shadow costs little: the background's color, only
    /// darker, and without edges. An edge is where the lightness changes much more from one pixel to the next than it does a bit further
    /// around; a shadow may be steep, but it's never sharp. That map looks at slightly smoothed colors, or the photo's noise would stop it.
    /// </summary>
    private void MapCost()
    {
        var (l, a, b) = (Smooth(_l), Smooth(_a), Smooth(_b));
        (_darker, _gray, _calm) = (new bool[_n], new bool[_n], new bool[_n]);
        int around = Math.Clamp(Math.Max(_w, _h) / 200, 3, 8);
        float steepest = Math.Clamp(5000f / Math.Max(_w, _h), 4, 10); // the same shadow is steeper in a smaller picture
        Parallel.For(0, _h, y =>
        {
            float fy = y / (float)_h;
            for (int x = 0, i = y * _w; x < _w; x++, i++)
            {
                _back.At(x / (float)_w, fy, out float bl, out float ba, out float bb);
                float d = Far(_l[i] - bl, _a[i] - ba, _b[i] - bb), darker = bl - l[i];
                _cost[i] = (byte)Math.Min(Levels - 1, (int)(d * PerUnit));
                // Less light on it makes all three smaller by the same share
                float light = bl > 1 ? Math.Clamp(l[i] / bl, 0, 1) : 1, hue = MathF.Sqrt((a[i] - ba * light) * (a[i] - ba * light) + (b[i] - bb * light) * (b[i] - bb * light));
                float near = Slope(1);
                _calm[i] = near < 1.2f;
                if (darker is > 0 and < 45 && hue < 2.5f)
                    d = Math.Min(d, 0.5f * hue + 0.1f * near + Math.Max(0, near - steepest) + 1.5f * Math.Max(0, near - Slope(around)));
                float Slope(int reach) // per two pixels
                {
                    int x0 = Math.Max(0, x - reach), x1 = Math.Min(_w - 1, x + reach), y0 = Math.Max(0, y - reach), y1 = Math.Min(_h - 1, y + reach);
                    float across = (l[y * _w + x1] - l[y * _w + x0]) * 2 / Math.Max(1, x1 - x0), down = (l[y1 * _w + x] - l[y0 * _w + x]) * 2 / Math.Max(1, y1 - y0);
                    return MathF.Sqrt(across * across + down * down);
                }
                _costSoft[i] = (byte)Math.Min(Levels - 1, (int)(d * PerUnit));
                _darker[i] = darker is > 0.3f and < 45;
                _gray[i] = hue < 3;
            }
        });
    }

    private bool[] _darker = [], _gray = [], _calm = [];

    /// <summary>The mean of each pixel and its eight neighbors.</summary>
    private float[] Smooth(float[] of)
    {
        var across = new float[_n];
        var to = new float[_n];
        Parallel.For(0, _h, y =>
        {
            int row = y * _w;
            for (int x = 0; x < _w; x++)
                across[row + x] = (of[row + Math.Max(0, x - 1)] + of[row + x] + of[row + Math.Min(_w - 1, x + 1)]) / 3;
        });
        Parallel.For(0, _h, y =>
        {
            int row = y * _w, up = Math.Max(0, y - 1) * _w, down = Math.Min(_h - 1, y + 1) * _w;
            for (int x = 0; x < _w; x++)
                to[row + x] = (across[up + x] + across[row + x] + across[down + x]) / 3;
        });
        return to;
    }

    /// <summary>For every pixel the lowest tolerance at which the background reaches it from the frame.</summary>
    private byte[] MapLevels(byte[] cost)
    {
        var level = new byte[_n];
        var done = new bool[_n];
        var next = new int[_n];
        var first = new int[Levels];
        Array.Fill(first, -1);
        void Push(int i, int l)
        {
            level[i] = (byte)l;
            done[i] = true;
            next[i] = first[l];
            first[l] = i;
        }
        for (int x = 0; x < _w; x++)
        {
            Push(x, cost[x]);
            if (_h > 1)
                Push(_n - _w + x, cost[_n - _w + x]);
        }
        for (int y = 1; y < _h - 1; y++)
        {
            Push(y * _w, cost[y * _w]);
            if (_w > 1)
                Push(y * _w + _w - 1, cost[y * _w + _w - 1]);
        }
        for (int l = 0; l < Levels; l++)
            while (first[l] >= 0)
            {
                int i = first[l], x = i % _w;
                first[l] = next[i];
                if (x > 0 && !done[i - 1]) Push(i - 1, Math.Max(l, cost[i - 1]));
                if (x < _w - 1 && !done[i + 1]) Push(i + 1, Math.Max(l, cost[i + 1]));
                if (i >= _w && !done[i - _w]) Push(i - _w, Math.Max(l, cost[i - _w]));
                if (i < _n - _w && !done[i + _w]) Push(i + _w, Math.Max(l, cost[i + _w]));
            }
        return level;
    }

    // ---- The cut ---------------------------------------------------------------------------

    private const byte Back = 0, Faint = 1, Product = 2, Shadow = 3;

    /// <summary>
    /// Below the first tolerance it's background, above the second it's product. In between is what's hard: noise along the
    /// outline, soft shadows, and white parts on white. The noise is thin, a shadow changes slowly, and what's left is product.
    /// </summary>
    public Result Cut()
    {
        var doubts = new List<string>();
        if (Kind == Backdrop.Clear)
            return Tidy(doubts);
        if (Kind != Backdrop.Plain)
            throw new InvalidOperationException("No background to follow");

        int lo = Math.Clamp((int)(Low * PerUnit), 1, Levels - 3), hi = Math.Clamp((int)(Math.Max(8, 2 * Low) * PerUnit), lo + 1, Levels - 2);

        var is_ = new byte[_n];
        for (int i = 0; i < _n; i++)
            is_[i] = _level[i] <= lo ? Back : _level[i] <= hi ? Faint : Product;
        FindShadow(is_, lo, doubts);
        KeepFaint(is_, lo);
        if (is_.Contains(Shadow))
            TakeLines(is_);

        var product = new bool[_n];
        for (int i = 0; i < _n; i++)
            product[i] = is_[i] == Product;
        var picture = Edge(product);
        var where = KeepParts(picture);
        Check(product, hi, doubts);
        return new Result(new Pixels(_w, _h, picture), where, doubts);
    }

    /// <summary>Connected areas of what's asked for, one at a time.</summary>
    private IEnumerable<List<int>> Areas(Func<int, bool> of)
    {
        var seen = new bool[_n];
        var work = new Stack<int>();
        for (int s = 0; s < _n; s++)
        {
            if (seen[s] || !of(s))
                continue;
            var area = new List<int>();
            seen[s] = true;
            work.Push(s);
            while (work.Count > 0)
            {
                int i = work.Pop(), x = i % _w;
                area.Add(i);
                if (x > 0) Go(i - 1);
                if (x < _w - 1) Go(i + 1);
                if (i >= _w) Go(i - _w);
                if (i < _n - _w) Go(i + _w);
            }
            yield return area;
            void Go(int j)
            {
                if (!seen[j] && of(j))
                {
                    seen[j] = true;
                    work.Push(j);
                }
            }
        }
    }

    /// <summary>
    /// A soft shadow: gray, darker than the background, changing slowly, and bordering on the background along a good part of its outline. Where
    /// there is one, its darker core right beside the product is looked for as well, less strictly.
    /// </summary>
    private void FindShadow(byte[] is_, int lo, List<string> doubts)
    {
        int soft = (int)(PerUnit * Math.Max(1.25f, 2 * Sigma)), all = is_.Count(v => v != Back), taken = 0;
        var found = Open(i => is_[i] != Back && _levelSoft[i] <= soft && _darker[i], i => is_[i] == Back, _n / 5000, 0.25f);
        taken = found.Sum(a => a.Count);
        if (taken == 0)
            return;
        if (taken > all * 0.6)
        {
            doubts.Add("shadow or product?");
            return;
        }
        foreach (int i in found.SelectMany(a => a))
            is_[i] = Shadow;
        TakeCore(is_, soft, all);
        UpToEdge(is_);
        Behind(is_, lo, all);
    }

    /// <summary>
    /// Right beside the product JPEG's noise stops the shadow. From where it stopped, it goes on for as far as that noise reaches, while the color
    /// stays the shadow's own.
    /// </summary>
    private void UpToEdge(byte[] is_)
    {
        const int block = 8;
        const float same = 5;
        var steps = new byte[_n];
        var ring = new Queue<(int At, float L, float A, float B)>();
        for (int i = 0; i < _n; i++)
            if (is_[i] == Shadow)
                ring.Enqueue((i, _l[i], _a[i], _b[i]));
        while (ring.Count > 0)
        {
            var (i, l, a, b) = ring.Dequeue();
            if (steps[i] >= block)
                continue;
            int x = i % _w;
            void Go(int j)
            {
                if (is_[j] is not (Faint or Product) || !_darker[j] || Far(_l[j] - l, _a[j] - a, _b[j] - b) > same)
                    return;
                is_[j] = Shadow;
                steps[j] = (byte)(steps[i] + 1);
                ring.Enqueue((j, l, a, b));
            }
            if (x > 0) Go(i - 1);
            if (x < _w - 1) Go(i + 1);
            if (i >= _w) Go(i - _w);
            if (i < _n - _w) Go(i + _w);
        }
    }

    /// <summary>
    /// Once the shadow is background, so is the background behind it, which could only be reached through the shadow. Nobody could measure the
    /// light there, so a small area may be a little off, as long as nothing in it stands out.
    /// </summary>
    private void Behind(byte[] is_, int lo, int all)
    {
        var work = new Stack<int>();
        for (int i = 0; i < _n; i++)
            if (is_[i] == Shadow)
                work.Push(i);
        while (work.Count > 0)
        {
            int i = work.Pop(), x = i % _w;
            void Go(int j)
            {
                if (is_[j] == Faint && _cost[j] <= lo)
                {
                    is_[j] = Shadow;
                    work.Push(j);
                }
            }
            if (x > 0) Go(i - 1);
            if (x < _w - 1) Go(i + 1);
            if (i >= _w) Go(i - _w);
            if (i < _n - _w) Go(i + _w);
        }
        float off = lo + 2.5f * PerUnit;
        foreach (var area in Areas(i => is_[i] == Faint && _calm[i] && _cost[i] <= off).Where(a => a.Count >= 9 && a.Count < all * 0.025).ToList())
            if (area.Any(i => (i % _w > 0 && is_[i - 1] == Shadow) || (i % _w < _w - 1 && is_[i + 1] == Shadow) || (i >= _w && is_[i - _w] == Shadow) || (i < _n - _w && is_[i + _w] == Shadow)))
                foreach (int i in area)
                    is_[i] = Back;
    }

    private void TakeCore(byte[] is_, int soft, int all)
    {
        foreach (var area in Open(i => is_[i] is Faint or Product && _levelSoft[i] <= soft * 4 && _darker[i], i => is_[i] is Back or Shadow, 12, 0.3f))
            if (area.Count < all * 0.05 && area.Any(i => Near(i).Any(j => is_[j] == Shadow)))
                foreach (int i in area)
                    is_[i] = Shadow;
    }

    /// <summary>Where a shadow ends sharply a line of it is left: gray, thin, the shadow on one side and the background on the other.</summary>
    private void TakeLines(byte[] is_)
    {
        var left = new bool[_n];
        for (int i = 0; i < _n; i++)
            left[i] = is_[i] is Faint or Product;
        var body = Body(left);
        foreach (var area in Areas(i => left[i] && !body[i] && _darker[i] && _gray[i]).ToList())
        {
            int shadow = 0, back = 0, border = 0;
            foreach (int i in area)
            {
                int x = i % _w;
                void Look(int j)
                {
                    if (left[j] && !body[j] && _darker[j] && _gray[j])
                        return;
                    border++;
                    if (is_[j] == Shadow)
                        shadow++;
                    else if (is_[j] == Back)
                        back++;
                }
                if (x > 0) Look(i - 1);
                if (x < _w - 1) Look(i + 1);
                if (i >= _w) Look(i - _w);
                if (i < _n - _w) Look(i + _w);
            }
            if (shadow > border * 0.25 && back > border * 0.25)
                foreach (int i in area)
                    is_[i] = Shadow;
        }
    }

    /// <summary>What's at least three pixels thick.</summary>
    private bool[] Body(bool[] some)
    {
        var body = new bool[_n];
        for (int y = 1; y < _h - 1; y++)
            for (int x = 1, i = y * _w + 1; x < _w - 1; x++, i++)
                if (some[i] && some[i - 1] && some[i + 1] && some[i - _w] && some[i + _w] && some[i - _w - 1] && some[i - _w + 1] && some[i + _w - 1] && some[i + _w + 1])
                    for (int yy = -1; yy <= 1; yy++)
                        for (int xx = -1; xx <= 1; xx++)
                            body[i + yy * _w + xx] = true;
        return body;
    }

    private IEnumerable<int> Near(int i)
    {
        int x = i % _w, y = i / _w;
        for (int yy = Math.Max(0, y - 2); yy <= Math.Min(_h - 1, y + 2); yy++)
            for (int xx = Math.Max(0, x - 2); xx <= Math.Min(_w - 1, x + 2); xx++)
                yield return yy * _w + xx;
    }

    /// <summary>
    /// Areas of at least this many pixels that are open to the background along at least this part of their outline. Only areas with some body:
    /// the thin line of mixed colors around the whole product would tie everything together.
    /// </summary>
    private List<List<int>> Open(Func<int, bool> of, Func<int, bool> background, int least, float share)
    {
        var some = new bool[_n];
        for (int i = 0; i < _n; i++)
            some[i] = of(i);
        var body = Body(some);
        var found = new List<List<int>>();
        foreach (var area in Areas(i => body[i]))
        {
            if (area.Count < least)
                continue;
            int border = 0, open = 0;
            foreach (int i in area)
            {
                int x = i % _w;
                void Look(int j)
                {
                    if (some[j])
                        return;
                    border++;
                    if (background(j))
                        open++;
                }
                if (x > 0) Look(i - 1);
                if (x < _w - 1) Look(i + 1);
                if (i >= _w) Look(i - _w);
                if (i < _n - _w) Look(i + _w);
            }
            if (open >= border * share)
                found.Add(area);
        }
        return found;
    }

    /// <summary>
    /// White on white: what's hardly different from the background, but lies behind an outline that one can see, belongs to the product
    /// when it's more than a thin line of noise.
    /// </summary>
    private void KeepFaint(byte[] is_, int lo)
    {
        int thin = Math.Max(2, Math.Max(_w, _h) / 400);
        // How deep inside the faint area each of its pixels lies
        var deep = new byte[_n];
        var ring = new Queue<int>();
        for (int i = 0; i < _n; i++)
        {
            if (is_[i] != Faint)
                continue;
            int x = i % _w, y = i / _w;
            if ((x > 0 && is_[i - 1] != Faint) || (x < _w - 1 && is_[i + 1] != Faint) || (y > 0 && is_[i - _w] != Faint) || (y < _h - 1 && is_[i + _w] != Faint))
            {
                deep[i] = 1;
                ring.Enqueue(i);
            }
        }
        var middle = new Queue<(int At, int Steps)>();
        while (ring.Count > 0)
        {
            int i = ring.Dequeue(), x = i % _w;
            if (deep[i] > thin)
            {
                middle.Enqueue((i, 0));
                continue;
            }
            void Go(int j)
            {
                if (is_[j] == Faint && deep[j] == 0)
                {
                    deep[j] = (byte)(deep[i] + 1);
                    ring.Enqueue(j);
                }
            }
            if (x > 0) Go(i - 1);
            if (x < _w - 1) Go(i + 1);
            if (i >= _w) Go(i - _w);
            if (i < _n - _w) Go(i + _w);
        }
        // From there back out to the outline, and everything further in
        var keep = new bool[_n];
        foreach (var (i, _) in middle)
            keep[i] = true;
        while (middle.Count > 0)
        {
            var (i, steps) = middle.Dequeue();
            int x = i % _w;
            void Go(int j)
            {
                if (is_[j] != Faint || keep[j] || (deep[j] != 0 && steps >= 2 * thin + 2))
                    return;
                keep[j] = true;
                middle.Enqueue((j, deep[j] == 0 ? 0 : steps + 1));
            }
            if (x > 0) Go(i - 1);
            if (x < _w - 1) Go(i + 1);
            if (i >= _w) Go(i - _w);
            if (i < _n - _w) Go(i + _w);
        }
        Believe(is_, keep, lo);

        // The rest is noise where it's near the background, and part of the product where it isn't.
        var near = new byte[_n];
        for (int i = 0; i < _n; i++)
            if (is_[i] is Back or Shadow)
                ring.Enqueue(i);
        while (ring.Count > 0)
        {
            int i = ring.Dequeue(), x = i % _w;
            if (near[i] > 2 * thin + 1)
                continue;
            void Go(int j)
            {
                if (near[j] == 0 && is_[j] == Faint && !keep[j])
                {
                    near[j] = (byte)(near[i] + 1);
                    ring.Enqueue(j);
                }
            }
            if (x > 0) Go(i - 1);
            if (x < _w - 1) Go(i + 1);
            if (i >= _w) Go(i - _w);
            if (i < _n - _w) Go(i + _w);
        }
        for (int i = 0; i < _n; i++)
            if (is_[i] == Faint)
                is_[i] = keep[i] || near[i] == 0 ? Product : Back;
    }

    /// <summary>
    /// Which of the faint areas are parts of the product: they're mostly closed in, and either clearly different from the background or large. The
    /// noise that JPEG leaves along the outline is small and close to the background's color, and what's open to the background on most sides is a
    /// shadow.
    /// </summary>
    private void Believe(byte[] is_, bool[] keep, int lo)
    {
        const int block = 8; // JPEG works in squares of this size, so its noise reaches no further
        var near = new byte[_n];
        var ring = new Queue<int>();
        int product = 0;
        for (int i = 0; i < _n; i++)
            if (is_[i] == Product)
            {
                product++;
                ring.Enqueue(i);
            }
        while (ring.Count > 0)
        {
            int i = ring.Dequeue(), x = i % _w;
            if (near[i] >= block)
                continue;
            void Go(int j)
            {
                if (near[j] == 0 && is_[j] != Product)
                {
                    near[j] = (byte)(near[i] + 1);
                    ring.Enqueue(j);
                }
            }
            if (x > 0) Go(i - 1);
            if (x < _w - 1) Go(i + 1);
            if (i >= _w) Go(i - _w);
            if (i < _n - _w) Go(i + _w);
        }
        var areas = new List<(List<int> Area, float Open, float Close, float Cost, bool Lighter)>();
        foreach (var area in Areas(i => keep[i]))
        {
            int border = 0, open = 0, close = 0, darker = 0;
            foreach (int i in area)
            {
                int x = i % _w;
                if (near[i] != 0)
                    close++;
                if (_darker[i])
                    darker++;
                void Look(int j)
                {
                    if (keep[j])
                        return;
                    border++;
                    if (is_[j] is Back or Shadow)
                        open++;
                }
                if (x > 0) Look(i - 1);
                if (x < _w - 1) Look(i + 1);
                if (i >= _w) Look(i - _w);
                if (i < _n - _w) Look(i + _w);
            }
            areas.Add((area, open / (float)Math.Max(1, border), close / (float)area.Count, area.Sum(i => (long)_cost[i]) / (float)area.Count / PerUnit, darker < area.Count * 0.2f));
        }
        int all = product + areas.Sum(a => a.Area.Count);
        float clear = Math.Max(3, 4 * Sigma);
        bool Sure((List<int> Area, float Open, float Close, float Cost, bool Lighter) a) => a.Open < 0.1f || (a.Lighter && a.Cost > clear && a.Close < 0.85f)
            || (a.Open < 0.45f && (a.Cost > clear || a.Area.Count > all * (a.Close > 0.85f ? 0.02 : 0.005)));
        int sure = areas.Where(Sure).Sum(a => a.Area.Count);
        bool light = sure > all * 0.05; // then smaller light parts are to be expected as well
        bool shadow = false;
        foreach (var a in areas)
        {
            if (Sure(a) || (light && a.Open < 0.45f && a.Area.Count > all * 0.001))
                continue;
            foreach (int i in a.Area)
                keep[i] = false;
            shadow |= a.Open >= 0.45f && !a.Lighter && a.Area.Count > all * 0.005;
        }
        // What isn't kept lies too far from the background for the noise rule below, so it's marked here.
        foreach (var a in areas)
            foreach (int i in a.Area)
                if (!keep[i])
                    is_[i] = Back;
        if (shadow)
        {
            foreach (var a in areas)
                if (a.Open >= 0.45f && !a.Lighter && !keep[a.Area[0]] && a.Area.Count > all * 0.005)
                    foreach (int i in a.Area)
                        is_[i] = Shadow;
            TakeCore(is_, (int)(PerUnit * 1.25f), all);
            Behind(is_, lo, all);
        }
    }

    // ---- The rim ---------------------------------------------------------------------------

    /// <summary>
    /// Along the outline the photo has mixed product and background. How much of each is worked out from the two colors
    /// beside it, and the background's share is taken out of the color.
    /// </summary>
    private int[] Edge(bool[] product)
    {
        const int reach = 2, search = 4;
        var rim = new bool[_n];
        for (int y = 0; y < _h; y++)
            for (int x = 0; x < _w; x++)
            {
                int i = y * _w + x;
                bool v = product[i];
                if ((x < _w - 1 && product[i + 1] != v) || (y < _h - 1 && product[i + _w] != v))
                    for (int yy = Math.Max(0, y - reach + 1); yy <= Math.Min(_h - 1, y + reach); yy++)
                        for (int xx = Math.Max(0, x - reach + 1); xx <= Math.Min(_w - 1, x + reach); xx++)
                            rim[yy * _w + xx] = true;
            }
        var to = new int[_n];
        Parallel.For(0, _h, y =>
        {
            for (int x = 0; x < _w; x++)
            {
                int i = y * _w + x;
                if (!rim[i])
                {
                    to[i] = product[i] ? _px[i] | unchecked((int)0xFF000000) : 0;
                    continue;
                }
                int y0 = Math.Max(0, y - search), y1 = Math.Min(_h - 1, y + search), x0 = Math.Max(0, x - search), x1 = Math.Min(_w - 1, x + search);
                float br = 0, bg = 0, bb = 0, bw = 0, fr = 0, fg = 0, fb = 0, fw = 0, sum = 0, all = 0;
                for (int yy = y0; yy <= y1; yy++)
                    for (int xx = x0; xx <= x1; xx++)
                    {
                        int j = yy * _w + xx, p = _px[j], far = (xx - x) * (xx - x) + (yy - y) * (yy - y);
                        float w = 1f / (1 + far);
                        if (far <= 8)
                        {
                            all += w;
                            if (product[j])
                                sum += w;
                        }
                        if (rim[j])
                            continue;
                        if (product[j])
                        {
                            w *= w;
                            fr += w * ((p >> 16) & 255); fg += w * ((p >> 8) & 255); fb += w * (p & 255); fw += w;
                        }
                        else
                        {
                            br += w * ((p >> 16) & 255); bg += w * ((p >> 8) & 255); bb += w * (p & 255); bw += w;
                        }
                    }
                if (bw == 0) // a hole that's narrower than the rim
                    for (int yy = y0; yy <= y1; yy++)
                        for (int xx = x0; xx <= x1; xx++)
                            if (!product[yy * _w + xx])
                            {
                                int p = _px[yy * _w + xx];
                                br += (p >> 16) & 255; bg += (p >> 8) & 255; bb += p & 255; bw++;
                            }
                if (bw == 0)
                {
                    to[i] = _px[i] | unchecked((int)0xFF000000);
                    continue;
                }
                br /= bw; bg /= bw; bb /= bw;
                if (fw == 0) // a part that's thinner than the rim: what's least like the background is the product
                {
                    float most = -1;
                    for (int yy = Math.Max(0, y - 2); yy <= Math.Min(_h - 1, y + 2); yy++)
                        for (int xx = Math.Max(0, x - 2); xx <= Math.Min(_w - 1, x + 2); xx++)
                        {
                            int j = yy * _w + xx, p = _px[j];
                            if (!product[j])
                                continue;
                            float r1 = ((p >> 16) & 255) - br, g1 = ((p >> 8) & 255) - bg, b1 = (p & 255) - bb, d1 = r1 * r1 + g1 * g1 + b1 * b1;
                            if (d1 > most)
                                (most, fr, fg, fb, fw) = (d1, (p >> 16) & 255, (p >> 8) & 255, p & 255, 1);
                        }
                    if (fw == 0)
                        continue;
                }
                fr /= fw; fg /= fw; fb /= fw;
                int own = _px[i];
                float r = (own >> 16) & 255, g = (own >> 8) & 255, b = own & 255, vr = fr - br, vg = fg - bg, vb = fb - bb, len = vr * vr + vg * vg + vb * vb;
                float alpha = len < 24 * 24 * 3 ? Math.Clamp((sum / all - 0.5f) * 2 + 0.5f, 0, 1) // hardly any difference to measure: only smooth the steps
                    : Math.Clamp(((r - br) * vr + (g - bg) * vg + (b - bb) * vb) / len, 0, 1);
                if (alpha < 0.03f)
                    continue;
                if (alpha > 0.97f)
                    alpha = 1;
                if (alpha is > 0.25f and < 1)
                    (r, g, b) = ((r - (1 - alpha) * br) / alpha, (g - (1 - alpha) * bg) / alpha, (b - (1 - alpha) * bb) / alpha);
                else if (alpha <= 0.25f)
                    (r, g, b) = (fr, fg, fb);
                to[i] = (int)(alpha * 255 + 0.5f) << 24 | Whole(r) << 16 | Whole(g) << 8 | Whole(b);
            }
        });
        return to;
    }

    private static int Whole(float v) => v <= 0 ? 0 : v >= 255 ? 255 : (int)(v + 0.5f);

    // ---- One thing, not a heap of them --------------------------------------------------------

    /// <summary>
    /// Drops badges, texts and specks beside the product. What's only a hair's breadth away belongs to it, two memory sticks both stay, and so
    /// does what lies close to the product within its own box: a card's gold contacts, where the board between them is as dark as the background.
    /// </summary>
    private Rectangle KeepParts(int[] picture)
    {
        int gap = Math.Max(1, Math.Max(_w, _h) / 400);
        var of = new int[_n];
        var sizes = new List<int> { 0 };
        var work = new Stack<int>();
        for (int s = 0; s < _n; s++)
        {
            if (of[s] != 0 || (picture[s] >>> 24) < 24)
                continue;
            int id = sizes.Count, size = 0;
            of[s] = id;
            work.Push(s);
            while (work.Count > 0)
            {
                int i = work.Pop(), x = i % _w, y = i / _w;
                size++;
                bool inside = x > 0 && y > 0 && x < _w - 1 && y < _h - 1 && of[i - 1] == id && of[i + 1] == id && of[i - _w] == id && of[i + _w] == id;
                int reach = inside ? 1 : gap;
                for (int yy = Math.Max(0, y - reach); yy <= Math.Min(_h - 1, y + reach); yy++)
                    for (int xx = Math.Max(0, x - reach); xx <= Math.Min(_w - 1, x + reach); xx++)
                    {
                        int j = yy * _w + xx;
                        if (of[j] == 0 && (picture[j] >>> 24) >= 24)
                        {
                            of[j] = id;
                            work.Push(j);
                        }
                    }
            }
            sizes.Add(size);
        }
        int most = sizes.Max();
        double limit = most * 0.25;
        if (sizes.Any(z => z > most * 0.001 && z < limit))
            KeepNear(of, sizes, most, limit);
        int left = _w, top = _h, right = 0, bottom = 0;
        for (int i = 0; i < _n; i++)
        {
            if (picture[i] == 0)
                continue;
            if (of[i] == 0 ? !Beside(i) : sizes[of[i]] < limit)
            {
                picture[i] = 0;
                continue;
            }
            (left, top, right, bottom) = (Math.Min(left, i % _w), Math.Min(top, i / _w), Math.Max(right, i % _w), Math.Max(bottom, i / _w));
        }
        bool Beside(int i)
        {
            int x = i % _w, y = i / _w;
            for (int yy = Math.Max(0, y - 1); yy <= Math.Min(_h - 1, y + 1); yy++)
                for (int xx = Math.Max(0, x - 1); xx <= Math.Min(_w - 1, x + 1); xx++)
                    if (of[yy * _w + xx] is var id && id != 0 && sizes[id] >= limit)
                        return true;
            return false;
        }
        return right < left ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }

    /// <summary>Things that were left out though they're right beside the product.</summary>
    private int _leftOut;

    private void KeepNear(int[] of, List<int> sizes, int most, double limit)
    {
        int left = _w, top = _h, right = 0, bottom = 0;
        var ring = new Queue<int>();
        var far = new short[_n];
        for (int i = 0; i < _n; i++)
            if (of[i] is var id && id != 0 && sizes[id] >= limit)
            {
                (left, top, right, bottom) = (Math.Min(left, i % _w), Math.Min(top, i / _w), Math.Max(right, i % _w), Math.Max(bottom, i / _w));
                far[i] = 1;
                ring.Enqueue(i);
            }
        int longest = Math.Max(right - left, bottom - top) + 1, reach = Math.Max(3, longest / 25), more = Math.Max(1, longest / 100);
        while (ring.Count > 0)
        {
            int i = ring.Dequeue(), x = i % _w;
            if (far[i] > reach)
                continue;
            void Go(int j)
            {
                if (far[j] == 0)
                {
                    far[j] = (short)(far[i] + 1);
                    ring.Enqueue(j);
                }
            }
            if (x > 0) Go(i - 1);
            if (x < _w - 1) Go(i + 1);
            if (i >= _w) Go(i - _w);
            if (i < _n - _w) Go(i + _w);
        }
        var (inside, close) = (new int[sizes.Count], new bool[sizes.Count]);
        for (int i = 0; i < _n; i++)
            if (of[i] is var id && id != 0)
            {
                if (i % _w >= left - more && i % _w <= right + more && i / _w >= top - more && i / _w <= bottom + more)
                    inside[id]++;
                close[id] |= far[i] != 0;
            }
        for (int id = 1; id < sizes.Count; id++)
        {
            if (sizes[id] <= most * 0.001 || sizes[id] >= limit || !close[id])
                continue;
            if (inside[id] > sizes[id] * 0.9)
                sizes[id] = most; // counts as one of the big ones
            else if (sizes[id] > most * 0.005)
                _leftOut++;
        }
    }

    // ---- Does it look right? -----------------------------------------------------------------

    /// <summary>What makes it doubt its own work.</summary>
    private void Check(bool[] product, int hi, List<string> doubts)
    {
        int outline = 0, unclear = 0;
        for (int i = _w; i < _n - _w; i++)
        {
            if (!product[i] || i % _w == 0 || i % _w == _w - 1 || (product[i - 1] && product[i + 1] && product[i - _w] && product[i + _w]))
                continue;
            outline++;
            // Is there anything clearly different from the background within two pixels?
            bool clear = false;
            foreach (int j in Near(i))
                if (_level[j] > hi)
                {
                    clear = true;
                    break;
                }
            if (!clear)
                unclear++;
        }
        int size = product.Count(p => p);
        if (size < _n * 0.03)
            doubts.Add("almost nothing left");
        if (size > _n * 0.97)
            doubts.Add("almost nothing taken");
        if (_leftOut > 0)
            doubts.Add("something right beside it was left out");
        if (unclear > outline * 0.01f)
            doubts.Add("part of the outline is hard to see");

        int sides = 0;
        if (Enumerable.Range(0, _w).Count(x => product[x]) > _w * 0.1) sides++;
        if (Enumerable.Range(0, _w).Count(x => product[_n - _w + x]) > _w * 0.1) sides++;
        if (Enumerable.Range(0, _h).Count(y => product[y * _w]) > _h * 0.1) sides++;
        if (Enumerable.Range(0, _h).Count(y => product[y * _w + _w - 1]) > _h * 0.1) sides++;
        if (sides >= 3)
            doubts.Add($"touches {sides} sides");
    }

    // ---- Pictures that are transparent already --------------------------------------------------

    private Result Tidy(List<string> doubts)
    {
        var to = (int[])_px.Clone();
        // How far each see-through pixel is from the solid product
        const int reach = 4;
        var far = new byte[_n];
        Array.Fill(far, (byte)255);
        var ring = new Queue<int>();
        for (int i = 0; i < _n; i++)
            if ((_px[i] >>> 24) >= 235)
            {
                far[i] = 0;
                ring.Enqueue(i);
            }
        while (ring.Count > 0)
        {
            int i = ring.Dequeue(), x = i % _w;
            if (far[i] >= reach)
                continue;
            void Go(int j)
            {
                if (far[j] == 255)
                {
                    far[j] = (byte)(far[i] + 1);
                    ring.Enqueue(j);
                }
            }
            if (x > 0) Go(i - 1);
            if (x < _w - 1) Go(i + 1);
            if (i >= _w) Go(i - _w);
            if (i < _n - _w) Go(i + _w);
        }

        int rim = 0;
        double lighter = 0;
        var own = new int[_n]; // for the rim: the nearest solid color
        for (int i = 0; i < _n; i++)
        {
            int a = _px[i] >>> 24;
            if (a is 0 or >= 235)
                continue;
            if (far[i] > 3)
            {
                Lab(_px[i], out _, out float aa, out float bb);
                if (a < 40 || MathF.Abs(aa) + MathF.Abs(bb) < 6)
                    to[i] = 0; // a soft shadow
                continue;
            }
            int x = i % _w, y = i / _w, best = int.MaxValue;
            for (int yy = Math.Max(0, y - 5); yy <= Math.Min(_h - 1, y + 5); yy++)
                for (int xx = Math.Max(0, x - 5); xx <= Math.Min(_w - 1, x + 5); xx++)
                    if ((_px[yy * _w + xx] >>> 24) >= 250 && (xx - x) * (xx - x) + (yy - y) * (yy - y) is var d && d < best)
                        (best, own[i]) = (d, _px[yy * _w + xx]);
            if (best == int.MaxValue)
                continue;
            Lab(_px[i], out float l1, out _, out _);
            Lab(own[i], out float l2, out _, out _);
            lighter += l1 - l2;
            rim++;
        }
        if (rim > 0 && Math.Abs(lighter / rim) > 10) // the old background is still in it
            for (int i = 0; i < _n; i++)
                if (own[i] != 0 && to[i] != 0)
                    to[i] = (to[i] & unchecked((int)0xFF000000)) | (own[i] & 0xFFFFFF);
        var where = KeepParts(to);
        if (where.Width * (long)where.Height < _n * 0.03)
            doubts.Add("almost nothing left");
        return new Result(new Pixels(_w, _h, to), where, doubts);
    }
}
