namespace MiniMon;

/// <summary>
/// How a value is written: with how many decimals, and which unit (Settings → Appearance, on the
/// value's own page). Each kind of value has some formats to choose from; the first is the standard one.
/// </summary>
internal static class ValueFormat
{
    private static readonly Func<float, string>[] Temperatures =
    {
        c => $"{Degrees(c):0}°{Unit}",
        c => $"{Degrees(c):0.0}°{Unit}",
        c => $"{Degrees(c):0}°",
        c => $"{Degrees(c):0.0}°",
        c => $"{Degrees(c):0} {Unit}",
        c => $"{Degrees(c):0.0} {Unit}",
        c => $"{Degrees(c):0}",
    };

    private static readonly Func<float, string>[] Tops =
    {
        c => $"({Degrees(c):0}°{Unit} top)",
        c => $"({Degrees(c):0}° top)",
        c => $"({Degrees(c):0}°)",
        c => $"top {Degrees(c):0}°{Unit}",
        c => $"top {Degrees(c):0}°",
        c => $"▲ {Degrees(c):0}°{Unit}",
        c => $"▲ {Degrees(c):0}°",
        c => $"{Degrees(c):0}°{Unit}",
    };

    private static readonly Func<float, string>[] Loads =
    {
        p => $"{p:0}%",
        p => $"{p:0.0}%",
        p => $"{p:0} %",
        p => $"{p:0}",
    };

    // Used and total, GB, and how much that is in percent.
    private static readonly Func<double, double, float, string>[] Memories =
    {
        (u, t, p) => $"{u:0.0} / {t:0.0} GB ({p:0}%)",
        (u, t, _) => $"{u:0.0} / {t:0.0} GB",
        (u, t, _) => $"{u:0.0} / {t:0} GB",
        (u, t, _) => $"{u:0} / {t:0} GB",
        (u, _, p) => $"{u:0.0} GB ({p:0}%)",
        (u, _, _) => $"{u:0.0} GB",
        (u, _, _) => $"{u:0} GB",
        (_, _, p) => $"{p:0}%",
    };

    // Free GB, and how much that is in percent.
    private static readonly Func<double, float, string>[] Frees =
    {
        (f, _) => $"{f:0.0} GB free",
        (f, _) => $"{f:0} GB free",
        (f, _) => $"{f:0.0} GB",
        (f, _) => $"{f:0} GB",
        (_, p) => $"{p:0}% free",
        (_, p) => $"{p:0}%",
    };

    private static readonly Func<float, string>[] FrameRates =
    {
        f => $"{f:0} FPS",
        f => $"{f:0} fps",
        f => $"{f:0.0} FPS",
        f => $"{f:0}",
    };

    private static float Degrees(float celsius) => View.Fahrenheit ? celsius * 9 / 5 + 32 : celsius;
    private static string Unit => View.Fahrenheit ? "F" : "C";

    private static T Of<T>(T[] formats, int format) => formats[format >= 0 && format < formats.Length ? format : 0];

    public static string Temperature(float celsius, int format) => Of(Temperatures, format)(celsius);
    public static string Top(float celsius, int format) => Of(Tops, format)(celsius);
    public static string Load(float percent, int format) => Of(Loads, format)(percent);
    public static string Memory(double usedGB, double totalGB, float percent, int format) => Of(Memories, format)(usedGB, totalGB, percent);
    public static string Free(double freeGB, float freePercent, int format) => Of(Frees, format)(freeGB, freePercent);
    public static string FrameRate(float fps, int format) => Of(FrameRates, format)(fps);

    /// <summary>Whether a frame rate that isn't known has its unit after the dash.</summary>
    public static string NoFrameRate(int format) => Of(FrameRates, format)(0) is var zero && zero.IndexOf(' ') is >= 0 and var at ? View.Missing + zero[at..] : View.Missing;

    /// <summary>The formats for something, each as an example; none if it has none.</summary>
    public static string[] Examples(LookColor what) => what switch
    {
        LookColor.GpuTemp or LookColor.RamTemp or LookColor.CpuTemp => Temperatures.Select(f => f(68.4f)).ToArray(),
        LookColor.TopTemp => Tops.Select(f => f(71)).ToArray(),
        LookColor.GpuLoad or LookColor.CpuLoad => Loads.Select(f => f(45.2f)).ToArray(),
        LookColor.GpuMemory or LookColor.RamMemory => Memories.Select(f => f(16.2, 31.9, 51)).ToArray(),
        LookColor.GpuFree or LookColor.RamFree => Frees.Select(f => f(15.7, 49)).ToArray(),
        LookColor.Fps => FrameRates.Select(f => f(143.8f)).ToArray(),
        _ when Extras.Of(what) is Extra extra => Enumerable.Range(0, Extras.Formats)
            .Select(f => Extras.Text(extra, extra.IsTemperature ? 68 : extra.Full * 0.72f, f)).ToArray(),
        _ => Array.Empty<string>(),
    };

    /// <summary>The widest text something can have in a format.</summary>
    /// <param name="largeMemory">Memory may be 100 GB or more.</param>
    public static string Widest(LookColor what, int format, bool largeMemory) => what switch
    {
        // A °C is at least as wide as a °F, and no temperature has more digits in either.
        LookColor.GpuTemp or LookColor.RamTemp or LookColor.CpuTemp => InCelsius(() => Temperature(100, format)),
        LookColor.TopTemp => InCelsius(() => Top(100, format)),
        LookColor.GpuLoad or LookColor.CpuLoad => Load(100, format),
        LookColor.GpuMemory or LookColor.RamMemory => largeMemory ? Memory(999.9, 999.9, 100, format) : Memory(99.4, 99.4, 100, format),
        LookColor.GpuFree or LookColor.RamFree => Free(largeMemory ? 999.4 : 99.4, 100, format),
        _ when Extras.Of(what) is Extra { IsTemperature: true } temperature => InCelsius(() => Extras.Text(temperature, temperature.Widest, format)),
        _ when Extras.Of(what) is Extra extra => Extras.Text(extra, extra.Widest, format),
        _ => FrameRate(999, format),
    };

    private static string InCelsius(Func<string> text) => text().Replace('F', 'C');
}
