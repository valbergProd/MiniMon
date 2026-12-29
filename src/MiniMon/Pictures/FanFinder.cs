namespace MiniMon;

/// <summary>A fan in a picture: where its middle is and how far out its blades go, in the picture's own pixels.</summary>
internal readonly record struct FanAt(float X, float Y, float Radius);

/// <summary>
/// Finds the fans in a photo of a graphics card, so that they can turn on the live motherboard. Around the middle of a fan that's seen
/// from the front, the same thing comes again and again: a blade, as many times as it has blades. Nothing else on a card is like that. So
/// for each point, the photo is read along circles around it, and how much of what changes along those comes as many times as blades
/// would is how much of a fan it is. A card that's seen from the side, or from behind, has none: it stands still.
/// </summary>
internal static class FanFinder
{
    /// <summary>The photo is looked at this small: that's enough to see blades in, and it's quick. Where there seems to be a fan, it's looked at closer.</summary>
    private const int Side = 240, Closer = 720;

    /// <summary>How many blades a fan may have. What comes fewer times around than <see cref="Other"/> is the light, which falls on one side of anything.</summary>
    private const int Fewest = 7, Most = 15, Other = 4;

    /// <summary>How much of what changes around a point has to come as often as blades do: for a place to look closer at, and for a fan.</summary>
    private const double Maybe = 0.3, Enough = 0.35;

    public static IReadOnlyList<FanAt> Find(Pixels photo)
    {
        if (photo.Width < 48 || photo.Height < 48)
            return [];
        static (Gray Seen, double Scale) Sized(Pixels photo, int side)
        {
            double scale = Math.Min(1, side / (double)Math.Max(photo.Width, photo.Height));
            return (new Gray(scale < 1 ? photo.Sized(Math.Max(1, (int)Math.Round(photo.Width * scale)), Math.Max(1, (int)Math.Round(photo.Height * scale))) : photo), scale);
        }
        var (seen, small) = Sized(photo, Side);
        int low = Math.Min(seen.Width, seen.Height);

        // Everywhere, roughly: along a few circles of sizes that are inside the blades of a small fan or a large one.
        float[] rings = new[] { 0.10f, 0.14f, 0.18f, 0.22f, 0.27f }.Select(r => r * low).ToArray();
        const int step = 3;
        var places = new List<(int X, int Y, double Fan)>();
        for (int y = step; y < seen.Height; y += step)
            for (int x = step; x < seen.Width; x += step)
                if (seen.Fan(x, y, rings, 72).Share is var share && share >= Maybe)
                    places.Add((x, y, share));
        if (places.Count == 0)
            return [];

        // The best of them, none near another, each looked at closely, and larger: where its middle is exactly, and how far its blades go.
        var (close, large) = Sized(photo, Closer);
        float larger = (float)(large / small);
        var fans = new List<(FanAt Fan, double Sure)>();
        var looked = new List<Point>();
        foreach (var (x, y, _) in places.OrderByDescending(c => c.Fan))
        {
            if (fans.Count == 6 || looked.Count == 16)
                break;
            if (fans.Any(f => Far(f.Fan, (x + 0.5f) * larger, (y + 0.5f) * larger) < Math.Max(f.Fan.Radius * 1.5f, low * larger * 0.2f)) || looked.Any(l => Math.Abs(l.X - x) + Math.Abs(l.Y - y) < low * 0.12f))
                continue;
            looked.Add(new(x, y));
            var best = (X: (float)x, Y: (float)y, Share: 0.0);
            for (int dy = -step; dy <= step; dy++)
                for (int dx = -step; dx <= step; dx++)
                    if (seen.Fan(x + dx, y + dy, rings, 120).Share is var share && share > best.Share)
                        best = (x + dx, y + dy, share);
            if (seen.Reach(best.X, best.Y, low) is not var (about, _, _))
                continue;
            // The same in the larger one, around where that is there.
            float[] inside = new[] { 0.45f, 0.6f, 0.75f, 0.9f }.Select(r => r * about * larger).ToArray();
            var (middleX, middleY, most) = ((best.X + 0.5f) * larger - 0.5f, (best.Y + 0.5f) * larger - 0.5f, (int)MathF.Ceiling(larger));
            best = (middleX, middleY, 0);
            for (int dy = -most; dy <= most; dy++)
                for (int dx = -most; dx <= most; dx++)
                    if (close.Fan(middleX + dx, middleY + dy, inside, 144).Share is var share && share > best.Share)
                        best = (middleX + dx, middleY + dy, share);
            if (close.Reach(best.X, best.Y, Math.Min(close.Width, close.Height)) is var (radius, _, sure) && sure >= Enough && radius >= Math.Min(close.Width, close.Height) * 0.12f)
                fans.Add((new FanAt(best.X + 0.5f, best.Y + 0.5f, radius), sure));
        }
        if (fans.Count == 0)
            return [];

        // A card's fans are about the same size: what isn't like the best of them is something else that looks like one.
        var first = fans.MaxBy(f => f.Sure).Fan;
        float back = (float)(1 / large);
        return fans.Select(f => f.Fan).Where(f => Math.Abs(f.Radius - first.Radius) <= first.Radius * 0.25f)
            .OrderBy(f => f.X).ThenBy(f => f.Y).Select(f => new FanAt(f.X * back, f.Y * back, f.Radius * back)).ToList();
    }

    private static float Far(FanAt fan, float x, float y) => MathF.Sqrt((fan.X - x) * (fan.X - x) + (fan.Y - y) * (fan.Y - y));

    /// <summary>How light each pixel of a photo is. What can't be seen is as dark as a card mostly is, so its outline isn't the strongest thing there.</summary>
    private sealed class Gray
    {
        public readonly int Width, Height;
        private readonly float[] _light;

        public Gray(Pixels p)
        {
            (Width, Height, _light) = (p.Width, p.Height, new float[p.Width * p.Height]);
            for (int i = 0; i < _light.Length; i++)
            {
                int v = p.Data[i], a = v >>> 24;
                _light[i] = ((299 * (v >> 16 & 255) + 587 * (v >> 8 & 255) + 114 * (v & 255)) / 1000f * a + 40f * (255 - a)) / 255;
            }
        }

        /// <summary>Along a circle, between the pixels. Null if some of it is outside the photo.</summary>
        private float[]? Along(float x, float y, float radius, int points, float[] to)
        {
            if (x - radius < 0 || y - radius < 0 || x + radius >= Width - 1 || y + radius >= Height - 1)
                return null;
            var (cosine, sine) = Around(points);
            for (int i = 0; i < points; i++)
            {
                float px = x + radius * cosine[i], py = y + radius * sine[i];
                int left = (int)px, top = (int)py, at = top * Width + left;
                float right = px - left, down = py - top;
                to[i] = (_light[at] * (1 - right) + _light[at + 1] * right) * (1 - down) + (_light[at + Width] * (1 - right) + _light[at + Width + 1] * right) * down;
            }
            return to;
        }

        /// <summary>
        /// Of all that changes along a circle, how much comes each number of times around it: a share for each, from 0 to 1. Nothing at all
        /// if hardly anything changes, as on a plain surface.
        /// </summary>
        private static bool Times(float[] along, int points, double[] to)
        {
            double mean = 0, changes = 0;
            for (int i = 0; i < points; i++)
                mean += along[i];
            mean /= points;
            for (int i = 0; i < points; i++)
                changes += (along[i] - mean) * (along[i] - mean);
            Array.Clear(to);
            var (cosine, sine) = Around(points);
            double Of(int times)
            {
                double with = 0, across = 0;
                for (int i = 0, at = 0; i < points; i++, at = (at + times) % points)
                {
                    with += (along[i] - mean) * cosine[at];
                    across += (along[i] - mean) * sine[at];
                }
                return 2 * (with * with + across * across) / points;
            }
            // The light isn't counted.
            for (int times = 1; times < Other && changes >= points * 9; times++)
                changes -= Of(times);
            if (changes < points * 9) // less than three steps of gray
                return false;
            for (int times = Other; times <= Most + 1; times++)
                to[times] = Of(times) / changes;
            return true;
        }

        /// <summary>
        /// The share that a number of blades has, with one more and one less: a middle that's a pixel off shifts some of it there. What comes
        /// fewer times than that is taken off. An edge or a corner that a circle goes across has most of what it has in the fewest, and less
        /// and less in more: only blades have more in their own number than below it.
        /// </summary>
        private static double Blades(double[] times, int blades, double beside)
        {
            double share = times[blades - 1] * beside + times[blades] + times[blades + 1] * beside;
            for (int fewer = Other; fewer < blades - 1; fewer++)
                share -= times[fewer];
            return Math.Max(0, share);
        }

        // Once around in so many steps: worked out once for each number of them.
        private static readonly Dictionary<int, (float[] Cosine, float[] Sine)> Circles = [];

        private static (float[] Cosine, float[] Sine) Around(int points)
        {
            lock (Circles)
                return Circles.TryGetValue(points, out var ready) ? ready : Circles[points] =
                    (Enumerable.Range(0, points).Select(i => MathF.Cos(i * 2 * MathF.PI / points)).ToArray(), Enumerable.Range(0, points).Select(i => MathF.Sin(i * 2 * MathF.PI / points)).ToArray());
        }

        /// <summary>How much of a fan there is around a point: the largest share that one number of blades has, on three circles next to each other.</summary>
        public (double Share, int Blades) Fan(float x, float y, float[] rings, int points)
        {
            var (along, times) = (new float[points], new double[Most + 2]);
            var shares = new double[rings.Length, Most + 1];
            var plain = new bool[rings.Length];
            for (int ring = 0; ring < rings.Length; ring++)
            {
                if (Along(x, y, rings[ring], points, along) is null || !Times(along, points, times))
                {
                    plain[ring] = true;
                    continue;
                }
                for (int blades = Fewest; blades <= Most; blades++)
                    shares[ring, blades] = Blades(times, blades, 1);
            }
            var best = (Share: 0.0, Blades: 0);
            for (int blades = Fewest; blades <= Most; blades++)
                for (int ring = 0; ring + 2 < rings.Length; ring++)
                    if (!plain[ring] && !plain[ring + 1] && !plain[ring + 2] && (shares[ring, blades] + shares[ring + 1, blades] + shares[ring + 2, blades]) / 3 is var share && share > best.Share)
                        best = (share, blades);
            return best;
        }

        /// <summary>
        /// How far out the blades go from a fan's middle, how many there are, and how sure that is. They're where the same number of things
        /// comes around, circle after circle: beyond their tips there's the ring they turn in, or the card's cover, and that's something else.
        /// </summary>
        public (float Radius, int Blades, double Sure)? Reach(float x, float y, int low)
        {
            const int points = 144;
            int from = Math.Max(3, low / 20), to = (int)(low * 0.6f);
            var (along, times) = (new float[points], new double[Most + 2]);
            var shares = new double[to + 1, Most + 1];
            for (int r = from; r <= to; r++)
            {
                if (Along(x, y, r, points, along) is null)
                {
                    to = r - 1;
                    break;
                }
                if (Times(along, points, times))
                    for (int blades = Fewest; blades <= Most; blades++)
                        shares[r, blades] = Blades(times, blades, 0.5);
            }
            if (to - from < 6)
                return null;
            // The number that the most circles agree on.
            int most = Enumerable.Range(Fewest, Most - Fewest + 1).MaxBy(b => Enumerable.Range(from, to - from + 1).Sum(r => shares[r, b]));
            var its = Enumerable.Range(0, to + 1).Select(r => shares[r, most]).ToArray();
            int strongest = Enumerable.Range(from, to - from + 1).MaxBy(r => its[r]);
            // Outwards from where it's clearest, until it's gone for more than a circle or two.
            int tip = strongest;
            for (int r = strongest + 1, gone = 0; r <= to && gone < 3; r++)
            {
                if (its[r] >= 0.3)
                    (tip, gone) = (r, 0);
                else
                    gone++;
            }
            int hub = strongest;
            for (int r = strongest - 1, gone = 0; r >= from && gone < 3; r--)
            {
                if (its[r] >= 0.3)
                    (hub, gone) = (r, 0);
                else
                    gone++;
            }
            if (tip - hub < Math.Max(4, tip / 4))
                return null; // blades are longer than that
            // Around their tips there's a gap to the ring they turn in, which looks the same all the way around: half of that turns with them,
            // so no blade is cut off where its tip is a little further out than the others.
            int gap = tip;
            while (gap < to && gap < tip * 1.2f && Along(x, y, gap + 1, points, along) is not null && !Times(along, points, times))
                gap++;
            return (tip + 1 + (gap - tip) / 2f, most, Enumerable.Range(hub, tip - hub + 1).Average(r => its[r]));
        }
    }
}
