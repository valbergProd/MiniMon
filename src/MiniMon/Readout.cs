namespace MiniMon;

/// <summary>What a value's color means; the active <see cref="Palette"/> turns it into a color.</summary>
internal enum Tone { Normal, Cool, Warm, Hot, Missing, Peak }

/// <summary>A displayed value and its tone.</summary>
internal readonly record struct Display(string Text, Tone Tone)
{
    public static readonly Display Blank = new("", Tone.Normal);
}

/// <summary>Everything in the readout; compared as a whole so the window only repaints on a visible change.</summary>
internal readonly record struct View(
    Display GpuTemp, Display GpuPeak, Display GpuLoad, Display GpuMemory, Display GpuFree,
    Display CpuTemp, Display CpuPeak, Display CpuLoad,
    Display RamTemp, Display RamPeak, Display RamMemory, Display RamFree,
    Display Fps)
{
    /// <summary>Shown for a supported reading that is unavailable; never a made-up zero.</summary>
    public const string Missing = "—";

    private static readonly Display M = new(Missing, Tone.Missing);
    private static readonly Display B = Display.Blank;
    public static readonly View Empty = new(M, B, M, M, M, M, B, M, M, B, M, M, B);

    public static View From(Readings r, Peaks p) => new(
        GpuTemp: Value(r.GpuTemp, "°C"),
        GpuPeak: Peak(p.Gpu),
        GpuLoad: Value(r.GpuLoad, "%"),
        GpuMemory: Memory(r.VramUsedMB, r.VramTotalMB, r.VramLoad),
        GpuFree: Free(r.VramUsedMB, r.VramTotalMB, r.VramLoad),
        CpuTemp: Value(r.CpuTemp, "°C"),
        CpuPeak: Peak(p.Cpu),
        CpuLoad: Value(r.CpuLoad, "%"),
        RamTemp: Value(r.RamTemp, "°C"),
        RamPeak: Peak(p.Ram),
        RamMemory: Memory(r.RamUsedMB, r.RamTotalMB, r.RamLoad),
        RamFree: Free(r.RamUsedMB, r.RamTotalMB, r.RamLoad),
        Fps: B); // filled in by the window, which tracks the app in front

    /// <summary>"144 FPS" for the app in front, or "— FPS" when it isn't drawing frames or FPS can't be read.</summary>
    public static Display FpsOf(float? fps) =>
        fps is float f ? new Display($"{(int)MathF.Round(f)} FPS", Tone.Normal) : new Display($"{Missing} FPS", Tone.Missing);

    /// <summary>Same thresholds for °C and %: under 50 green, 50–80 yellow, over 80 red.</summary>
    private static Display Value(float? value, string unit)
    {
        if (value is not float v)
            return M;
        int rounded = (int)MathF.Round(v); // classify the number actually shown
        return new Display($"{rounded}{unit}", Threshold(rounded));
    }

    /// <summary>"(91°C top)": highest temperature in the last 24 h; blank until there is one.</summary>
    private static Display Peak(float? peak) =>
        peak is float v ? new Display($"({(int)MathF.Round(v)}°C top)", Tone.Peak) : B;

    /// <summary>"used / total GB (percent)", colored by how full it is.</summary>
    private static Display Memory(double? usedMB, double? totalMB, float? percent)
    {
        if (usedMB is not double used || totalMB is not double total || percent is not float p)
            return M;
        int rounded = (int)MathF.Round(p);
        return new Display($"{used / 1024:0.0} / {total / 1024:0.0} GB ({rounded}%)", Threshold(rounded));
    }

    /// <summary>
    /// "12.0 GB free": total minus used, from the same reading as the memory cell so the numbers add
    /// up, and colored the same way (it turns red as memory runs out).
    /// </summary>
    private static Display Free(double? usedMB, double? totalMB, float? percent)
    {
        if (usedMB is not double used || totalMB is not double total || percent is not float p)
            return M;
        double free = Math.Max(0, total - used);
        return new Display($"{free / 1024:0.0} GB free", Threshold((int)MathF.Round(p)));
    }

    private static Tone Threshold(int value) => value < 50 ? Tone.Cool : value <= 80 ? Tone.Warm : Tone.Hot;
}

/// <summary>Colors for one design: the window background, the three row labels, and each <see cref="Tone"/>.</summary>
internal sealed record Palette(
    Color Background, Color Gpu, Color Cpu, Color Ram,
    Color Normal, Color Cool, Color Warm, Color Hot, Color Missing, Color Peak)
{
    /// <summary>Classic gray: the label colors come from the 16-color palette; values keep the thresholds.</summary>
    public static readonly Palette Classic = new(
        Background: Color.FromArgb(0xC0, 0xC0, 0xC0),
        Gpu: Color.FromArgb(0x00, 0x00, 0x80),   // navy
        Cpu: Color.FromArgb(0x80, 0x00, 0x80),   // purple
        Ram: Color.FromArgb(0x00, 0x6A, 0x6A),   // teal
        Normal: Color.Black,
        Cool: Color.FromArgb(0x00, 0x80, 0x00),
        Warm: Color.FromArgb(0xA8, 0x84, 0x00),  // dark gold: pure yellow is unreadable on #C0C0C0
        Hot: Color.FromArgb(0xC0, 0x00, 0x00),
        Missing: Color.Black,
        Peak: Color.FromArgb(0x50, 0x50, 0x50)); // dark gray

    /// <summary>Minimal dark: the same hues lightened so they read on near-black.</summary>
    public static readonly Palette Dark = new(
        Background: Color.FromArgb(0x1C, 0x1C, 0x1E),
        Gpu: Color.FromArgb(0x7A, 0xA8, 0xFF),
        Cpu: Color.FromArgb(0xD0, 0x8C, 0xE0),
        Ram: Color.FromArgb(0x4F, 0xC8, 0xB8),
        Normal: Color.FromArgb(0xE6, 0xE6, 0xE6),
        Cool: Color.FromArgb(0x6B, 0xD3, 0x6B),
        Warm: Color.FromArgb(0xE8, 0xC1, 0x5A),
        Hot: Color.FromArgb(0xFF, 0x6B, 0x6B),
        Missing: Color.FromArgb(0x9A, 0x9A, 0x9A),
        Peak: Color.FromArgb(0x80, 0x80, 0x80)); // dark gray, still readable on the dark background

    public Color Of(Tone tone) => tone switch
    {
        Tone.Cool => Cool,
        Tone.Warm => Warm,
        Tone.Hot => Hot,
        Tone.Missing => Missing,
        Tone.Peak => Peak,
        _ => Normal,
    };
}

/// <summary>
/// The three-row table (GPU, RAM, CPU; columns temperature, peak, load, memory, free memory; FPS in
/// the CPU row's memory column when shown) with fixed,
/// right-aligned columns. Column widths are measured from the widest text each column can hold, in
/// the actual font at the actual scale, so values never shift as they change and always fit at any
/// display scaling.
/// </summary>
internal sealed class Readout : IDisposable
{
    // Widest text per column. Tahoma digits share one width, so these cover every reading.
    private const string WidestTemp = "100°C";
    private const string WidestPeak = "(100°C top)";
    private const string WidestLoad = "100%";
    private const string WidestMemory = "999.9 / 999.9 GB (100%)";
    private const string WidestFree = "999.9 GB free";

    private static readonly string[] Labels = { "GPU", "RAM", "CPU" };

    private const TextFormatFlags Left = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
    private const TextFormatFlags Right = TextFormatFlags.Right | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

    private readonly Font _font;
    private readonly int _tempLeft, _tempRight, _peakLeft, _peakRight, _loadLeft, _loadRight,
                         _memoryLeft, _memoryRight, _freeLeft, _freeRight, _rowHeight;

    public Size Size { get; }

    public Readout(float scale)
    {
        int S(int px) => (int)Math.Round(px * scale);

        // Tahoma is the Windows 98/2000 UI font; 12px bold reads well on the gray.
        _font = new Font("Tahoma", 12f * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        int Measure(string s) => TextRenderer.MeasureText(s, _font, Size.Empty, TextFormatFlags.NoPadding).Width;

        int gap = S(14);
        int labelWidth = Labels.Max(Measure);
        _tempLeft = labelWidth + gap;
        _tempRight = _tempLeft + Measure(WidestTemp);
        _peakLeft = _tempRight + S(6); // the peak belongs to the temperature: a small gap
        _peakRight = _peakLeft + Measure(WidestPeak);
        _loadLeft = _peakRight + gap;
        _loadRight = _loadLeft + Measure(WidestLoad);
        _memoryLeft = _loadRight + gap;
        _memoryRight = _memoryLeft + Measure(WidestMemory);
        _freeLeft = _memoryRight + gap;
        _freeRight = _freeLeft + Measure(WidestFree);
        _rowHeight = _font.Height + S(5);
        Size = new Size(_freeRight, _rowHeight * Labels.Length - S(5));
    }

    /// <summary>Draws the table with its top-left corner at <paramref name="origin"/>, without a background.</summary>
    public void Paint(Graphics g, Point origin, View v, Palette palette)
    {
        var rows = new[]
        {
            (palette.Gpu, v.GpuTemp, v.GpuPeak, v.GpuLoad, v.GpuMemory, v.GpuFree),
            (palette.Ram, v.RamTemp, v.RamPeak, Display.Blank, v.RamMemory, v.RamFree),
            (palette.Cpu, v.CpuTemp, v.CpuPeak, v.CpuLoad, v.Fps, Display.Blank),
        };
        for (int i = 0; i < rows.Length; i++)
        {
            int y = origin.Y + i * _rowHeight;
            var (labelColor, temp, peak, load, memory, free) = rows[i];
            TextRenderer.DrawText(g, Labels[i], _font, new Point(origin.X, y), labelColor, Left);
            Cell(g, temp, palette, origin.X + _tempLeft, origin.X + _tempRight, y);
            Cell(g, peak, palette, origin.X + _peakLeft, origin.X + _peakRight, y);
            Cell(g, load, palette, origin.X + _loadLeft, origin.X + _loadRight, y);
            Cell(g, memory, palette, origin.X + _memoryLeft, origin.X + _memoryRight, y);
            Cell(g, free, palette, origin.X + _freeLeft, origin.X + _freeRight, y);
        }
    }

    private void Cell(Graphics g, Display d, Palette palette, int left, int right, int y)
    {
        if (d.Text.Length > 0)
            TextRenderer.DrawText(g, d.Text, _font, Rectangle.FromLTRB(left, y, right, y + _font.Height), palette.Of(d.Tone), Right);
    }

    public void Dispose() => _font.Dispose();
}
