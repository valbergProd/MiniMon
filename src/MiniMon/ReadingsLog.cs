using System.Globalization;
using System.Text;
using Microsoft.Win32;

namespace MiniMon;

/// <summary>
/// Writes the readings to a file while logging is on: a table (CSV) that opens straight in Excel, with
/// a row every <see cref="IntervalSeconds"/> seconds, the average of the readings since the last one.
/// Each row is on disk at once, so nothing is lost if the PC crashes, which may be what's being logged.
/// </summary>
internal sealed class ReadingsLog : IDisposable
{
    /// <summary>Often enough to see what a game or a fan does, and still under 1 MB for a whole day.</summary>
    public const int IntervalSeconds = 5;

    private readonly StreamWriter _file;
    private readonly string _between, _point;
    private readonly bool _fahrenheit = View.Fahrenheit;
    private const int Standard = 8; // columns there always are
    private readonly Extra[] _extras;
    private readonly double[] _sums;
    private readonly int[] _counts;
    private long _nextRow;

    public string FileName { get; }
    public DateTime Started { get; } = DateTime.Now;
    public int Rows { get; private set; }

    public static string StandardFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MiniMon logs");

    /// <param name="extras">The extra values to have columns for.</param>
    /// <exception cref="IOException">The file can't be made.</exception>
    public ReadingsLog(string folder, Reading extras)
    {
        _extras = Extras.All.Where(e => (extras & e.Flag) != 0).ToArray();
        (_sums, _counts) = (new double[Standard + _extras.Length], new int[Standard + _extras.Length]);
        Directory.CreateDirectory(folder);
        FileName = Path.Combine(folder, $"MiniMon {Started:yyyy-MM-dd HH.mm.ss}.csv");
        // The PC's own signs between columns and for decimals, as Excel expects (MiniMon itself knows no cultures).
        const string international = @"HKEY_CURRENT_USER\Control Panel\International";
        _point = Registry.GetValue(international, "sDecimal", null) is string { Length: 1 } point ? point : ".";
        _between = Registry.GetValue(international, "sList", null) is string { Length: 1 } between && between != _point ? between : _point == "," ? ";" : ",";
        _file = new StreamWriter(new FileStream(FileName, FileMode.CreateNew, FileAccess.Write, FileShare.Read), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        string degrees = _fahrenheit ? "°F" : "°C";
        // The unit is what's after the number, as in "312 W".
        string Title(Extra e) => $"{e.Name.Replace(",", "")} {(e.IsTemperature ? degrees : e.Value(1).TrimStart("0123456789. ".ToCharArray()))}";
        _file.WriteLine(string.Join(_between, _extras.Select(Title).Prepend(string.Join(_between, "Time", $"GPU {degrees}", "GPU load %", "VRAM used GB", $"CPU {degrees}", "CPU load %", $"RAM {degrees}", "RAM used GB", "FPS"))));
        _file.Flush();
        _nextRow = Environment.TickCount64 + IntervalSeconds * 1000;
    }

    public void Add(Readings r, float? fps, float? lowFps, float? frameTime)
    {
        void Count(int column, double? value)
        {
            if (value is not double v || double.IsNaN(v))
                return;
            _sums[column] += v;
            _counts[column]++;
        }
        double? Degrees(float? celsius) => _fahrenheit ? celsius * 9.0 / 5 + 32 : celsius;
        Count(0, Degrees(r.GpuTemp));
        Count(1, r.GpuLoad);
        Count(2, r.VramUsedMB / 1024);
        Count(3, Degrees(r.CpuTemp));
        Count(4, r.CpuLoad);
        Count(5, Degrees(r.RamTemp));
        Count(6, r.RamUsedMB / 1024);
        Count(7, fps);
        for (int i = 0; i < _extras.Length; i++)
        {
            var extra = _extras[i];
            float? value = extra.What == LookColor.LowFps ? lowFps : extra.What == LookColor.FrameTime ? frameTime : extra.Read?.Invoke(r.Extra);
            Count(Standard + i, extra.IsTemperature ? Degrees(value) : value);
        }

        long now = Environment.TickCount64;
        if (now < _nextRow)
            return;
        _nextRow = now - _nextRow > 60_000 ? now + IntervalSeconds * 1000 : _nextRow + IntervalSeconds * 1000; // the PC slept: not all the rows it missed
        Write();
    }

    private void Write()
    {
        if (_counts.All(n => n == 0))
            return;
        var row = new List<string> { DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) };
        for (int i = 0; i < _sums.Length; i++)
        {
            row.Add(_counts[i] == 0 ? "" : (_sums[i] / _counts[i]).ToString("0.0", CultureInfo.InvariantCulture).Replace(".", _point));
            (_sums[i], _counts[i]) = (0, 0);
        }
        try
        {
            _file.WriteLine(string.Join(_between, row));
            _file.Flush();
            Rows++;
        }
        catch (IOException) { /* the disk is full, or gone: what's written stays */ }
    }

    public void Dispose()
    {
        Write();
        try { _file.Dispose(); }
        catch (IOException) { /* as above */ }
    }
}
