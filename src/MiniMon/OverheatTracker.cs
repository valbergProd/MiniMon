namespace MiniMon;

/// <summary>A component above the overheat limit, with its current temperature.</summary>
internal readonly record struct HotSpot(string Label, int Temp);

/// <summary>
/// Decides which components are overheating, with hysteresis: a component turns hot above 90 °C and
/// stays hot until it is under 88 °C, so a temperature hovering around 90 doesn't make the warning
/// flicker. Keeps the order in which components turned hot, so each new warning panel is placed
/// further out than the ones already showing. Not thread-safe: use from the sensor thread only.
/// </summary>
internal sealed class OverheatTracker
{
    public const float OnAbove = 90f;
    public const float OffBelow = 88f;

    private static readonly string[] Labels = { "gpu", "cpu", "ram" };
    private readonly List<int> _hot = new(); // indexes into Labels, in the order they turned hot

    public List<HotSpot> Update(Readings r)
    {
        float?[] temps = { r.GpuTemp, r.CpuTemp, r.RamTemp };
        for (int i = 0; i < temps.Length; i++)
        {
            bool hot = _hot.Contains(i);
            if (!hot && temps[i] > OnAbove)
                _hot.Add(i);
            else if (hot && (temps[i] is not float t || t < OffBelow))
                _hot.Remove(i); // cooled down, or the reading went away
        }
        return _hot.Select(i => new HotSpot(Labels[i], (int)MathF.Round(temps[i] ?? 0f))).ToList();
    }
}
