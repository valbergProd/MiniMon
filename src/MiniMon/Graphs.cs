using System.Globalization;

namespace MiniMon;

/// <summary>Where the small graphs are: at their number, or together along an edge of the window.</summary>
internal enum GraphPlace { Off, Beside, Behind, Before, Above, Below, Row, Top, Bottom, LeftSide, RightSide }

internal enum GraphStyle
{
    Smooth, Step, Bars, Area,
    Neon, Equalizer, Dots, Wave, Heat, Horizon, Scope, Heartbeat, Lollipop, Candles, Ridges, Radial, Skyline, Flames, Matrix,
    Ring, Speedometer, Liquid, Thermometer, Meter, Waffle, // only how it is now
}

/// <summary>The small graphs of the latest values (Settings → Appearance → Graphs).</summary>
/// <param name="Seconds">How far back they go.</param>
/// <param name="Width">How wide one beside its value is, px.</param>
/// <param name="Line">Thickness of the line, px.</param>
/// <param name="Opacity">In percent.</param>
/// <param name="Gradient">Colored by the value, from cool to hot; otherwise all in the cool color.</param>
/// <param name="Fit">As tall as its changes allow; otherwise from 0 to 100 (°C or %).</param>
/// <param name="Readings">Which values have one, if they're shown.</param>
/// <param name="Height">How tall one is, px; 0 is as tall as suits its place.</param>
/// <param name="Names">A released graph has its name and value above it.</param>
internal readonly record struct GraphLook(GraphPlace Place, GraphStyle Style, int Seconds, int Width, int Line, int Opacity, bool Gradient, bool Fit, Reading Readings,
    int Height, bool Names)
{
    public const int MinWidth = 16, MaxWidth = 400, MaxLine = 4, MinHeight = 8, MaxHeight = 200;

    public static readonly (int Seconds, string Name)[] Periods = { (30, "30 sec"), (120, "2 min"), (600, "10 min") };

    /// <summary>The places, as they're offered.</summary>
    public static readonly (GraphPlace Place, string Name)[] Places =
    {
        (GraphPlace.Off, "Off"),
        (GraphPlace.Beside, "Right of the number"),
        (GraphPlace.Before, "Left of the number"),
        (GraphPlace.Above, "Above the number"),
        (GraphPlace.Below, "Below the number"),
        (GraphPlace.Behind, "Behind the number"),
        (GraphPlace.Row, "Behind the whole row"),
        (GraphPlace.Top, "Along the top"),
        (GraphPlace.Bottom, "Along the bottom"),
        (GraphPlace.LeftSide, "At the left side"),
        (GraphPlace.RightSide, "At the right side"),
    };

    public static readonly GraphLook Default = new(GraphPlace.Off, GraphStyle.Area, 120, 48, 1, 90, true, false,
        Reading.All & ~(Reading.GpuFree | Reading.RamFree) /* free is used upside down */, 0, true);

    public static Reading ReadingOf(LookColor value) => value switch
    {
        LookColor.GpuTemp => Reading.GpuTemp,
        LookColor.GpuLoad => Reading.GpuLoad,
        LookColor.GpuMemory => Reading.GpuMemory,
        LookColor.GpuFree => Reading.GpuFree,
        LookColor.RamTemp => Reading.RamTemp,
        LookColor.RamMemory => Reading.RamMemory,
        LookColor.RamFree => Reading.RamFree,
        LookColor.CpuTemp => Reading.CpuTemp,
        LookColor.CpuLoad => Reading.CpuLoad,
        _ => Reading.None,
    };

    public string Save() => FormattableString.Invariant($"{Place}|{Style}|{Seconds}|{Width}|{Line}|{Opacity}|{Gradient}|{Fit}|{Readings}|{Height}|{Names}");

    public static GraphLook Parse(string text)
    {
        var p = text.Split('|');
        if (p.Length is not (9 or 11)) // 9 before there were Height and Names
            return Default;
        var d = Default;
        T Choice<T>(string s, T otherwise) where T : struct, Enum => Enum.TryParse<T>(s, out var v) && Enum.IsDefined(v) ? v : otherwise;
        int Number(string s, int min, int max, int otherwise) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? Math.Clamp(n, min, max) : otherwise;
        int seconds = Number(p[2], 0, 600, d.Seconds), height = p.Length > 9 ? Number(p[9], 0, MaxHeight, d.Height) : d.Height;
        return new GraphLook(Choice(p[0], d.Place), Choice(p[1], d.Style), Periods.Any(x => x.Seconds == seconds) ? seconds : d.Seconds,
            Number(p[3], MinWidth, MaxWidth, d.Width), Number(p[4], 1, MaxLine, d.Line), Number(p[5], 5, 100, d.Opacity), p[6] != "False", p[7] == "True",
            Enum.TryParse<Reading>(p[8], out var r) ? r & Reading.All : d.Readings, height < MinHeight ? 0 : height, p.Length <= 10 || p[10] != "False");
    }
}

/// <summary>Which values in a readout have a graph and where, and how large it is.</summary>
internal readonly record struct GraphLayout(GraphPlace Place, Reading Readings, int Width, int Height)
{
    public bool Has(LookColor value) => Place != GraphPlace.Off && (Readings & GraphLook.ReadingOf(value)) != 0;
}

/// <summary>The value the mouse is at, in some graphs.</summary>
/// <param name="Values">Whose, a bit each.</param>
internal readonly record struct GraphMark(int Values, long Time)
{
    public long? TimeOf(LookColor value) => (Values >> (int)value & 1) != 0 ? Time : null;
}

/// <summary>
/// The values of the last ten minutes, in a ring: its memory is all taken at once and never grows.
/// </summary>
internal sealed class GraphHistory
{
    // 10 minutes at a value every 2 seconds, and a bit.
    private const int Size = 320, Kinds = 7;
    private const long SoonestMs = 1500; // extra readings, such as when the process list opens, don't fill it up

    private readonly long[] _times = new long[Size];
    private readonly float[] _values = new float[Size * Kinds];
    private int _next, _count;

    /// <summary>When the latest values came (Environment.TickCount64).</summary>
    public long Latest { get; private set; }

    public void Add(Readings r)
    {
        long now = Environment.TickCount64;
        if (_count > 0 && now - Latest < SoonestMs)
            return;
        Latest = _times[_next] = now;
        int at = _next * Kinds;
        _values[at] = r.GpuTemp ?? float.NaN;
        _values[at + 1] = r.GpuLoad ?? float.NaN;
        _values[at + 2] = r.VramLoad ?? float.NaN;
        _values[at + 3] = r.CpuTemp ?? float.NaN;
        _values[at + 4] = r.CpuLoad ?? float.NaN;
        _values[at + 5] = r.RamTemp ?? float.NaN;
        _values[at + 6] = r.RamLoad ?? float.NaN;
        _next = (_next + 1) % Size;
        _count = Math.Min(_count + 1, Size);
    }

    private float ValueAt(int i, LookColor what) => what switch
    {
        LookColor.GpuTemp => _values[i * Kinds],
        LookColor.GpuLoad => _values[i * Kinds + 1],
        LookColor.GpuMemory or LookColor.GpuFree => _values[i * Kinds + 2],
        LookColor.CpuTemp => _values[i * Kinds + 3],
        LookColor.CpuLoad => _values[i * Kinds + 4],
        LookColor.RamTemp => _values[i * Kinds + 5],
        LookColor.RamMemory or LookColor.RamFree => _values[i * Kinds + 6],
        _ => float.NaN,
    };

    /// <summary>The values of the last seconds, oldest first; NaN where there was none.</summary>
    public IEnumerable<(long Time, float Value)> Since(LookColor what, int seconds)
    {
        for (int n = _count; n > 0; n--)
        {
            int i = (_next - n + Size) % Size;
            if (Latest - _times[i] <= seconds * 1000L)
                yield return (_times[i], ValueAt(i, what));
        }
    }

    /// <summary>The latest value, or NaN.</summary>
    public float Now(LookColor what) => _count == 0 ? float.NaN : ValueAt((_next - 1 + Size) % Size, what);

    /// <summary>The value nearest a time, if there's one close to it.</summary>
    public (long Time, float Value)? Nearest(LookColor what, int seconds, long time)
    {
        (long Time, float Value)? best = null;
        foreach (var s in Since(what, seconds))
        {
            if (!float.IsNaN(s.Value) && (best is null || Math.Abs(s.Time - time) < Math.Abs(best.Value.Time - time)))
                best = s;
        }
        return best is { } b && Math.Abs(b.Time - time) <= Math.Max(3000, seconds * 1000L / 15) ? best : null;
    }
}
