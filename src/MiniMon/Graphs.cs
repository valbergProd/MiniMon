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
        LookColor.Fps => Reading.Fps,
        _ => Extras.Of(value)?.Flag ?? Reading.None,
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
            Enum.TryParse<Reading>(p[8], out var r) ? r & (Reading.All | Reading.Extra | Reading.Fps) : d.Readings, height < MinHeight ? 0 : height, p.Length <= 10 || p[10] != "False");
    }
}

/// <summary>Which values in a readout have a graph and where, and how large it is.</summary>
internal readonly record struct GraphLayout(GraphPlace Place, Reading Readings, int Width, int Height)
{
    public bool Has(LookColor value) => Place != GraphPlace.Off && (Readings & GraphLook.ReadingOf(value)) != 0;
}

/// <summary>The value the mouse is at, in some graphs.</summary>
/// <param name="Values">Whose.</param>
internal readonly record struct GraphMark(Reading Values, long Time)
{
    public long? TimeOf(LookColor value) => (Values & GraphLook.ReadingOf(value)) != 0 ? Time : null;
}

/// <summary>
/// The values of the last ten minutes, in rings: their memory is all taken at once and never grows.
/// Graphs get them from 0 to 100: °C and percent as they are, and the rest (W, MHz, MB/s, FPS, ms) as
/// part of the most there can be, or has been.
/// </summary>
internal sealed class GraphHistory
{
    // 10 minutes at a value every 2 seconds, and a bit.
    private const int Size = 320, FirstExtra = 7;
    private static readonly int Kinds = FirstExtra + Extras.All.Length;
    private const long SoonestMs = 1500; // extra readings, such as when the process list opens, don't fill it up

    private readonly long[] _times = new long[Size];
    private readonly float[] _values = new float[Size * Kinds];
    private readonly float[] _most = new float[Extras.All.Length]; // as the part says itself; 0 if it doesn't
    private int _next, _count;

    // Frames come faster than the sensors' values do: FPS twice a second, and the slowest frame of every tenth.
    private readonly Ring _fps = new(1240), _low = new(1240), _frameTimes = new(6200);

    /// <summary>When the latest values came (Environment.TickCount64).</summary>
    public long Latest { get; private set; }

    /// <summary>The time at the right edge of something's graph.</summary>
    public long LatestOf(LookColor what) => RingOf(what) is Ring ring ? ring.Latest : Latest;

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
        for (int i = 0; i < Extras.All.Length; i++)
        {
            var extra = Extras.All[i];
            _values[at + FirstExtra + i] = extra.Read?.Invoke(r.Extra) ?? float.NaN;
            if (Extras.MostOf(extra.What, r.Extra) is float most)
                _most[i] = most;
        }
        _next = (_next + 1) % Size;
        _count = Math.Min(_count + 1, Size);
    }

    /// <summary>The frame rates now, null when nothing draws, and the slowest frame of each tenth of a second since the last time.</summary>
    public void AddFrames(float? fps, float? low, IEnumerable<(long Time, float Milliseconds)> slowest)
    {
        long now = Environment.TickCount64;
        _fps.Add(now, fps ?? float.NaN);
        _low.Add(now, low ?? float.NaN);
        bool any = false;
        foreach (var (time, milliseconds) in slowest)
        {
            _frameTimes.Add(time, milliseconds);
            any = true;
        }
        if (!any && now - _frameTimes.Latest > 2500) // events come up to a second late
            _frameTimes.Add(now - 1000, float.NaN);
    }

    private Ring? RingOf(LookColor what) => what switch
    {
        LookColor.Fps => _fps,
        LookColor.LowFps => _low,
        LookColor.FrameTime => _frameTimes,
        _ => null,
    };

    private static int KindOf(LookColor what) => what switch
    {
        LookColor.GpuTemp => 0,
        LookColor.GpuLoad => 1,
        LookColor.GpuMemory or LookColor.GpuFree => 2,
        LookColor.CpuTemp => 3,
        LookColor.CpuLoad => 4,
        LookColor.RamTemp => 5,
        LookColor.RamMemory or LookColor.RamFree => 6,
        >= LookColor.GpuHotSpot => FirstExtra + (what - LookColor.GpuHotSpot),
        _ => -1,
    };

    /// <summary>What's 100 in something's graph, in its own unit.</summary>
    private float Full(LookColor what)
    {
        if (RingOf(what) is Ring ring)
            return what == LookColor.FrameTime ? Math.Clamp(ring.Highest * 1.1f, 20, 100) : Math.Max(60, Math.Max(_fps.Highest, _low.Highest));
        if (Extras.Of(what) is not Extra { IsTemperature: false } extra)
            return 100;
        int kind = KindOf(what);
        float most = _most[kind - FirstExtra];
        if (most <= 0)
            most = extra.Full;
        for (int i = 0; i < _count; i++)
            most = Math.Max(most, _values[i * Kinds + kind] is var v && float.IsNaN(v) ? 0 : v);
        return most;
    }

    /// <summary>Whether a value has cool and hot in it; a clock or a speed doesn't.</summary>
    public static bool IsHeat(LookColor what) => what != LookColor.Fps && Extras.Of(what) is not { ByValue: false };

    /// <summary>A value out of a graph as text, as "45°C" or "312 W".</summary>
    public string TextOf(LookColor what, float value) =>
        what is LookColor.GpuTemp or LookColor.RamTemp or LookColor.CpuTemp ? View.Degrees(value)
        : what == LookColor.Fps ? $"{value * Full(what) / 100:0} FPS"
        : Extras.Of(what) is Extra extra ? extra.Value(value * Full(what) / 100)
        : $"{value:0}%";

    /// <summary>The values of the last seconds, oldest first; NaN where there was none.</summary>
    public IEnumerable<(long Time, float Value)> Since(LookColor what, int seconds)
    {
        float scale = 100 / Full(what);
        if (RingOf(what) is Ring ring)
        {
            foreach (var (time, value) in ring.Since(seconds, slowest: what == LookColor.FrameTime))
                yield return (time, Math.Min(100, value * scale));
            yield break;
        }
        int kind = KindOf(what);
        if (kind < 0)
            yield break;
        for (int n = _count; n > 0; n--)
        {
            int i = (_next - n + Size) % Size;
            if (Latest - _times[i] <= seconds * 1000L)
                yield return (_times[i], _values[i * Kinds + kind] * scale);
        }
    }

    /// <summary>The latest value, or NaN.</summary>
    public float Now(LookColor what)
    {
        float value = float.NaN;
        foreach (var sample in Since(what, 5))
            value = sample.Value;
        return value;
    }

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

    /// <summary>One series of values that come often.</summary>
    private sealed class Ring
    {
        private const int MostPoints = 240; // more than a small graph has pixels for

        private readonly long[] _times;
        private readonly float[] _values;
        private int _next, _count;

        public long Latest { get; private set; }

        public Ring(int size) => (_times, _values) = (new long[size], new float[size]);

        public void Add(long time, float value)
        {
            Latest = _times[_next] = time;
            _values[_next] = value;
            _next = (_next + 1) % _times.Length;
            _count = Math.Min(_count + 1, _times.Length);
        }

        public float Highest
        {
            get
            {
                float highest = 0;
                for (int i = 0; i < _count; i++)
                {
                    if (_values[i] > highest) // never for NaN
                        highest = _values[i];
                }
                return highest;
            }
        }

        /// <summary>The values of the last seconds; several as one where there are many: the largest, or their average.</summary>
        public IEnumerable<(long Time, float Value)> Since(int seconds, bool slowest)
        {
            // By the clock, so each point stays the same while the graph moves.
            long step = seconds * 1000L / MostPoints, part = -1, last = 0;
            float value = float.NaN, sum = 0;
            int values = 0;
            for (int n = _count; n > 0; n--)
            {
                int i = (_next - n + _times.Length) % _times.Length;
                if (Latest - _times[i] > seconds * 1000L)
                    continue;
                long its = step > 0 ? _times[i] / step : _times[i];
                if (its != part && part != -1)
                {
                    yield return (last, value);
                    (value, sum, values) = (float.NaN, 0, 0);
                }
                (part, last) = (its, _times[i]);
                if (!float.IsNaN(_values[i]))
                {
                    (sum, values) = (sum + _values[i], values + 1);
                    value = slowest ? float.IsNaN(value) ? _values[i] : Math.Max(value, _values[i]) : sum / values;
                }
            }
            if (part != -1)
                yield return (last, value);
        }
    }
}
