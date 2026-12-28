using System.Numerics;
using MiniMon;

namespace PictureCheck;

/// <summary>The hardware in 3D: that it stays in its room however it's turned, how it spins and tumbles, and what goes around a picture.</summary>
internal static partial class Checks
{
    private static HardwarePart[] Modeled =>
    [
        .. Drawable,
        .. new[] { DriveModels.Stick, DriveModels.Box, DriveModels.HardDisk, DriveModels.SmallDisk }.Select(f => new HardwarePart(PicturePart.Drive1, PictureKind.Drive, "", "Drive", [], f)),
        .. new[] { HardwareParts.Atx, HardwareParts.MicroAtx, HardwareParts.MiniItx }.Select(f => new HardwarePart(PicturePart.Board, PictureKind.Motherboard, "", "Board", [], f)),
    ];

    private static PictureNow Now(PictureLook look, int width, int height, int? temp = 60, int? load = 100, float scale = 1) =>
        new(PicturePart.Gpu, new Rectangle(0, 0, width, height), default, look, new Level(temp, load), scale, 50, 80, Palette.Dark);

    private static void ModelsTurn()
    {
        var any = new Random(7);
        var model = PictureLook.Default with { Shape = PictureShape.Model, Color = PictureColor.None };
        var all = Modeled.Select(p => ($"{p.Kind} {p.Family} {p.Count}", ModelMaker.Of(p))).ToList();
        // A picture that gets a thickness, too: a photo has no straight edges.
        all.Add(("a card's picture", ModelMaker.OfPicture(Drawings.Draw(Modeled[2]), Modeled[2])));
        all.Add(("a stick's picture", ModelMaker.OfPicture(Drawings.Draw(Modeled.First(p => p.Kind == PictureKind.Memory)), Modeled.First(p => p.Kind == PictureKind.Memory))));
        using var canvas = new ModelCanvas();
        foreach (var (what, its) in all)
        {
            Check($"{what}: it's made of something", its.Facets.Length > 10, its.Facets.Length);
            var corners = its.Facets.SelectMany(f => new[] { f.A.At, f.B.At, f.C.At }).Distinct().ToArray();
            float away = Model3D.Distance * its.Radius;
            // How far it reaches to a side and up, as part of what it has room for.
            (float X, float Y) Reach(Quaternion pose, SizeF room)
            {
                float x = 0, y = 0;
                foreach (var corner in corners)
                {
                    var at = Vector3.Transform(corner, pose);
                    (x, y) = (Math.Max(x, Math.Abs(at.X) * away / (away - at.Z)), Math.Max(y, Math.Abs(at.Y) * away / (away - at.Z)));
                }
                return (x * 2 / room.Width, y * 2 / room.Height);
            }
            foreach (var (tilt, roll) in new[] { (14, 0), (0, 0), (90, 0), (-90, 45), (-35, 120), (60, -180) })
            {
                var room = its.RoomToSpin(tilt, roll);
                var most = Enumerable.Range(0, 100).Select(i => Reach(ModelSpin.Pose(i * 3.7, tilt, roll), room)).Aggregate((a, b) => (Math.Max(a.X, b.X), Math.Max(a.Y, b.Y)));
                Check($"{what}: leaning {tilt} and {roll}, it stays in its room all the way around, and fills it", most.X is > 0.9f and < 1.01f && most.Y is > 0.9f and < 1.01f, most);
            }
            var tumbling = Enumerable.Range(0, 200).Select(_ => Reach(Quaternion.Normalize(new Quaternion((float)any.NextDouble() - 0.5f, (float)any.NextDouble() - 0.5f, (float)any.NextDouble() - 0.5f, (float)any.NextDouble() - 0.5f)), its.RoomToTumble)).ToList();
            Check($"{what}: so it does however it tumbles", tumbling.All(t => t.X < 1.005f && t.Y < 1.005f), tumbling.Max(t => Math.Max(t.X, t.Y)));

            // From all around there's something to see, and never through it: that would be a wall that's missing or faces the wrong way.
            var size = new Size(120, 120);
            foreach (var (turn, tilt) in new[] { (0, 0), (180, 0), (90, 0), (-90, 0), (0, 90), (0, -90), (35, 25), (-140, -30) })
            {
                canvas.Draw(its, ModelSpin.Pose(turn, tilt, 0), 0, Now(model with { Turn = turn, Tilt = tilt }, size.Width, size.Height));
                int seen = canvas.Pixels.Count(v => v >>> 24 > 128), colors = canvas.Pixels.Where(v => v >>> 24 > 200).Distinct().Count();
                Check($"{what}: from {turn} and {tilt} there's something", seen > 60 && colors > 2, $"{seen} pixels in {colors} colors");
            }
        }

        var card = all[2].Item2;
        var look = model with { Color = PictureColor.Temperature, Outline = 2, Glow = 16 };
        var pose = ModelSpin.Pose(-28, 14, 0);
        Check("it's drawn again only when something changes", canvas.Draw(card, pose, 0, Now(look, 150, 100)) && !canvas.Draw(card, pose, 0, Now(look, 150, 100)) && canvas.Draw(card, pose, 0, Now(look, 150, 100, temp: 90))
            && canvas.Draw(card, ModelSpin.Pose(-27, 14, 0), 0, Now(look, 150, 100, temp: 90)) && canvas.Draw(card, ModelSpin.Pose(-27, 14, 0), 0, Now(look with { GlowStrength = 100 }, 150, 100, temp: 90)));
        int[] With(PictureLook its)
        {
            canvas.Draw(card, pose, 0, Now(its, 150, 100, temp: 40, load: 30));
            return canvas.Pixels.ToArray();
        }
        var colored = With(look);
        Check("all of it is in color, however little it has to do", !colored.SequenceEqual(With(look with { Color = PictureColor.None })) && colored.SequenceEqual(With(look with { Fill = !look.Fill })) && !colored.SequenceEqual(With(look with { FillModel = true })));
        var levels = new Levels(60, 20, 45, 50, 71, 9);
        Check("the motherboard goes by the hotter and the busier of what's on it, in 3D only", levels.Of(PicturePart.Board, true) == new Level(71, 20) && levels.Of(PicturePart.Board, false) == default && (levels with { CpuTemp = null }).Of(PicturePart.Board, true) == new Level(60, 20)
            && default(Levels).Of(PicturePart.Board, true) == default && levels.Of(PicturePart.Ram, true) == levels[PicturePart.Ram]);
        Check("its fans turn", card.Wheels.Length == 3 && canvas.Draw(card, ModelSpin.Pose(0, 0, 0), 0, Now(model, 150, 100)) && canvas.Pixels.ToArray() is var before && canvas.Draw(card, ModelSpin.Pose(0, 0, 0), 0.3f, Now(model, 150, 100)) && !before.SequenceEqual(canvas.Pixels));
        canvas.Draw(card, pose, 0, Now(look, 150, 100));
        var (alone, wide) = (canvas.Pixels.ToArray(), canvas.Size);
        var over = new int[300 * 200];
        Array.Fill(over, unchecked((int)0xFF102030));
        var touched = canvas.Over(over, new Size(300, 200), new Point(290 - wide.Width / 2, -20)); // partly outside
        Check("over the window, it's drawn where it says and nowhere else", Enumerable.Range(0, over.Length).All(i => over[i] == unchecked((int)0xFF102030) || touched.Contains(i % 300, i / 300)) && over.Any(v => v != unchecked((int)0xFF102030)) && over.All(v => v >>> 24 == 255));
    }

    private static void Spins()
    {
        static double Apart(Quaternion a, Quaternion b) => 2 * Math.Acos(Math.Min(1, Math.Abs(Quaternion.Dot(a, b)))) * 180 / Math.PI;
        var look = PictureLook.Default with { Shape = PictureShape.Model, Turn = 40, Tilt = -25, Roll = 10, Speed = 12 };
        ModelSpin After(PictureLook how, double seconds, int seed = 1)
        {
            var spin = new ModelSpin(new Random(seed));
            for (double t = 0; t < seconds - 1e-6; t += 0.05)
                spin.Step(PicturePart.Cpu, how, 0.05, 0.5);
            return spin;
        }
        Check("a quarter of a turn at 12 a minute takes 1.25 s", Apart(After(look, 1.25).PoseOf(PicturePart.Cpu, look), ModelSpin.Pose(130, -25, 10)) < 0.2);
        Check("below 0 it goes the other way", Apart(After(look with { Speed = -12 }, 1.25).PoseOf(PicturePart.Cpu, look with { Speed = -12 }), ModelSpin.Pose(-50, -25, 10)) < 0.2);
        Check("after a whole turn it's where it was", Apart(After(look, 5).PoseOf(PicturePart.Cpu, look), ModelSpin.Pose(40, -25, 10)) < 0.2);
        Check("without a speed it stands as it's set", Apart(After(look with { Speed = 0 }, 3).PoseOf(PicturePart.Cpu, look with { Speed = 0 }), ModelSpin.Pose(40, -25, 10)) < 0.1);
        Check("so it does where Windows has no animations", new[] { look, look with { Random = true } }.All(l => Apart(After(l, 3).PoseOf(PicturePart.Cpu, l, stands: true), ModelSpin.Pose(40, -25, 10)) < 0.1));
        Check("each part turns on its own", Apart(After(look, 1).PoseOf(PicturePart.Gpu, look), ModelSpin.Pose(40, -25, 10)) < 0.1);
        Check("fans turn faster with more to do", Of(1) > 2 * Of(0) && Of(0) > 0);
        static double Of(double busy)
        {
            var spin = new ModelSpin();
            spin.Step(PicturePart.Gpu, PictureLook.Default, 0.1, busy);
            return spin.WheelsOf(PicturePart.Gpu);
        }

        // By the load: at a tenth of the speed with none, at all of it with all, and slowly from one to the other.
        var byLoad = look with { ByLoad = true, LoadSpeed = 30 };
        static double Rpm(PictureLook how, double from, double to, double after)
        {
            var spin = new ModelSpin(new Random(1));
            void For(double seconds, double busy)
            {
                for (double t = 0; t < seconds - 1e-6; t += 0.01)
                    spin.Step(PicturePart.Cpu, how, 0.01, busy);
            }
            For(6, from);
            For(after, to);
            var before = spin.PoseOf(PicturePart.Cpu, how);
            spin.Step(PicturePart.Cpu, how, 0.1, to);
            return Apart(before, spin.PoseOf(PicturePart.Cpu, how)) / 0.1 / 6;
        }
        double[] rpm = [Rpm(byLoad, 0, 0, 0), Rpm(byLoad, 0.5, 0.5, 0), Rpm(byLoad, 1, 1, 0), Rpm(byLoad, 7, 7, 0), Rpm(look, 0, 1, 1)];
        Check("with the load it spins at 3, 16.5 and 30 a minute", new[] { 3, 16.5, 30, 30, 12 }.Zip(rpm).All(p => Math.Abs(p.First - p.Second) < 0.2), string.Join(", ", rpm.Select(r => $"{r:0.0}")));
        Check("it gets faster and slower slowly", Rpm(byLoad, 0, 1, 0.2) is > 6 and < 15 && Rpm(byLoad, 1, 0, 0.2) is > 18 and < 27 && Rpm(byLoad, 0, 1, 5) > 29.8, $"{Rpm(byLoad, 0, 1, 0.2):0.0}, {Rpm(byLoad, 1, 0, 0.2):0.0}");
        Check("turning that on or off doesn't make it jump", After(look, 1) is var turns && turns.PoseOf(PicturePart.Cpu, look) == turns.PoseOf(PicturePart.Cpu, byLoad));
        Check("so does one that tumbles", Rpm(byLoad with { Random = true }, 1, 1, 0) is var fast && Rpm(byLoad with { Random = true }, 0, 0, 0) is var slow && fast > 8 * slow && slow > 0.5, $"{slow:0.0} and {fast:0.0}");

        // By chance: where it turns to, how fast, and for how long. It never jumps from one to the next.
        foreach (int speed in new[] { 2, 12, 60 })
        {
            var free = look with { Random = true, Speed = speed };
            var spin = new ModelSpin(new Random(speed));
            const double step = 0.03;
            var (last, was, sped) = (ModelSpin.Pose(free.Turn, free.Tilt, free.Roll), Vector3.Zero, 0f);
            double most = 0, slowest = double.MaxValue, since = 0, fastest = Math.Max(4, speed) * 2.75 * 6;
            var lasted = new List<double>();
            var ways = new List<Vector3>();
            for (double t = 0; t < 240; t += step)
            {
                spin.Step(PicturePart.Ram, free, step, 0);
                var pose = spin.PoseOf(PicturePart.Ram, free);
                var turned = Quaternion.Concatenate(Quaternion.Conjugate(last), pose);
                if (turned.W < 0)
                    turned = -turned;
                double angle = 2 * Math.Asin(Math.Min(1, new Vector3(turned.X, turned.Y, turned.Z).Length())) * 180 / Math.PI / step; // exact for small ones, too
                var velocity = new Vector3(turned.X, turned.Y, turned.Z) is var axis && axis.Length() > 0 ? Vector3.Normalize(axis) * (float)angle : Vector3.Zero;
                float change = (velocity - was).Length();
                since += step;
                if (change > sped * 1.3f + fastest * 0.004 && (since > 0.3 || lasted.Count == 0)) // it has begun to turn elsewhere
                {
                    lasted.Add(since);
                    ways.Add(was);
                    since = 0;
                }
                (most, last, was, sped) = (Math.Max(most, angle), pose, velocity, change);
                if (t > 2)
                    slowest = Math.Min(slowest, angle);
            }
            var its = lasted.Skip(1).ToList();
            Check($"at {speed}: it changes its way again and again", its.Count is >= 40 and <= 200, its.Count);
            Check($"at {speed}: never sooner than it says", its.All(l => l > ModelSpin.Shortest - 2 * step), its.Min());
            Check($"at {speed}: at random times", its.Max() - its.Min() > 3 && its.Select(l => (int)(l * 2)).Distinct().Count() >= 6, $"{its.Min():0.0} to {its.Max():0.0} s");
            Check($"at {speed}: fast and slow, but not faster than it may", most < fastest && most > fastest * 0.5 && slowest < most / 4, $"{slowest:0} to {most:0} degrees a second of {fastest:0}");
            var sides = ways.Where(w => w.Length() > 0).Select(w => (w.X > 0, w.Y > 0, w.Z > 0)).Distinct().Count();
            Check($"at {speed}: in all directions", sides == 8, sides);
        }
        var tumbles = look with { Random = true };
        var pushed = After(tumbles, 2);
        var from = pushed.PoseOf(PicturePart.Cpu, tumbles);
        pushed.Push(PicturePart.Cpu, 30, 0);
        Check("the mouse turns one that tumbles", Math.Abs(Apart(from, pushed.PoseOf(PicturePart.Cpu, tumbles)) - 30) < 0.2);
        pushed.Step(PicturePart.Cpu, look, 0, 0);
        Check("from there it's back to spinning", Apart(pushed.PoseOf(PicturePart.Cpu, look), ModelSpin.Pose(40, -25, 10)) < 0.1);
    }

    private static void Surrounds()
    {
        // A round picture, with a smooth edge.
        const int size = 81, middle = 40;
        const double radius = 24;
        var round = new int[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                round[y * size + x] = (int)(255 * Math.Clamp(radius + 0.5 - Math.Sqrt((x - middle) * (x - middle) + (y - middle) * (y - middle)), 0, 1)) << 24 | 0x808080;

        (int[] Pixels, int Reach) Paint(PictureLook look, float scale = 1)
        {
            int reach = Surround.ReachOf(look, scale);
            var far = new DistanceField();
            far.Measure(round, size, size, reach);
            var to = new int[(size + 2 * reach) * (size + 2 * reach)];
            Surround.Paint(far.Values, to, to.Length, Surround.WidthOf(look, scale), look.OutlineColor ?? Color.White, look.Glow * scale, look.GlowStrength, look.GlowColor ?? Color.White);
            return (to, reach);
        }
        // What's so far out from its edge: the mean all around, in red, blue and how opaque.
        static (double Red, double Blue, double Alpha, double Spread) At((int[] Pixels, int Reach) of, double out_)
        {
            int wide = size + 2 * of.Reach;
            var seen = Enumerable.Range(0, 180).Select(i => i * Math.PI / 90).Select(a => of.Pixels[(int)Math.Round(middle + of.Reach + (radius + out_) * Math.Sin(a)) * wide + (int)Math.Round(middle + of.Reach + (radius + out_) * Math.Cos(a))]).ToList();
            return (seen.Average(v => v >> 16 & 255), seen.Average(v => v & 255), seen.Average(v => v >>> 24), seen.Max(v => v >>> 24) - seen.Min(v => v >>> 24));
        }
        var both = PictureLook.Default with { Outline = 4, OutlineColor = Color.Red, Glow = 20, GlowColor = Color.Blue, GlowStrength = 70 };
        var painted = Paint(both);
        Check("the outline has its color, and the glow begins outside it", At(painted, 2) is { Red: > 250, Blue: < 5, Alpha: > 250 } && At(painted, 7) is { Red: < 40, Blue: > 80 }, $"{At(painted, 2)}, {At(painted, 7)}");
        Check("a glow fades little by little, evenly all around", Enumerable.Range(6, 16).All(d => At(painted, d).Alpha >= At(painted, d + 1).Alpha) && Enumerable.Range(7, 14).All(d => At(painted, d).Spread < 45), Enumerable.Range(7, 14).Max(d => At(painted, d).Spread));
        Check("it ends within its reach: it's never cut off", painted.Pixels.Where((_, i) => i / (size + 2 * painted.Reach) is var y && i % (size + 2 * painted.Reach) is var x && (x == 0 || y == 0 || x == size + 2 * painted.Reach - 1 || y == size + 2 * painted.Reach - 1)).All(v => v == 0) && At(painted, 26).Alpha < 1);
        Check("a stronger glow is brighter", At(Paint(both with { GlowStrength = 100 }), 10).Alpha > At(painted, 10).Alpha + 15 && At(painted, 10).Alpha > At(Paint(both with { GlowStrength = 20 }), 10).Alpha + 15);
        Check("a glow alone begins at the edge", At(Paint(both with { Outline = 0 }), 1) is { Red: < 5, Blue: > 150 });
        Check("an outline alone ends", At(Paint(both with { Glow = 0 }), 2).Red > 250 && At(Paint(both with { Glow = 0 }), 6).Alpha < 1);
        Check("without either, there's nothing around it", Surround.ReachOf(PictureLook.Default, 3) == 0);
        Check("twice as large, both are twice as wide", At(Paint(both, 2), 6).Red > 250 && At(Paint(both, 2), 30).Blue > 20);
        Check("a thin outline can be seen where all is small", Surround.WidthOf(both with { Outline = 1 }, 0.3f) == 1);

        // What moves is measured faster, and mustn't look any different.
        foreach (int reach in new[] { 14, 26, 60 })
        {
            var (exact, quick) = (new DistanceField(), new DistanceField());
            exact.Measure(round, size, size, reach);
            quick.MeasureQuickly(round, size, size, reach);
            var off = Enumerable.Range(0, (size + 2 * reach) * (size + 2 * reach)).Where(i => exact.Values[i] < reach).Select(i => Math.Abs(exact.Values[i] - quick.Values[i])).ToList();
            Check($"measured faster, {reach} px far: it's the same to the eye", off.Average() < 0.5 && off.Max() < 1.6, $"{off.Average():0.00} px, {off.Max():0.00} at most");
        }

        // The colors: automatic, or always the same.
        Color? Of(PictureLook look, int temp) => Tint.ColorOf(new Level(temp, 10), look, 50, 80, Palette.Dark);
        var fixedOne = PictureLook.Default with { Color = PictureColor.Fixed, Tint = Color.Purple };
        Check("one color stays the same, whatever it shows", Of(fixedOne, 20) == Color.Purple && Of(fixedOne, 95) == Color.Purple && Of(PictureLook.Default, 20) != Of(PictureLook.Default, 95));
        Check("what's around it takes the same, or the automatic one", Tint.AroundOf(new Level(95, 10), fixedOne, 50, 80, Palette.Dark) == Color.Purple && Of(PictureLook.Default with { Color = PictureColor.None }, 95) is null
            && Tint.AroundOf(new Level(95, 10), PictureLook.Default with { Color = PictureColor.None }, 50, 80, Palette.Dark).ToArgb() == Palette.Dark.Hot.ToArgb());

        // By the load, each on its own: before a color of its own, and whatever the picture shows.
        var (hot, cool) = (Palette.Dark.Hot.ToArgb(), Palette.Dark.Cool.ToArgb());
        (int Outline, int Glow) Around(PictureLook its, int temp, int load) => Tint.AroundOf(Now(its, 10, 10, temp, load: null) with { Busy = load }) is var c ? (c.Outline.ToArgb(), c.Glow.ToArgb()) : default;
        var each = PictureLook.Default with { OutlineColor = Color.Purple };
        int purple = Color.Purple.ToArgb();
        Check("the outline goes by the load if that's chosen", Around(each with { OutlineByLoad = true }, 95, 5) == (cool, hot) && Around(each with { OutlineByLoad = true }, 20, 99) == (hot, cool));
        Check("so does the glow, on its own", Around(each with { GlowByLoad = true }, 95, 5) == (purple, cool) && Around(each with { GlowByLoad = true }, 20, 99) == (purple, hot) && Around(each, 95, 5) == (purple, hot));
        Check("both do, also around a picture in one color", Around(fixedOne with { OutlineByLoad = true, GlowByLoad = true }, 50, 99) == (hot, hot));
        Check("without a load it's as usual", Tint.AroundOf(Now(each with { OutlineByLoad = true, GlowByLoad = true }, 10, 10, 95)) is var usual && usual.Outline.ToArgb() == hot && usual.Glow.ToArgb() == hot);
        var levels = new Levels(60, 20, 45, 50, 71, 9) { Drives = PerDrive<Level>.Of(i => new(40, 80 + i, true)), Activity = PerDrive<int?>.Of(i => i == 3 ? null : i * 10) };
        Check("each part's load: memory by what's in use, drives by their activity, the motherboard by what's on it", Enum.GetValues<PicturePart>().Select(levels.Busy).SequenceEqual(new int?[] { 20, 50, 9, 0, 10, 20, null, 20 }));
    }
}
