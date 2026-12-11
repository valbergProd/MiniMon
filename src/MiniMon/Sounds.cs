using System.Media;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>Sounds to play: some that come with MiniMon, made here from nothing, and the user's own, copied to %APPDATA%\MiniMon\sounds.</summary>
internal static class Sounds
{
    private const int Rate = 44_100;

    /// <summary>A sound is how far out the loudspeaker is (-1 to 1) at each moment (s), and how long it lasts (s).</summary>
    private static readonly (string Name, double Length, Func<double, double> Wave)[] Made =
    {
        ("Ping", 0.6, t => Sine(1320, t) * Fade(t, 7)),
        ("Chime", 1.3, t => Note(t, 0, 880, 4) + Note(t, 0.13, 1108.7, 4) + Note(t, 0.26, 1318.5, 4)),
        ("Blip", 0.18, t => Soft(t < 0.08 ? 660 : 990, t) * 0.7),
        ("Coin", 0.5, t => t < 0.08 ? Soft(987.8, t) * 0.7 : Soft(1318.5, t) * 0.7 * Fade(t - 0.08, 6)),
        ("Bell", 1.8, t => (Sine(523, t) * Fade(t, 2) + 0.6 * Sine(1046, t) * Fade(t, 3) + 0.5 * Sine(1255, t) * Fade(t, 3.6) + 0.35 * Sine(1569, t) * Fade(t, 4.5) + 0.25 * Sine(2354, t) * Fade(t, 6)) * 0.5),
        ("Sonar", 1.6, t => Sine(740, t) * Fade(t, 4) + (t > 0.55 ? 0.35 * Sine(740, t) * Fade(t - 0.55, 4) : 0)),
        ("Bubble", 0.25, t => Sine(1, 420 * t + 1500 * t * t) * Math.Sin(Math.PI * t / 0.25)),
        ("Level up", 0.75, t => Note(t, 0, 523.3, 7) + Note(t, 0.1, 659.3, 7) + Note(t, 0.2, 784, 7) + Note(t, 0.3, 1046.5, 5)),
        ("Power down", 0.8, t => Soft(1, 880 * t - 480 * t * t) * 0.6 * (1 - t / 0.8)),
        ("Laser", 0.3, t => Soft(1, 1900 * t - 2700 * t * t) * 0.6 * Fade(t, 6)),
        ("Geiger", 1.2, t => Math.Sin(t * 91) + Math.Sin(t * 57 + 1) + Math.Sin(t * 23 + 2) > 1.9 ? Scatter(t) * 0.8 : 0),
        ("Alarm", 1.4, t => Soft((int)(t / 0.175) % 2 == 0 ? 880 : 660, t) * 0.8),
        ("Siren", 2.2, t => Soft(1, 800 * t - 250 / (2 * Math.PI * 0.9) * Math.Cos(2 * Math.PI * 0.9 * t)) * 0.8),
        ("Red alert", 1.8, t => Soft(1, 500 * (t % 0.6) + 300 * (t % 0.6) * (t % 0.6)) * 0.8),
    };

    private static double Sine(double hertz, double t) => Math.Sin(2 * Math.PI * hertz * t);
    private static double Soft(double hertz, double t) => Math.Tanh(2.2 * Sine(hertz, t)); // between a sine and a square
    private static double Fade(double t, double speed) => t < 0 ? 0 : Math.Exp(-speed * t);
    private static double Note(double t, double from, double hertz, double speed) => t < from ? 0 : 0.45 * Sine(hertz, t - from) * Fade(t - from, speed);
    private static double Scatter(double t) => Math.Sin(t * 12_345.678) * Math.Sin(t * 7_654.321);

    /// <summary>The names of those that come with MiniMon.</summary>
    public static IEnumerable<string> Standard => Made.Select(s => s.Name);

    private static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniMon", "sounds");

    /// <summary>The file names of the user's own.</summary>
    public static IEnumerable<string> Own
    {
        get
        {
            try { return Directory.GetFiles(Folder).Select(f => Path.GetFileName(f)!).Where(IsSound).Order(StringComparer.CurrentCultureIgnoreCase).ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); } // none yet
        }
    }

    public const string FileTypes = "Sounds (*.wav;*.mp3;*.wma)|*.wav;*.mp3;*.wma";

    private static bool IsSound(string file) => Path.GetExtension(file).ToLowerInvariant() is ".wav" or ".mp3" or ".wma";

    /// <summary>Copies a sound file to the user's own sounds.</summary>
    /// <returns>Its name there.</returns>
    public static string Import(string file)
    {
        string name = Path.GetFileName(file), copy = Path.Combine(Folder, name);
        if (!IsSound(name))
            throw new IOException("It isn't a sound file MiniMon can play.");
        if (new FileInfo(file).Length > 20_000_000)
            throw new IOException("It's larger than 20 MB.");
        Directory.CreateDirectory(Folder);
        if (!string.Equals(Path.GetFullPath(file), copy, StringComparison.OrdinalIgnoreCase))
            File.Copy(file, copy, overwrite: true);
        return name;
    }

    private static SoundPlayer? _player; // kept: it plays from its own memory

    /// <summary>Plays a sound; a new one cuts off the last.</summary>
    /// <param name="volume">In percent.</param>
    public static void Play(string name, int volume)
    {
        if (name.Length == 0 || volume <= 0)
            return;
        if (Find(name, volume) is byte[] made)
        {
            _player?.Dispose();
            _player = new SoundPlayer(new MemoryStream(made));
            try { _player.Play(); }
            catch (Exception e) when (e is InvalidOperationException or IOException) { /* no sound card */ }
            return;
        }
        string file = Path.Combine(Folder, Path.GetFileName(name));
        if (!File.Exists(file))
            return;
        _ = mciSendString("close MiniMonAlert", IntPtr.Zero, 0, IntPtr.Zero);
        if (mciSendString($"open \"{file}\" type mpegvideo alias MiniMonAlert", IntPtr.Zero, 0, IntPtr.Zero) != 0)
            return;
        _ = mciSendString($"setaudio MiniMonAlert volume to {volume * 10}", IntPtr.Zero, 0, IntPtr.Zero);
        _ = mciSendString("play MiniMonAlert", IntPtr.Zero, 0, IntPtr.Zero);
    }

    /// <summary>One of MiniMon's own sounds as a WAV file, or null if it isn't one.</summary>
    public static byte[]? Find(string name, int volume) =>
        Array.Find(Made, s => s.Name == name) is { Name: not null } made ? WavOf(made.Length, made.Wave, volume / 100.0) : null;

    /// <summary>16 bits, mono.</summary>
    private static byte[] WavOf(double length, Func<double, double> wave, double volume)
    {
        int count = (int)(length * Rate);
        var file = new MemoryStream(44 + 2 * count);
        using var w = new BinaryWriter(file, System.Text.Encoding.ASCII, leaveOpen: true);
        w.Write("RIFF"u8);
        w.Write(36 + 2 * count);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(Rate);
        w.Write(2 * Rate);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(2 * count);
        for (int i = 0; i < count; i++)
        {
            double t = i / (double)Rate, edge = Math.Min(1, Math.Min(t, length - t) / 0.006); // no click at either end
            w.Write((short)(Math.Clamp(wave(t) * edge * volume * 0.8, -1, 1) * short.MaxValue));
        }
        w.Flush();
        return file.ToArray();
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendString(string command, IntPtr answer, int length, IntPtr window);
}

/// <summary>What there can be a sound for.</summary>
internal enum Alert { Gpu, Ram, Cpu, StatusOptimal, StatusMedium, StatusHeavy, StatusWarning }

/// <summary>An alert's sound, "" for none, and for a component the temperature (°C) it's played above.</summary>
internal readonly record struct AlertSound(string Sound, int Above)
{
    public const int Lowest = 30, Highest = 120;

    public static AlertSound DefaultOf(Alert alert) => new("", alert == Alert.Ram ? 70 : 85);
}

/// <summary>Decides when to play which: when a component gets too hot, and when the status changes.</summary>
internal sealed class SoundAlerts
{
    private const int Cooler = 3; // this many degrees below its limit a component is no longer too hot
    private const long RepeatMs = 60_000;

    private readonly AppSettings _settings;
    private readonly Action<string, int> _play;
    private readonly bool[] _hot = new bool[3];
    private Status _status;
    private long _next; // when to repeat

    /// <param name="play">Plays a sound, at a volume.</param>
    public SoundAlerts(AppSettings settings, Action<string, int> play) => (_settings, _play) = (settings, play);

    /// <param name="now">The time, ms.</param>
    public void Update(Readings r, Status status, long now)
    {
        Alert? alert = null;
        // The status first: if a component gets too hot at the same time, its sound is the one to hear.
        if (status != _status)
        {
            if (_status != Status.None && status != Status.None)
                alert = Sounding(Alert.StatusOptimal + (status - Status.Optimal));
            _status = status;
        }
        bool repeat = _settings.SoundRepeat && now >= _next;
        foreach (var (component, temperature) in new[] { (Alert.Ram, r.RamTemp), (Alert.Cpu, r.CpuTemp), (Alert.Gpu, r.GpuTemp) })
        {
            int i = (int)component, limit = _settings.SoundOf(component).Above;
            bool before = _hot[i];
            if (temperature is float t)
                _hot[i] = t > limit || before && t > limit - Cooler;
            if (_hot[i] && (!before || repeat))
                alert = Sounding(component) ?? alert;
        }
        if (alert is not Alert play || !_settings.SoundsOn)
            return;
        _next = now + RepeatMs;
        _play(_settings.SoundOf(play).Sound, _settings.SoundVolume);
    }

    private Alert? Sounding(Alert alert) => _settings.SoundOf(alert).Sound.Length > 0 ? alert : null;
}
