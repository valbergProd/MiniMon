using System.Numerics;

namespace MiniMon;

/// <summary>
/// Makes the 3D models of the hardware, from what's known of it, as <see cref="Drawings"/> does: how many fans the card has, how many memory modules there
/// are, which socket the processor is for. They're put together from the drawings, given a thickness, and simple solids.
/// Or it makes one from a picture: that's as thick as the real thing, and has the picture on its front.
/// </summary>
internal static class ModelMaker
{
    private static int Gray(int light) => light << 16 | Math.Min(255, light + 1) << 8 | Math.Min(255, light + 4);

    private static readonly Color Green = Color.FromArgb(0x1E, 0x38, 0x31);

    public static Model3D Of(HardwarePart part) => part.Kind switch
    {
        PictureKind.GraphicsCard => Card(part),
        PictureKind.Memory => Memory(part),
        PictureKind.Laptop => Laptop(part),
        PictureKind.Drive => Drive(part),
        PictureKind.Motherboard => Motherboard(part),
        _ => Processor(part),
    };

    /// <summary>A picture that's as thick as what's on it.</summary>
    public static Model3D OfPicture(Pixels picture, HardwarePart? part)
    {
        picture = picture.Within(1000);
        double thick = part?.Kind switch
        {
            PictureKind.GraphicsCard => 0.13, PictureKind.Memory => 0.045, PictureKind.Processor => 0.06, PictureKind.Motherboard => 0.035, PictureKind.Laptop => 0.03,
            PictureKind.Drive => part.Family switch { DriveModels.Stick => 0.03, DriveModels.Box => 0.07, _ => 0.17 }, _ => 0.05,
        } * Math.Max(picture.Width, picture.Height);
        var b = new Builder(picture.Width, picture.Height);
        var middle = Average(picture);
        b.Relief(picture, new Skin(picture), new Skin(Drawings.Behind(picture, Look.Mix(middle, Color.FromArgb(0x50, 0x52, 0x58), 0.5), 0.06, gold: false)), (float)-thick / 2, (float)thick / 2, Look.Mix(middle, Color.Black, 0.25).ToArgb(), 0.35f);
        return b.Done();
    }

    private static Color Average(Pixels p)
    {
        long r = 0, g = 0, b = 0, count = 0;
        foreach (int v in p.Data)
        {
            if (v >>> 24 < 200)
                continue;
            (r, g, b, count) = (r + (v >> 16 & 255), g + (v >> 8 & 255), b + (v & 255), count + 1);
        }
        return count == 0 ? Color.Gray : Color.FromArgb((int)(r / count), (int)(g / count), (int)(b / count));
    }

    // ---- a graphics card -------------------------------------------------------------------

    private static Model3D Card(HardwarePart part)
    {
        int fans = part.Family switch { "1 fan" => 1, "2 fans" => 2, _ => 3 };
        var size = Drawings.SizeOf(part);
        float w = size.Width, right = w - 14, face = fans switch { 3 => 78, 2 => 62, _ => 48 }, back = -face;
        const float top = 34, bottom = 338, middle = (top + bottom) / 2, radius = 134, hole = 139;
        var b = new Builder(w, size.Height);
        PointF[] cover = [new(34, top), new(right - 46, top), new(right, top + 42), new(right, bottom - 34), new(right - 40, bottom), new(62, bottom), new(34, bottom - 26)];
        var front = Builder.Inset(cover, 10);
        float hem = back * 0.2f;

        // The cover: its sides, a slanted edge, and the front with a hole for each fan.
        b.Walls(cover, hem, face - 10, Gray(0x46), 0.5f);
        b.Slant(cover, face - 10, front, face, Gray(0x92), 0.9f);
        b.Face(cover, hem, Gray(0x20), backwards: true);
        for (int i = 0; i < fans; i++)
        {
            float span = right - 34, x = 34 + span * (i + 0.5f) / fans;
            var cell = Builder.Between(front, i == 0 ? 0 : 34 + span * i / fans, i == fans - 1 ? w : 34 + span * (i + 1) / fans);
            float inside = Math.Min(hole, Builder.RoomIn(cell, new PointF(x, middle)) - 1.5f);
            b.FaceWithHole(cell, new PointF(x, middle), inside, face, Gray(0x4E), 0.5f);
            b.Tube(x, middle, inside, inside, face - 50, face, Gray(0x2A), inwards: true);
            b.Ring(x, middle, inside - 7, inside, face - 2, Gray(0xA6), 0.9f);
            b.Tube(x, middle, inside - 7, inside - 7, face - 12, face - 2, Gray(0x40), inwards: true);
            b.Disc(x, middle, inside, face - 50, Gray(0x18), 0);
            Fan(b, x, middle, Math.Min(radius, inside - 10), face - 6, i * 0.31f);
            if (i > 0) // between two fans, a wedge above and one below
            {
                float between = 34 + span * i / fans;
                b.Prism([new(between - 52, top + 15), new(between + 52, top + 15), new(between + 18, top + 62), new(between - 18, top + 62)], face, face + 5, Gray(0xAE), Gray(0x70), 0.8f);
                b.Prism([new(between - 18, bottom - 62), new(between + 18, bottom - 62), new(between + 52, bottom - 15), new(between - 52, bottom - 15)], face, face + 5, Gray(0x8A), Gray(0x5C), 0.8f);
            }
        }

        // Behind it what cools, the board, and the plate on its back.
        var fins = new Skin(Drawings.Fins((int)(right - 58), 90));
        b.Box(46, top + 9, back + 8, right - 12, bottom - 9, hem, Gray(0x5A), 0.2f, sides: fins);
        PointF[] plate = [new(34, top - 6), new(right - 30, top - 6), new(right - 4, top + 18), new(right - 4, bottom - 8), new(34, bottom - 8)];
        var bounds = RectangleF.FromLTRB(34, top - 6, right - 4, bottom - 8);
        b.Prism(plate, back, back + 9, Gray(0x3C), Gray(0x6A), 0.5f, behind: new Skin(Drawings.CardBack((int)bounds.Width, (int)bounds.Height, part.Name, open: fans == 3)), area: bounds);
        var drawn = Drawings.Draw(part);
        float contacts = Math.Min(330, w * 0.42f);
        var strip = new RectangleF(150, bottom + 2, contacts, 28);
        var gold = new Skin(drawn.Part(Rectangle.Round(strip)));
        b.Box(60, bottom - 10, back + 12, right - 40, bottom + 3, back + 20, Green.ToArgb(), 0.2f);
        b.Prism([new(strip.Left, strip.Top), new(strip.Right, strip.Top), new(strip.Right, strip.Bottom), new(strip.Left, strip.Bottom)], back + 12, back + 20, Green.ToArgb(), Green.ToArgb(), 0.4f, front: gold, behind: gold, area: strip);
        b.Box(right - 210, top - 18, back + 14, right - 106, top + 8, back + 46, Gray(0x1A), 0.3f); // where the power goes in
        b.Box(right - 202, top - 19, back + 20, right - 114, top - 17, back + 40, Gray(0x60), 0);

        // The bracket it's screwed to the case with, and the sockets in that.
        b.Box(24, 6, back - 4, 30, 366, face - 14, Gray(0xC0), 0.9f);
        b.Box(24, 366, back + 12, 30, 394, face - 40, Gray(0xB0), 0.9f);
        b.Box(-4, 6, back - 4, 24, 12, face - 14, Gray(0xCC), 0.9f);
        for (int i = 0; i < 4; i++)
            b.Box(20, 62 + i * 68, back + 14, 24, 112 + i * 68, back + 34, Gray(0x16), 0.1f);
        for (int i = 0; i < 9; i++)
            b.Box(23, 60 + i * 30, back + 52, 24, 76 + i * 30, face - 28, Gray(0x26), 0);
        return b.Done();
    }

    private static void Fan(Builder b, float x, float y, float radius, float face, float turned)
    {
        const int blades = 11, parts = 6;
        float hub = radius * 0.33f, tip = radius * 0.97f, root = hub * 0.85f;
        int wheel = b.Wheel(x, y);
        for (int i = 0; i < blades; i++)
        {
            double start = turned + i * 2 * Math.PI / blades;
            // Each leans forward, more the further out, and its front edge is higher than the one behind it.
            (Vector3 Front, Vector3 Behind) At(int p)
            {
                double t = p / (double)parts, r = root + (tip - root) * t, front = start + 0.62 * Math.Pow(t, 1.5), behind = start + 0.40 + 0.62 * Math.Pow(t, 1.25) + 0.08 * t;
                Vector3 On(double angle, float z) => b.P((float)(x + r * Math.Cos(angle)), (float)(y + r * Math.Sin(angle)), z);
                return (On(front, face - 8), On(behind, face - 30 + 4 * (float)t));
            }
            for (int p = 0; p < parts; p++)
            {
                var (from, to) = (At(p), At(p + 1));
                b.Quad(from.Front, to.Front, to.Behind, from.Behind, Vector3.UnitZ, Gray(p == parts - 1 ? 0xA0 : 0x7C), 0.6f, wheel, own: true);
            }
        }
        b.Tube(x, y, hub, hub, face - 40, face - 8, Gray(0x46), wheel: wheel);
        b.Tube(x, y, hub, hub * 0.76f, face - 8, face - 2, Gray(0x8C), gloss: 0.8f, wheel: wheel);
        b.Disc(x, y, hub * 0.76f, face - 2, Gray(0x58), 0.6f, wheel);
        b.Ring(x, y, hub * 0.4f, hub * 0.52f, face - 1.5f, Gray(0xA8), 0.6f, wheel);
    }

    // ---- memory ----------------------------------------------------------------------------

    private static Model3D Memory(HardwarePart part)
    {
        var one = part with { Count = 1 };
        var drawn = Drawings.Draw(one);
        int modules = Math.Clamp(part.Count, 1, 4);
        bool brief = part.Family == HardwarePart.Short;
        var b = new Builder(drawn.Width, drawn.Height);
        var skin = new Skin(drawn);
        var other = new Skin(drawn.Mirrored(new Rectangle(drawn.Width / 2 - 150, 50, 300, 140))); // what's written on it can be read from behind, too
        const int edge = 202; // the cooler ends here, and the board goes on
        var (cooler, board) = (Only(drawn, new Rectangle(0, 0, drawn.Width, edge)), Only(drawn, new Rectangle(0, edge - 24, drawn.Width, drawn.Height - edge + 24)));
        var behind = brief ? new Skin(Drawings.Behind(drawn, Green, 0, gold: true)) : null;
        for (int i = 0; i < modules; i++)
        {
            float z = (i - (modules - 1) / 2f) * (brief ? 46 : 72);
            if (brief)
            {
                b.Relief(drawn, skin, behind!, z - 4, z + 4, Green.ToArgb(), 0.3f);
                b.Raise(new RectangleF(28, 34, 482, 118), z + 4, z + 14, Gray(0x34), skin, 0.3f);
                continue;
            }
            b.Relief(cooler, skin, other, z - 21, z + 21, Gray(0x5C), 0.8f, mirrored: true);
            b.Relief(board, skin, skin, z - 4, z + 4, Green.ToArgb(), 0.4f, mirrored: true);
        }
        return b.Done();
    }

    /// <summary>What's outside that part of it is gone.</summary>
    private static Pixels Only(Pixels p, Rectangle part)
    {
        var to = new int[p.Data.Length];
        for (int y = part.Top; y < Math.Min(part.Bottom, p.Height); y++)
            Array.Copy(p.Data, y * p.Width + part.Left, to, y * p.Width + part.Left, Math.Min(part.Width, p.Width - part.Left));
        return new Pixels(p.Width, p.Height, to);
    }

    // ---- processors ------------------------------------------------------------------------

    private static Model3D Processor(HardwarePart part)
    {
        var drawn = Drawings.Draw(part);
        float w = drawn.Width, h = drawn.Height;
        var b = new Builder(w, h);
        var skin = new Skin(drawn);
        int board = Color.FromArgb(0x2A, 0x60, 0x53).ToArgb();
        b.Relief(drawn, skin, new Skin(Drawings.ProcessorBack(part)), -16, 0, board, 0.3f);
        if (Drawings.Lid(part) is { } lid)
        {
            b.Relief(lid, skin, null, 0, 26, Gray(0xB4), 0.9f);
            float edge = part.Family is "AM4" or "AM3" ? 66 : part.Family == "AM5" ? 150 : 96;
            b.Raise(new RectangleF(edge, edge * 0.9f, w - 2 * edge, h - 1.8f * edge), 26, 36, Gray(0xC8), skin, 0.9f);
            return b.Done();
        }
        b.Raise(new RectangleF(w * 0.14f, h * 0.19f, w * 0.72f, h * 0.62f), 0, 8, Gray(0x30), skin, 0.2f);
        b.Raise(new RectangleF(w * 0.17f, h * 0.24f, w * 0.42f, h * 0.52f), 8, 22, Gray(0xA0), skin, 1);
        b.Raise(new RectangleF(w * 0.61f, h * 0.24f, w * 0.22f, h * 0.52f), 8, 22, Gray(0xA0), skin, 1);
        return b.Done();
    }

    // ---- drives ----------------------------------------------------------------------------

    private static Model3D Drive(HardwarePart part)
    {
        var drawn = Drawings.Draw(part);
        float w = drawn.Width, h = drawn.Height;
        var b = new Builder(w, h);
        var skin = new Skin(drawn);
        switch (part.Family)
        {
            case DriveModels.Stick:
                b.Relief(drawn, skin, new Skin(Drawings.Behind(drawn, Green, 0, gold: true)), -5, 5, Green.ToArgb(), 0.3f);
                b.Raise(new RectangleF(w - 258, 30, 158, h - 60), 5, 22, Gray(0x34), skin, 0.5f);
                b.Raise(new RectangleF(w - 782, 30, 482, h - 60), 5, 20, Gray(0x34), skin, 0.4f);
                b.Raise(new RectangleF(w - 800, 48, 516, h - 96), 20, 22, Gray(0xC0), skin, 0.3f);
                break;
            case DriveModels.Box:
                b.Relief(drawn, skin, new Skin(Drawings.Behind(drawn, Color.FromArgb(0x62, 0x64, 0x6A), 0, gold: false)), -30, 30, Gray(0x5C), 0.6f);
                b.Box(w * 0.2f, h * 0.24f, -32, w * 0.8f, h * 0.7f, -30, Gray(0x9C), 0.2f); // a label, and where the screws go
                foreach (var (x, y) in new[] { (0.07f, 0.16f), (0.93f, 0.16f), (0.07f, 0.84f), (0.93f, 0.84f) })
                    b.Disc(w * x, h * y, Math.Min(w, h) * 0.024f, -31, Gray(0x18), 0.1f, backwards: true);
                break;
            default:
                b.Relief(drawn, skin, new Skin(Drawings.Behind(drawn, Color.FromArgb(0x70, 0x72, 0x78), 0, gold: false)), -80, 80, Gray(0x86), 0.5f);
                b.Box(40, h * 0.42f, -88, w - 40, h - 46, -80, Green.ToArgb(), 0.3f); // its board
                b.Box(w * 0.4f, h * 0.55f, -96, w * 0.6f, h * 0.69f, -88, Gray(0x34), 0.4f);
                b.Box(w * 0.18f, h * 0.72f, -94, w * 0.33f, h * 0.8f, -88, Gray(0x34), 0.4f);
                b.Tube(w * 0.5f, h * 0.27f, w * 0.17f, w * 0.17f, -86, -80, Gray(0x9A), gloss: 0.6f);
                b.Disc(w * 0.5f, h * 0.27f, w * 0.17f, -86, Gray(0x9A), 0.6f, backwards: true);
                break;
        }
        return b.Done();
    }

    // ---- a motherboard ---------------------------------------------------------------------

    /// <summary>The drawing's, with everything that stands out of the board raised from it: the places are those in <see cref="Drawings"/>.</summary>
    private static Model3D Motherboard(HardwarePart part)
    {
        var drawn = Drawings.Draw(part);
        float w = drawn.Width, h = drawn.Height;
        bool small = part.Family == HardwareParts.MiniItx, micro = part.Family == HardwareParts.MicroAtx;
        var b = new Builder(w, h);
        var skin = new Skin(drawn);
        b.Relief(drawn, skin, new Skin(Drawings.Behind(drawn, Color.FromArgb(0x34, 0x36, 0x3C), 0.05, gold: true)), -5, 5, Gray(0x2C), 0.2f);
        void Raise(float x, float y, float width, float height, float high, int sides, float cut = 0) =>
            b.Prism(cut == 0 ? [new(x, y), new(x + width, y), new(x + width, y + height), new(x, y + height)]
                : [new(x + cut, y), new(x + width, y), new(x + width, y + height - cut), new(x + width - cut, y + height), new(x, y + height), new(x, y + cut)], 5, 5 + high, Gray(sides), Gray(sides), 0.5f, front: skin);
        float sx = small ? 236 : 262, sy = small ? 172 : 176, socket = small ? 212 : 216;
        Raise(14, 20, small ? 118 : 138, small ? 398 : 420, 78, 0x5C, 34);
        Raise(small ? 148 : 170, sy - 40, 62, socket + 84, 58, 0x78, 12);
        Raise(sx - 26, 26, socket + 58, 92, 58, 0x78, 14);
        Raise(sx - 12, sy - 12, socket + 24, socket + 24, 12, 0xA0);
        float mx = sx + socket + (small ? 52 : 50), tall = small ? 414 : 420;
        for (int i = 0; i < (small ? 2 : 4); i++)
            Raise(mx + i * (small ? 40 : 33), 25, small ? 26 : 22, tall + 9, 28, i % 2 == 0 ? 0x90 : 0x5C);
        Raise(w - 58, small ? 60 : 210, 42, 206, 38, 0x1C);
        float y = small ? 470 : 492;
        Raise(small ? 170 : 176, y, small ? 344 : 330, small ? 108 : 56, 22, 0x70, small ? 16 : 10);
        y += small ? 134 : 78;
        Raise(small ? 100 : 118, y, small ? 430 : 414, 34, 32, 0xA0);
        for (int i = 0; i < (small ? 0 : micro ? 1 : 3); i++)
        {
            float at = y + 56 + i * 104;
            if (!micro)
                Raise(176, at - 6, 330, 50, 20, 0x66, 10);
            Raise(118, at + (micro ? 66 : 58), i == 1 ? 140 : 414, 27, 32, 0x58);
        }
        float cx = w - (small ? 176 : 238), cy = small ? h - 220 : micro ? h - 246 : h - 372, side = small ? 118 : 166;
        Raise(cx, cy, side, side, 26, 0x7C, 28);
        for (int i = 0; i < (small ? 2 : 3); i++)
            Raise(w - 50, cy + 4 + i * 58, 44, 46, 30, 0x20);
        for (int i = 0; i < (small ? 5 : 7); i++)
            Raise(60 + i * (small ? 92 : 98), h - 38, 66, 24, 20, 0x18);
        for (int i = 0; i < (small ? 3 : 5); i++)
        {
            float at = h - (small ? 96 : 104) - i * 38;
            b.Tube(52, at, 14, 14, 5, 36, Gray(0x9C), gloss: 0.6f);
            b.Disc(52, at, 14, 36, Gray(0xC8), 0.6f);
        }
        if (!small)
        {
            b.Tube(w - 190, 508, 38, 38, 5, 16, Gray(0xA8), gloss: 0.8f);
            b.Disc(w - 190, 508, 38, 16, Gray(0xD0), 0.9f);
        }
        return b.Done();
    }

    // ---- a laptop --------------------------------------------------------------------------

    private static Model3D Laptop(HardwarePart part)
    {
        // Lying open: its lower half goes from the hinge towards the viewer, and its lid leans back.
        const float wide = 680, deep = 460, high = 440;
        var b = new Builder(wide, high);
        var drawn = Drawings.Draw(part);
        var screen = new Skin(drawn.Part(new Rectangle(112, 4, 676, 440)));
        var deck = new Skin(Drawings.Deck(900, 600));
        float left = -wide / 2, right = wide / 2, below = -high / 2;
        b.Block(new(left, below - 22, 0), new(right, below, deep), Gray(0x86), 0.6f, above: deck);
        const float lean = 0.30f; // of its height, to the back
        Vector3 up = Vector3.Normalize(new(0, 1, -lean)), outwards = Vector3.Normalize(new(0, lean, 1));
        Vector3 At(float x, float y, float z) => new Vector3(x, below, -6) + up * y + outwards * z;
        Vector3[] near = [At(left, 0, 6), At(right, 0, 6), At(right, high, 6), At(left, high, 6)], far = [At(left, 0, -6), At(right, 0, -6), At(right, high, -6), At(left, high, -6)];
        b.Quad(near[0], near[1], near[2], near[3], outwards, Gray(0x50), 0.7f, skin: screen, area: (new(0, 1), new(1, 1), new(1, 0), new(0, 0)));
        b.Quad(far[0], far[1], far[2], far[3], -outwards, Gray(0x8A), 0.8f);
        b.Quad(near[3], near[2], far[2], far[3], up, Gray(0x9A), 0.6f);
        b.Quad(near[0], near[3], far[3], far[0], -Vector3.UnitX, Gray(0x7A), 0.6f);
        b.Quad(near[1], near[2], far[2], far[1], Vector3.UnitX, Gray(0x7A), 0.6f);
        b.Quad(near[0], near[1], far[1], far[0], -up, Gray(0x40), 0.2f);
        return b.Done();
    }

    // ---- putting it together ---------------------------------------------------------------

    /// <summary>
    /// Collects a model's triangles. Places are given as in the drawings: in their pixels, from the upper left corner, and z is how far
    /// something stands out of them towards the viewer.
    /// </summary>
    private sealed class Builder(float width, float height)
    {
        private readonly List<Facet> _facets = [];
        private readonly List<Vector3> _wheels = [];

        public Model3D Done() => new(_facets, _wheels);

        public Vector3 P(float x, float y, float z) => new(x - width / 2, height / 2 - y, z);

        public int Wheel(float x, float y)
        {
            _wheels.Add(P(x, y, 0));
            return _wheels.Count - 1;
        }

        private void Add(Corner a, Corner b, Corner c, int color, Skin? skin, float gloss, int wheel)
        {
            var normal = Vector3.Cross(b.At - a.At, c.At - a.At);
            if (normal.LengthSquared() < 1e-6f)
                return;
            normal = Vector3.Normalize(normal);
            if (Vector3.Dot(normal, a.Normal + b.Normal + c.Normal) < 0) // whichever way it was given
                normal = -normal;
            _facets.Add(new Facet(a, b, c, normal, color, skin, gloss, wheel));
        }

        /// <param name="own">It gets the normal it has, on the side that <paramref name="normal"/> is on.</param>
        /// <param name="area">Where its corners are in the skin.</param>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, int color, float gloss, int wheel = -1, bool own = false, Skin? skin = null, (Vector2 A, Vector2 B, Vector2 C, Vector2 D) area = default)
        {
            if (own)
            {
                var its = Vector3.Normalize(Vector3.Cross(c - a, d - b));
                normal = Vector3.Dot(its, normal) < 0 ? -its : its;
            }
            Corner A = new(a, normal, area.A.X, area.A.Y), B = new(b, normal, area.B.X, area.B.Y), C = new(c, normal, area.C.X, area.C.Y), D = new(d, normal, area.D.X, area.D.Y);
            Add(A, B, C, color, skin, gloss, wheel);
            Add(A, C, D, color, skin, gloss, wheel);
        }

        /// <summary>A flat shape without dents, facing the viewer or away.</summary>
        /// <param name="area">Where the skin goes; it's all of the drawing if that isn't given. Facing away it's seen the right way round from there.</param>
        /// <param name="mirrored">It's the skin of the front, and goes where that has it.</param>
        public void Face(PointF[] shape, float z, int color, float gloss = 0, Skin? skin = null, RectangleF? area = null, bool backwards = false, bool mirrored = false)
        {
            var over = area ?? new RectangleF(0, 0, width, height);
            var normal = backwards ? -Vector3.UnitZ : Vector3.UnitZ;
            Corner At(PointF p)
            {
                float u = (p.X - over.X) / over.Width;
                return new(P(p.X, p.Y, z), normal, backwards && !mirrored ? 1 - u : u, (p.Y - over.Y) / over.Height);
            }
            for (int i = 1; i + 1 < shape.Length; i++)
                Add(At(shape[0]), At(shape[i]), At(shape[i + 1]), color, skin, gloss, -1);
        }

        /// <summary>What goes around a shape, from one depth to another.</summary>
        public void Walls(PointF[] shape, float from, float to, int color, float gloss) => Slant(shape, from, shape, to, color, gloss);

        /// <summary>From one shape to another with as many corners.</summary>
        public void Slant(PointF[] lower, float from, PointF[] upper, float to, int color, float gloss)
        {
            for (int i = 0; i < lower.Length; i++)
            {
                int next = (i + 1) % lower.Length;
                var out2 = new Vector3(lower[next].Y - lower[i].Y, lower[next].X - lower[i].X, 0); // the shapes go clockwise
                Quad(P(lower[i].X, lower[i].Y, from), P(lower[next].X, lower[next].Y, from), P(upper[next].X, upper[next].Y, to), P(upper[i].X, upper[i].Y, to), out2, color, gloss, own: true);
            }
        }

        /// <summary>A shape without dents that's as thick as that. Its corners go clockwise.</summary>
        public void Prism(PointF[] shape, float from, float to, int color, int sides, float gloss, Skin? front = null, Skin? behind = null, RectangleF? area = null)
        {
            Walls(shape, from, to, sides, gloss * 0.6f);
            Face(shape, to, color, gloss, front, area);
            Face(shape, from, color, gloss, behind, area, backwards: true);
        }

        /// <summary>A part of the drawing, raised out of it.</summary>
        public void Raise(RectangleF part, float from, float to, int sides, Skin skin, float gloss) =>
            Prism([new(part.Left, part.Top), new(part.Right, part.Top), new(part.Right, part.Bottom), new(part.Left, part.Bottom)], from, to, sides, sides, gloss, front: skin);

        /// <param name="sides">For the two long ones, above and below.</param>
        public void Box(float x0, float y0, float z0, float x1, float y1, float z1, int color, float gloss, Skin? sides = null) =>
            Block(P(x0, y1, z0), P(x1, y0, z1), color, gloss, sides, sides);

        public void Block(Vector3 low, Vector3 high, int color, float gloss, Skin? above = null, Skin? below = null)
        {
            Vector3 At(int x, int y, int z) => new(x == 0 ? low.X : high.X, y == 0 ? low.Y : high.Y, z == 0 ? low.Z : high.Z);
            var whole = (new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1));
            Quad(At(0, 0, 1), At(1, 0, 1), At(1, 1, 1), At(0, 1, 1), Vector3.UnitZ, color, gloss);
            Quad(At(0, 0, 0), At(1, 0, 0), At(1, 1, 0), At(0, 1, 0), -Vector3.UnitZ, color, gloss);
            Quad(At(0, 1, 0), At(1, 1, 0), At(1, 1, 1), At(0, 1, 1), Vector3.UnitY, color, gloss, skin: above, area: whole);
            Quad(At(0, 0, 0), At(1, 0, 0), At(1, 0, 1), At(0, 0, 1), -Vector3.UnitY, color, gloss, skin: below, area: whole);
            Quad(At(1, 0, 0), At(1, 1, 0), At(1, 1, 1), At(1, 0, 1), Vector3.UnitX, color, gloss);
            Quad(At(0, 0, 0), At(0, 1, 0), At(0, 1, 1), At(0, 0, 1), -Vector3.UnitX, color, gloss);
        }

        // ---- round things

        private const int Around = 40;

        private static (float X, float Y) Way(int i) => (MathF.Cos(i * 2 * MathF.PI / Around), MathF.Sin(i * 2 * MathF.PI / Around));

        /// <summary>The side of something round, which may get narrower.</summary>
        public void Tube(float x, float y, float r0, float r1, float from, float to, int color, bool inwards = false, float gloss = 0.3f, int wheel = -1)
        {
            float side = inwards ? -1 : 1, slope = (r0 - r1) / Math.Max(1e-3f, to - from);
            for (int i = 0; i < Around; i++)
            {
                Corner At(int step, float r, float z)
                {
                    var (cx, cy) = Way(step);
                    return new(P(x + r * cx, y + r * cy, z), Vector3.Normalize(new Vector3(cx, -cy, slope)) * side);
                }
                Corner a = At(i, r0, from), b = At(i + 1, r0, from), c = At(i + 1, r1, to), d = At(i, r1, to);
                Add(a, b, c, color, null, gloss, wheel);
                Add(a, c, d, color, null, gloss, wheel);
            }
        }

        public void Ring(float x, float y, float inner, float outer, float z, int color, float gloss, int wheel = -1)
        {
            for (int i = 0; i < Around; i++)
            {
                var ((ax, ay), (bx, by)) = (Way(i), Way(i + 1));
                Quad(P(x + inner * ax, y + inner * ay, z), P(x + outer * ax, y + outer * ay, z), P(x + outer * bx, y + outer * by, z), P(x + inner * bx, y + inner * by, z), Vector3.UnitZ, color, gloss, wheel);
            }
        }

        public void Disc(float x, float y, float r, float z, int color, float gloss, int wheel = -1, bool backwards = false)
        {
            var way = backwards ? -Vector3.UnitZ : Vector3.UnitZ;
            var middle = new Corner(P(x, y, z), way);
            for (int i = 0; i < Around; i++)
            {
                var ((ax, ay), (bx, by)) = (Way(i), Way(i + 1));
                Add(middle, new(P(x + r * ax, y + r * ay, z), way), new(P(x + r * bx, y + r * by, z), way), color, null, gloss, wheel);
            }
        }

        /// <summary>A shape without dents, but for a round hole.</summary>
        public void FaceWithHole(PointF[] shape, PointF middle, float radius, float z, int color, float gloss)
        {
            // From the hole straight out to the edge; also to each of the corners, or those would be cut off.
            var angles = Enumerable.Range(0, Around).Select(i => i * 2 * MathF.PI / Around)
                .Concat(shape.Select(p => (MathF.Atan2(p.Y - middle.Y, p.X - middle.X) + 2 * MathF.PI) % (2 * MathF.PI))).Order().ToArray();
            for (int i = 0; i < angles.Length; i++)
            {
                float a = angles[i], b = i + 1 < angles.Length ? angles[i + 1] : angles[0] + 2 * MathF.PI;
                if (b - a < 1e-5f)
                    continue;
                (PointF Hole, PointF Edge) At(float angle)
                {
                    float cx = MathF.Cos(angle), cy = MathF.Sin(angle), far = float.MaxValue;
                    for (int s = 0; s < shape.Length; s++)
                    {
                        PointF p = shape[s], q = shape[(s + 1) % shape.Length];
                        float ex = q.X - p.X, ey = q.Y - p.Y, across = cx * ey - cy * ex;
                        if (Math.Abs(across) < 1e-6f)
                            continue;
                        float along = ((p.X - middle.X) * ey - (p.Y - middle.Y) * ex) / across, on = ((p.X - middle.X) * cy - (p.Y - middle.Y) * cx) / across;
                        if (along > 0 && on is >= -1e-3f and <= 1.001f)
                            far = Math.Min(far, along);
                    }
                    return (new(middle.X + radius * cx, middle.Y + radius * cy), new(middle.X + far * cx, middle.Y + far * cy));
                }
                var (from, to) = (At(a), At(b));
                Quad(P(from.Hole.X, from.Hole.Y, z), P(from.Edge.X, from.Edge.Y, z), P(to.Edge.X, to.Edge.Y, z), P(to.Hole.X, to.Hole.Y, z), Vector3.UnitZ, color, gloss);
            }
        }

        // ---- shapes from pictures

        /// <summary>A picture that's as thick as that: its shape is where it's opaque.</summary>
        /// <param name="behind">What's on its back; null if nobody sees that.</param>
        /// <param name="mirrored">The back's skin is the front's.</param>
        public void Relief(Pixels shape, Skin front, Skin? behind, float from, float to, int sides, float gloss, bool mirrored = false)
        {
            // The front and the back are whole sheets: where the picture is see-through, so are they. If only a part of the skin belongs to it, the sheet is that part.
            var bounds = BoundsOf(shape);
            if (bounds.IsEmpty)
                return;
            PointF[] sheet = [new(bounds.Left, bounds.Top), new(bounds.Right, bounds.Top), new(bounds.Right, bounds.Bottom), new(bounds.Left, bounds.Bottom)];
            Face(sheet, to, 0, gloss, front);
            if (behind is not null)
                Face(sheet, from, 0, gloss, behind, backwards: true, mirrored: true);

            // Its sides go where the picture's edge is: that's looked for in a coarser one, between four of its points at a time.
            const int across = 150;
            float step = Math.Max(1, Math.Max(shape.Width, shape.Height) / (float)across);
            int columns = (int)MathF.Ceiling(shape.Width / step) + 3, rows = (int)MathF.Ceiling(shape.Height / step) + 3;
            var solid = new float[columns * rows];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    int x = (int)MathF.Round((c - 1) * step), y = (int)MathF.Round((r - 1) * step), near = Math.Max(1, (int)(step / 2)), sum = 0, count = 0;
                    for (int j = -near; j <= near; j += near)
                    {
                        for (int i = -near; i <= near; i += near, count++)
                        {
                            if (x + i >= 0 && x + i < shape.Width && y + j >= 0 && y + j < shape.Height)
                                sum += shape.Data[(y + j) * shape.Width + x + i] >>> 24;
                        }
                    }
                    solid[r * columns + c] = sum / (float)count / 255;
                }
            }
            float At(int c, int r) => solid[Math.Clamp(r, 0, rows - 1) * columns + Math.Clamp(c, 0, columns - 1)];
            Vector3 Outwards(PointF p) // away from where it's solid
            {
                int c = (int)MathF.Round(p.X), r = (int)MathF.Round(p.Y);
                float dx = 0, dy = 0;
                for (int i = -1; i <= 1; i++)
                    (dx, dy) = (dx + At(c + 1, r + i) - At(c - 1, r + i), dy + At(c + i, r + 1) - At(c + i, r - 1));
                return dx == 0 && dy == 0 ? Vector3.Zero : Vector3.Normalize(new Vector3(-dx, dy, 0));
            }
            for (int r = 0; r + 1 < rows; r++)
            {
                for (int c = 0; c + 1 < columns; c++)
                {
                    float a = At(c, r), b = At(c + 1, r), d = At(c + 1, r + 1), e = At(c, r + 1);
                    int kind = (a >= 0.5f ? 1 : 0) | (b >= 0.5f ? 2 : 0) | (d >= 0.5f ? 4 : 0) | (e >= 0.5f ? 8 : 0);
                    if (kind is 0 or 15)
                        continue;
                    static float Share(float p, float q) => (0.5f - p) / (q - p);
                    PointF Top() => new(c + Share(a, b), r);
                    PointF Right() => new(c + 1, r + Share(b, d));
                    PointF Bottom() => new(c + Share(e, d), r + 1);
                    PointF Left() => new(c, r + Share(a, e));
                    foreach (var (p, q) in kind switch
                    {
                        1 or 14 => new[] { (Left(), Top()) },
                        2 or 13 => [(Top(), Right())],
                        3 or 12 => [(Left(), Right())],
                        4 or 11 => [(Right(), Bottom())],
                        6 or 9 => [(Top(), Bottom())],
                        7 or 8 => [(Left(), Bottom())],
                        5 => [(Left(), Top()), (Right(), Bottom())],
                        _ => [(Top(), Right()), (Left(), Bottom())],
                    })
                    {
                        Vector3 np = Outwards(p), nq = Outwards(q), its = np + nq == Vector3.Zero ? Vector3.UnitY : Vector3.Normalize(np + nq);
                        // Sharp corners stay so: it's round only where it bends a little.
                        if (Vector3.Dot(np, nq) < 0.8f)
                            np = nq = its;
                        Vector3 On(PointF at, float z) => P((at.X - 1) * step, (at.Y - 1) * step, z);
                        Corner p0 = new(On(p, from), np), p1 = new(On(p, to), np), q0 = new(On(q, from), nq), q1 = new(On(q, to), nq);
                        Add(p0, q0, q1, sides, null, gloss, -1);
                        Add(p0, q1, p1, sides, null, gloss, -1);
                    }
                }
            }
        }

        private static Rectangle BoundsOf(Pixels p)
        {
            int left = p.Width, top = p.Height, right = 0, bottom = 0;
            for (int y = 0; y < p.Height; y++)
                for (int x = 0; x < p.Width; x++)
                    if (p.Data[y * p.Width + x] >>> 24 >= 128)
                        (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
            return right <= left ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right, bottom);
        }

        // ---- shapes

        /// <summary>A shape without dents, made smaller by this much on every side.</summary>
        public static PointF[] Inset(PointF[] shape, float by)
        {
            int n = shape.Length;
            // Each side moves inwards, and the corners are where they meet then.
            (PointF At, PointF Way) Moved(int i)
            {
                PointF p = shape[i], q = shape[(i + 1) % n];
                float dx = q.X - p.X, dy = q.Y - p.Y, length = MathF.Sqrt(dx * dx + dy * dy);
                return (new(p.X - dy / length * by, p.Y + dx / length * by), new(dx, dy));
            }
            return Enumerable.Range(0, n).Select(i =>
            {
                var ((a, u), (b, v)) = (Moved((i + n - 1) % n), Moved(i));
                float across = u.X * v.Y - u.Y * v.X, t = ((b.X - a.X) * v.Y - (b.Y - a.Y) * v.X) / across;
                return new PointF(a.X + u.X * t, a.Y + u.Y * t);
            }).ToArray();
        }

        /// <summary>What of a shape is between two upright lines.</summary>
        public static PointF[] Between(PointF[] shape, float left, float right)
        {
            static List<PointF> Cut(IReadOnlyList<PointF> from, float x, bool keepRight)
            {
                bool In(PointF p) => keepRight ? p.X >= x : p.X <= x;
                var to = new List<PointF>();
                for (int i = 0; i < from.Count; i++)
                {
                    PointF p = from[i], q = from[(i + 1) % from.Count];
                    if (In(p))
                        to.Add(p);
                    if (In(p) != In(q))
                        to.Add(new PointF(x, p.Y + (x - p.X) * (q.Y - p.Y) / (q.X - p.X)));
                }
                return to;
            }
            return Cut(Cut(shape, left, true), right, false).ToArray();
        }

        /// <summary>How far it is from a point in a shape to its nearest side.</summary>
        public static float RoomIn(PointF[] shape, PointF at) => Enumerable.Range(0, shape.Length).Min(i =>
        {
            PointF p = shape[i], q = shape[(i + 1) % shape.Length];
            float dx = q.X - p.X, dy = q.Y - p.Y;
            return Math.Abs((at.X - p.X) * dy - (at.Y - p.Y) * dx) / MathF.Sqrt(dx * dx + dy * dy);
        });
    }
}
