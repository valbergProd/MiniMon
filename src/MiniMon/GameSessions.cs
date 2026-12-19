using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace MiniMon;

/// <summary>How a game ran, from when it started until it was closed.</summary>
internal sealed record GameSession
{
    public DateTime Started { get; init; }
    public string Game { get; init; } = "";
    public int Seconds { get; init; }

    /// <summary>Frames per second on average, in the worst hundredth of the time, and in the worst second; null if they couldn't be counted.</summary>
    public float? AverageFps { get; init; }
    public float? LowFps { get; init; }
    public float? LowestFps { get; init; }

    /// <summary>The highest temperatures, °C, and the average loads.</summary>
    public float? GpuTemp { get; init; }
    public float? CpuTemp { get; init; }
    public float? GpuLoad { get; init; }
    public float? CpuLoad { get; init; }

    /// <summary>The most video memory in use, GB.</summary>
    public float? VramGB { get; init; }

    /// <summary>The graphics driver's version, and the user's own words.</summary>
    public string Driver { get; init; } = "";
    public string Note { get; init; } = "";

    /// <summary>How it went: seconds between the values, and the values (see <see cref="SessionCurve"/>). None before 1.8.</summary>
    public int CurveStep { get; init; }
    public string? FpsCurve { get; init; }
    public string? GpuTempCurve { get; init; }
    public string? CpuTempCurve { get; init; }
}

/// <summary>The recorded sessions, in %APPDATA%\MiniMon\sessions.json.</summary>
internal static class GameSessions
{
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniMon", "sessions.json");

    public static List<GameSession> Load()
    {
        try { return JsonSerializer.Deserialize<List<GameSession>>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public static void Save(IEnumerable<GameSession> sessions)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(sessions, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* not kept, then */ }
    }

    /// <summary>The installed driver of a graphics card: NVIDIA's own number for theirs ("566.36"), else Windows'.</summary>
    public static string DriverOf(string? gpu)
    {
        if (string.IsNullOrEmpty(gpu))
            return "";
        try
        {
            using var adapters = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            foreach (var name in adapters?.GetSubKeyNames().Where(n => n.All(char.IsAsciiDigit)) ?? Array.Empty<string>())
            {
                using var adapter = adapters!.OpenSubKey(name);
                if (adapter?.GetValue("DriverDesc") as string != gpu || adapter?.GetValue("DriverVersion") is not string version)
                    continue;
                var digits = string.Concat(version.Where(char.IsAsciiDigit));
                return gpu.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase) && digits.Length >= 5 ? $"{digits[^5..^2]}.{digits[^2..]}" : version;
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { /* not known, then */ }
        return "";
    }
}

/// <summary>Follows one game while it runs.</summary>
internal sealed class SessionRecorder : IDisposable
{
    /// <summary>A session that's shorter isn't kept, s: the game was started by mistake, or crashed at once.</summary>
    public const int Shortest = 60;

    private readonly IntPtr _process;
    private readonly DateTime _started = DateTime.Now;
    private readonly string _game;
    private readonly List<float> _fps = new(); // of each second
    private readonly float[] _highest = { float.NaN, float.NaN, float.NaN }; // GPU and CPU temperature, video memory
    private readonly double[] _sums = new double[2]; // GPU and CPU load
    private readonly int[] _counts = new int[2];
    private readonly CurveRecorder _curves = new();
    private long _nextFps;
    private int _skip = 5; // seconds of frames, while the game starts

    public int ProcessId { get; }

    public SessionRecorder(int pid, IntPtr process, string game) => (ProcessId, _process, _game) = (pid, process, game);

    /// <summary>The program a process runs, or null if Windows won't say.</summary>
    public static string? ProgramOf(int pid)
    {
        var process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (process == IntPtr.Zero)
            return null;
        var path = new StringBuilder(1024);
        int length = path.Capacity;
        bool known = QueryFullProcessImageName(process, 0, path, ref length);
        CloseHandle(process);
        return known ? path.ToString() : null;
    }

    /// <summary>What a program calls itself, or else its file name.</summary>
    public static string NameOf(string program)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(program);
            foreach (var name in new[] { info.ProductName, info.FileDescription })
            {
                if (name?.Trim() is { Length: > 1 and < 60 } good)
                    return good;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* its file name, then */ }
        return Path.GetFileNameWithoutExtension(program);
    }

    public static SessionRecorder? TryStart(int pid, string program)
    {
        var process = OpenProcess(0x1000, false, pid);
        return process == IntPtr.Zero ? null : new SessionRecorder(pid, process, NameOf(program));
    }

    public bool HasEnded => !GetExitCodeProcess(_process, out int code) || code != 259 /* STILL_ACTIVE */;

    public void Add(Readings r)
    {
        void Highest(int i, double? value)
        {
            if (value is double v && !(_highest[i] >= v))
                _highest[i] = (float)v;
        }
        void Average(int i, float? value)
        {
            if (value is not float v)
                return;
            _sums[i] += v;
            _counts[i]++;
        }
        Highest(0, r.GpuTemp);
        Highest(1, r.CpuTemp);
        Highest(2, r.VramUsedMB / 1024);
        Average(0, r.GpuLoad);
        Average(1, r.CpuLoad);
        _curves.AddTemperatures(Elapsed, r.GpuTemp, r.CpuTemp);
    }

    /// <summary>The game's frame rate over the last second. Only while it's in front: behind something else it may stand still.</summary>
    public void AddFps(float? fps)
    {
        long now = Environment.TickCount64;
        if (fps is not float f || f < 1 || now < _nextFps)
            return;
        _nextFps = now + 950; // one of each second
        if (_skip > 0)
            _skip--;
        else if (_fps.Count < 200_000)
        {
            _fps.Add(f);
            _curves.AddFps(Elapsed, f);
        }
    }

    private double Elapsed => (DateTime.Now - _started).TotalSeconds;

    /// <summary>What's been recorded.</summary>
    /// <param name="gpu">The graphics card.</param>
    public GameSession Finish(string? gpu)
    {
        var sorted = _fps.Order().ToList();
        float? Known(float value) => float.IsNaN(value) ? null : value;
        return new GameSession
        {
            Started = _started,
            Game = _game,
            Seconds = (int)(DateTime.Now - _started).TotalSeconds,
            AverageFps = sorted.Count > 0 ? sorted.Average() : null,
            LowFps = sorted.Count > 0 ? sorted.Take(Math.Max(1, sorted.Count / 100)).Average() : null,
            LowestFps = sorted.Count > 0 ? sorted[0] : null,
            GpuTemp = Known(_highest[0]),
            CpuTemp = Known(_highest[1]),
            VramGB = Known(_highest[2]),
            GpuLoad = _counts[0] > 0 ? (float)(_sums[0] / _counts[0]) : null,
            CpuLoad = _counts[1] > 0 ? (float)(_sums[1] / _counts[1]) : null,
            Driver = GameSessions.DriverOf(gpu),
            CurveStep = _curves.Step,
            FpsCurve = _curves.Fps,
            GpuTempCurve = _curves.GpuTemp,
            CpuTempCurve = _curves.CpuTemp,
        };
    }

    public void Dispose() => CloseHandle(_process);

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(int access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll")]
    private static extern bool GetExitCodeProcess(IntPtr process, out int code);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
}
