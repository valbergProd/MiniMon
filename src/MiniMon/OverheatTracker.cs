namespace MiniMon;

/// <summary>A component above the overheat limit, with its temperature.</summary>
/// <param name="Lost">There's no reading of it just now: the temperature is the last there was.</param>
/// <param name="Age">How many seconds ago that one was read.</param>
internal readonly record struct HotSpot(string Label, int Temp, bool Lost = false, int Age = 0)
{
    /// <summary>For a temperature that isn't read any more, how long ago it was, to show with it: "last" at first, then "20 s ago", "3 min ago", "2 h ago". Else "".</summary>
    public string Ago => !Lost ? "" : Age < 10 ? "last" : Age < 60 ? $"{Age / 10 * 10} s ago" : Age < 3600 ? $"{Age / 60} min ago" : $"{Age / 3600} h ago";
}

/// <summary>
/// Decides which components are overheating, with hysteresis: a component turns hot above 90 °C and
/// stays hot until it is under 88 °C, so a temperature hovering around 90 doesn't make the warning
/// flicker. A reading that goes missing is no cooler one: the component stays hot until a reading says
/// that it has cooled down. Keeps the order in which components turned hot, so each new warning panel
/// is placed further out than the ones already showing. Not thread-safe: use from the sensor thread only.
/// </summary>
internal sealed class OverheatTracker
{
    public const float OnAbove = 90f;
    public const float OffBelow = 88f;

    private static readonly string[] Labels = { "gpu", "cpu", "ram" };
    private readonly List<int> _hot = new(); // indexes into Labels, in the order they turned hot
    private readonly float[] _last = new float[Labels.Length]; // what each was when it was last read
    private readonly long[] _readAt = new long[Labels.Length]; // and when that was, ms

    /// <param name="now">The time, ms; the computer's own if left out.</param>
    public List<HotSpot> Update(Readings r, long? now = null)
    {
        long time = now ?? Environment.TickCount64;
        float?[] temps = { r.GpuTemp, r.CpuTemp, r.RamTemp };
        for (int i = 0; i < temps.Length; i++)
        {
            if (temps[i] is not float t)
                continue; // nothing was read, so nothing is known: what it was stays
            (_last[i], _readAt[i]) = (t, time);
            bool hot = _hot.Contains(i);
            if (!hot && t > OnAbove)
                _hot.Add(i);
            else if (hot && t < OffBelow)
                _hot.Remove(i);
        }
        return _hot.Select(i => new HotSpot(Labels[i], (int)MathF.Round(_last[i]), Lost: temps[i] is null, Age: (int)((time - _readAt[i]) / 1000))).ToList();
    }
}
