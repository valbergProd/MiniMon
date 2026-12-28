using System.Numerics;

namespace MiniMon;

/// <summary>How the models of the hardware are turned, each on its own: they spin, or tumble by chance.</summary>
internal sealed class ModelSpin(Random? chance = null)
{
    private sealed class State
    {
        public double Turned, Wheels, Until, Busy;
        public Quaternion Free;
        public bool Tumbles;
        public Vector3 Speed, Aim; // about each axis, in radians a second; the aim is for one turn a minute
    }

    /// <summary>How long it tumbles one way before it takes another, in seconds: any time between the two.</summary>
    public const double Shortest = 1.2, Longest = 6;

    /// <summary>How fast one that goes by the load is without any, of what it is with all of it.</summary>
    public const double Idle = 0.1;

    private readonly Random _chance = chance ?? new Random();
    private readonly State[] _states = Enum.GetValues<PicturePart>().Select(_ => new State()).ToArray();

    private const float Degree = MathF.PI / 180;

    /// <summary>Turned about its upright axis, which then leans to a side and towards the viewer: from there it can be seen from any angle.</summary>
    public static Quaternion Pose(double turn, double tilt, double roll) => Quaternion.Concatenate(Quaternion.Concatenate(
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)turn * Degree), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -(float)roll * Degree)),
        Quaternion.CreateFromAxisAngle(Vector3.UnitX, (float)tilt * Degree));

    /// <summary>How it's turned now.</summary>
    /// <param name="stands">Nothing moves: then it's as the look says.</param>
    public Quaternion PoseOf(PicturePart part, PictureLook look, bool stands = false)
    {
        var its = _states[(int)part];
        return !stands && look.Random && its.Tumbles ? its.Free : Pose(look.Turn + (stands || look.TopSpeed == 0 ? 0 : its.Turned), look.Tilt, look.Roll);
    }

    /// <summary>How far its fans have turned, in radians.</summary>
    public float WheelsOf(PicturePart part) => (float)_states[(int)part].Wheels;

    /// <summary>Some time goes by.</summary>
    /// <param name="busy">How busy the part is, 0 to 1: its fans turn faster then, and so does all of it if the look says so.</param>
    public void Step(PicturePart part, PictureLook look, double seconds, double busy)
    {
        var its = _states[(int)part];
        seconds = Math.Clamp(seconds, 0, 0.25); // after a pause it goes on, and doesn't jump
        busy = Math.Clamp(busy, 0, 1);
        its.Wheels = (its.Wheels + seconds * (2.2 + 9 * busy)) % (2 * Math.PI);
        its.Busy += (busy - its.Busy) * (1 - Math.Exp(-seconds / 0.7)); // a load jumps, what's heavy doesn't
        double share = look.ByLoad ? Idle + (1 - Idle) * its.Busy : 1;
        if (look.Random)
        {
            Tumble(its, look, seconds, share);
            return;
        }
        its.Tumbles = false;
        its.Turned = look.TopSpeed == 0 ? 0 : (its.Turned + seconds * look.TopSpeed * share * 6) % 360; // 360 degrees in 60 s
    }

    private void Tumble(State its, PictureLook look, double seconds, double share)
    {
        if (!its.Tumbles)
        {
            // From how it's turned now, so it doesn't jump.
            its.Free = Pose(look.Turn + (look.TopSpeed == 0 ? 0 : its.Turned), look.Tilt, look.Roll);
            (its.Tumbles, its.Speed, its.Until) = (true, Vector3.Zero, 0);
        }
        its.Until -= seconds;
        if (its.Until <= 0)
        {
            its.Until = Shortest + _chance.NextDouble() * (Longest - Shortest);
            // Any direction, each as likely, and from a third of the speed to nearly three times that.
            double up = 2 * _chance.NextDouble() - 1, around = 2 * Math.PI * _chance.NextDouble(), flat = Math.Sqrt(1 - up * up);
            double turns = 0.35 + 2.4 * Math.Pow(_chance.NextDouble(), 1.6);
            its.Aim = new Vector3((float)(flat * Math.Cos(around)), (float)up, (float)(flat * Math.Sin(around))) * (float)(turns * 2 * Math.PI / 60);
        }
        var aim = its.Aim * (float)(Math.Max(4, Math.Abs(look.TopSpeed)) * share);
        its.Speed += (aim - its.Speed) * (float)(1 - Math.Exp(-seconds / 0.55)); // it takes a moment to slow down and turn back
        float speed = its.Speed.Length();
        if (speed > 1e-5f)
            its.Free = Quaternion.Normalize(Quaternion.Concatenate(its.Free, Quaternion.CreateFromAxisAngle(its.Speed / speed, speed * (float)seconds)));
    }

    /// <summary>The user turns one that tumbles, by the mouse: in degrees to the right and down.</summary>
    public void Push(PicturePart part, double right, double down)
    {
        var its = _states[(int)part];
        if (its.Tumbles)
            its.Free = Quaternion.Normalize(Quaternion.Concatenate(its.Free, Quaternion.Concatenate(Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)right * Degree), Quaternion.CreateFromAxisAngle(Vector3.UnitX, (float)down * Degree))));
    }
}
