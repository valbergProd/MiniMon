using System.Numerics;

namespace MiniMon;

/// <summary>What a model's surface looks like: a picture, in several sizes, each half of the one before. The one that's about as fine as the screen is used, so it doesn't shimmer when it turns.</summary>
internal sealed class Skin
{
    public Pixels[] Sizes { get; }

    public Skin(Pixels picture)
    {
        var sizes = new List<Pixels> { picture };
        while (sizes[^1] is { Width: > 12, Height: > 12 } last)
            sizes.Add(Half(last));
        Sizes = sizes.ToArray();
    }

    private static Pixels Half(Pixels p)
    {
        int w = p.Width / 2, h = p.Height / 2;
        var to = new int[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int a = 0, r = 0, g = 0, b = 0;
                for (int i = 0; i < 4; i++)
                {
                    int v = p.Data[(2 * y + i / 2) * p.Width + 2 * x + i % 2], its = v >>> 24;
                    a += its;
                    r += (v >> 16 & 255) * its;
                    g += (v >> 8 & 255) * its;
                    b += (v & 255) * its;
                }
                to[y * w + x] = a == 0 ? 0 : a / 4 << 24 | r / a << 16 | g / a << 8 | b / a;
            }
        }
        return new Pixels(w, h, to);
    }
}

/// <summary>A corner of a triangle.</summary>
/// <param name="Normal">Which way the surface faces there.</param>
/// <param name="U">Where it is in the skin, from 0 to 1 from the left; <paramref name="V"/> from above.</param>
internal readonly record struct Corner(Vector3 At, Vector3 Normal, float U = 0, float V = 0);

/// <summary>A triangle of a model.</summary>
/// <param name="Normal">Which way it faces: from behind, it isn't seen.</param>
/// <param name="Color">If it has no <paramref name="Skin"/>.</param>
/// <param name="Gloss">How much it shines where it reflects the light, 0 to 1.</param>
/// <param name="Wheel">Which wheel (a fan) it turns with; -1 for none.</param>
internal readonly record struct Facet(Corner A, Corner B, Corner C, Vector3 Normal, int Color, Skin? Skin, float Gloss, int Wheel);

/// <summary>Something in 3D, around its own middle: x to the right, y up, z towards the viewer. It's as large as whoever made it likes: it's sized when it's drawn.</summary>
internal sealed class Model3D
{
    public Facet[] Facets { get; }

    /// <summary>The middles of its wheels, which turn about an axis towards the viewer.</summary>
    public Vector3[] Wheels { get; }

    /// <summary>From its middle to what's furthest away.</summary>
    public float Radius { get; }

    private readonly Vector3[] _hull; // the corners that stick out the furthest, in many directions

    public Model3D(IReadOnlyList<Facet> facets, IReadOnlyList<Vector3> wheels)
    {
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var f in facets)
        {
            foreach (var c in new[] { f.A.At, f.B.At, f.C.At })
                (low, high) = (Vector3.Min(low, c), Vector3.Max(high, c));
        }
        var middle = (low + high) / 2;
        Corner Moved(Corner c) => c with { At = c.At - middle };
        Facets = facets.Select(f => f with { A = Moved(f.A), B = Moved(f.B), C = Moved(f.C) }).ToArray();
        Wheels = wheels.Select(w => w - middle).ToArray();
        var all = Facets.SelectMany(f => new[] { f.A.At, f.B.At, f.C.At }).Distinct().ToArray();
        Radius = all.Length == 0 ? 1 : all.Max(c => c.Length());
        // Evenly spread over a ball.
        const int directions = 160;
        _hull = Enumerable.Range(0, directions).Select(i =>
        {
            float y = 1 - 2 * (i + 0.5f) / directions, around = i * 2.399963f, r = MathF.Sqrt(1 - y * y);
            var direction = new Vector3(r * MathF.Cos(around), y, r * MathF.Sin(around));
            return all.Length == 0 ? Vector3.Zero : all.MaxBy(c => Vector3.Dot(c, direction));
        }).Distinct().ToArray();
    }

    /// <summary>How far away it's seen from, in its radii: near enough for what's behind to be smaller.</summary>
    public const float Distance = 4.6f;

    private readonly Dictionary<(int Tilt, int Roll), SizeF> _rooms = [];

    /// <summary>The room it needs to spin all the way around its upright axis when that leans like this, in its own measure.</summary>
    public SizeF RoomToSpin(int tilt, int roll)
    {
        if (_rooms.TryGetValue((tilt, roll), out var known))
            return known;
        float x = 0, y = 0, away = Distance * Radius;
        for (int turn = 0; turn < 360; turn += 6)
        {
            var pose = ModelSpin.Pose(turn, tilt, roll);
            foreach (var c in _hull)
            {
                var at = Vector3.Transform(c, pose);
                float nearer = away / (away - at.Z);
                (x, y) = (Math.Max(x, Math.Abs(at.X) * nearer), Math.Max(y, Math.Abs(at.Y) * nearer));
            }
        }
        if (_rooms.Count > 500)
            _rooms.Clear();
        return _rooms[(tilt, roll)] = new SizeF(2 * x, 2 * y);
    }

    /// <summary>The room it needs whichever way it's turned.</summary>
    public SizeF RoomToTumble => new SizeF(2 * Radius, 2 * Radius) * (Distance / MathF.Sqrt(Distance * Distance - 1));

    /// <summary>How large it's drawn in an area, in pixels to its own measure: it never sticks out, however it turns.</summary>
    public float ZoomIn(Size area, PictureLook look)
    {
        var room = look.Random ? RoomToTumble : RoomToSpin(look.Tilt, look.Roll);
        return Math.Min(area.Width / room.Width, area.Height / room.Height);
    }

    /// <summary>The proportions of the area it's given. They don't change with how it's turned, or the window would each time.</summary>
    public Size Proportions(bool tumbles)
    {
        var room = tumbles ? RoomToTumble : RoomToSpin(18, 0);
        float larger = 1000 / Math.Max(room.Width, room.Height);
        return new Size(Math.Max(1, (int)(room.Width * larger)), Math.Max(1, (int)(room.Height * larger)));
    }

    private Tint.Tones? _tones;

    /// <summary>How light and dark it is, seen from the front, for its color: it's always the same one, or that would flicker while it turns.</summary>
    public Tint.Tones Tones => _tones ??= Tint.Tones.Of(ModelCanvas.Still(this, new Size(220, 220)));
}
