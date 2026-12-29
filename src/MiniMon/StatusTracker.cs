namespace MiniMon;

/// <summary>
/// Sums up the whole PC in one <see cref="Status"/>: the worst of its loads, temperatures and memory
/// use. Loads are averaged over about ten seconds, and a new message must hold for a few readings, so
/// a short spike doesn't change it; a warning shows at once. A reading with nothing in it says nothing,
/// good or bad: the message stays as it is.
/// </summary>
internal sealed class StatusTracker
{
    private const float Share = 0.3f; // of the newest reading (every 2 s) in the average

    private const int Holds = 3; // readings

    private float? _gpuLoad, _cpuLoad;
    private Status _shown, _next;
    private int _times;

    /// <param name="overheated">A component is overheating (see <see cref="OverheatTracker"/>).</param>
    public Status Update(Readings r, bool overheated)
    {
        if (Judge(r, overheated) is not Status now)
            return _shown;
        _times = now == _next ? _times + 1 : 1;
        _next = now;
        if (_shown == Status.None || now == Status.Warning || _times >= Holds)
            _shown = now;
        return _shown;
    }

    /// <returns>Null if there's nothing to judge by: the sensors couldn't be read at all.</returns>
    private Status? Judge(Readings r, bool overheated)
    {
        _gpuLoad = Average(_gpuLoad, r.GpuLoad);
        _cpuLoad = Average(_cpuLoad, r.CpuLoad);
        if (overheated)
            return Status.Warning;
        if ((_gpuLoad ?? _cpuLoad ?? r.GpuTemp ?? r.CpuTemp ?? r.RamTemp ?? r.VramLoad ?? r.RamLoad) is null)
            return null;

        float load = Math.Max(_gpuLoad ?? 0, _cpuLoad ?? 0);
        float temp = Math.Max(r.GpuTemp ?? 0, Math.Max(r.CpuTemp ?? 0, r.RamTemp ?? 0));
        float memory = Math.Max(r.VramLoad ?? 0, r.RamLoad ?? 0);
        return load >= 80 || temp >= 80 || memory >= 90 ? Status.Heavy
            : load >= 50 || temp >= 70 || memory >= 75 ? Status.Medium
            : Status.Optimal;
    }

    private static float? Average(float? average, float? now) =>
        now is not float n ? null : average is float a ? a + (n - a) * Share : n;
}
