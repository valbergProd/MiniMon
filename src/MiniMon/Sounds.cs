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
        ("Doorbell", 1.6, t => Bell(t, 0, 659.3) + Bell(t, 0.5, 523.3)),
        ("Marimba", 1.1, t => Wood(t, 0, 523.3) + Wood(t, 0.12, 659.3) + Wood(t, 0.24, 784) + Wood(t, 0.42, 1046.5)),
        ("Harp", 1.6, t => new[] { 523.3, 587.3, 659.3, 784, 880, 1046.5, 1174.7, 1318.5 }.Select((hertz, i) => Note(t, i * 0.07, hertz, 3.5)).Sum() * 0.8),
        ("Knock knock", 0.9, t => Thud(t, 0, 170) + Thud(t, 0.16, 170) + Thud(t, 0.5, 150)),
        ("Gong", 3, t => (Sine(98, t) + 0.8 * Sine(147.3, t) + 0.6 * Sine(211, t) + 0.5 * Sine(293, t) * Fade(t, 1) + 0.4 * Sine(419, t) * Fade(t, 2)) * Fade(t, 1.3) * Math.Min(1, t * 25) * 0.4),
        ("Smoke detector", 1.5, t => t % 0.5 < 0.32 ? Soft(3100, t) * 0.6 : 0),
        ("Klaxon", 1.8, t => t % 0.9 < 0.72 ? Brass(t % 0.9 < 0.2 ? 220 * (t % 0.9) + 300 * (t % 0.9) * (t % 0.9) : 340 * (t % 0.9) - 12) * 0.8 : 0),
        ("Morse SOS", 2.4, t => "1010100011101110111000101010"[Math.Min(27, (int)(t / 0.085))] == '1' ? Sine(760, t) * 0.7 : 0),
        // Darker ones. They have overtones as well, or a small loudspeaker would play nothing of them.
        ("Deep drone", 2.8, t => (Soft(55, t) + Soft(55.7, t) + 0.6 * Soft(82.4, t) + 0.35 * Sine(116.5, t)) * 0.3 * Math.Sin(Math.PI * t / 2.8)),
        ("Funeral bell", 3.6, t => (0.5 * Sine(82.4, t) * Fade(t, 0.7) + Sine(164.8, t) * Fade(t, 1.1) + 0.8 * Sine(196, t) * Fade(t, 1.5) + 0.5 * Sine(247, t) * Fade(t, 2) + 0.5 * Sine(329.6, t) * Fade(t, 2.4) + 0.3 * Sine(494, t) * Fade(t, 4) + 0.15 * Sine(880, t) * Fade(t, 9)) * 0.36),
        ("Heartbeat", 2.1, t => Beat(t, 0) + 0.75 * Beat(t, 0.27) + Beat(t, 1) + 0.75 * Beat(t, 1.27)),
        ("Growl", 1.7, t => (Brass(58 * t - 5 * t * t) * (0.62 + 0.38 * Sine(27, t)) + 0.18 * Noise(Math.Floor(t * 900) / 900)) * Math.Min(1, t * 9) * Math.Min(1, (1.7 - t) * 2.2) * 0.85),
        ("Abyss", 3, t => (Soft(1, 130 * t - 16 * t * t) * 0.55 + Soft(1, 65 * t - 8 * t * t) * 0.4 + 0.3 * Sine(1, 195 * t - 24 * t * t)) * Math.Min(1, t * 4) * Fade(t, 0.55) * Math.Min(1, (3 - t) * 2)),
    };

    private static double Sine(double hertz, double t) => Math.Sin(2 * Math.PI * hertz * t);
    private static double Soft(double hertz, double t) => Math.Tanh(2.2 * Sine(hertz, t)); // between a sine and a square
    private static double Fade(double t, double speed) => t < 0 ? 0 : Math.Exp(-speed * t);
    private static double Note(double t, double from, double hertz, double speed) => t < from ? 0 : 0.45 * Sine(hertz, t - from) * Fade(t - from, speed);
    private static double Bell(double t, double from, double hertz) => t < from ? 0 : (Sine(hertz, t - from) + 0.4 * Sine(hertz * 2, t - from) * Fade(t - from, 2) + 0.25 * Sine(hertz * 3, t - from) * Fade(t - from, 4)) * Fade(t - from, 3) * 0.5;
    private static double Wood(double t, double from, double hertz) => t < from ? 0 : (Sine(hertz, t - from) * Fade(t - from, 9) + 0.5 * Sine(hertz * 3.93, t - from) * Fade(t - from, 30)) * 0.6;
    private static double Thud(double t, double from, double hertz) => t < from ? 0 : (Sine(1, hertz * (t - from) - 200 * (t - from) * (t - from)) * Fade(t - from, 22) + 0.3 * Noise(t) * Fade(t - from, 90)) * 0.9;
    /// <summary>A heart, from close by.</summary>
    private static double Beat(double t, double from) => t < from ? 0 : Math.Tanh(1.6 * Sine(1, 62 * (t - from) + 2.2 * (1 - Fade(t - from, 18)))) * Fade(t - from, 13) * Math.Min(1, (t - from) * 140);

    /// <summary>A buzzing tone, from how many waves have gone by.</summary>
    private static double Brass(double waves) => (Sine(1, waves) + 0.7 * Sine(2, waves) + 0.5 * Sine(3, waves) + 0.35 * Sine(4, waves) + 0.25 * Sine(5, waves) + 0.15 * Sine(6, waves)) / 1.9;

    /// <summary>Noise: the same at the same moment.</summary>
    private static double Noise(double t)
    {
        double x = Math.Sin(Math.Round(t * Rate) * 12.9898) * 43_758.5453;
        return (x - Math.Floor(x)) * 2 - 1;
    }

    private static double Scatter(double t) => Math.Sin(t * 12_345.678) * Math.Sin(t * 7_654.321);

    /// <summary>The names of those that come with MiniMon.</summary>
    public static IEnumerable<string> General => Made.Select(s => s.Name);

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

    public const string FileTypes = "Sounds|*.wav;*.mp3;*.wma;*.flac;*.m4a;*.m4b;*.aac;*.alac;*.aif;*.aiff;*.amr;*.mka;*.3gp;*.mp4|All files|*.*";

    private static bool IsSound(string file) => Path.GetExtension(file).ToLowerInvariant() is ".wav" or ".mp3" or ".wma" or ".aif" or ".aiff";

    /// <summary>The most that's kept of a file that has to be converted, s.</summary>
    private const int LongestConverted = 120;

    /// <summary>
    /// Adds a sound file to the user's own sounds: a copy of one that can be played as it is, or else
    /// the sound in it as a WAV file, if Windows can read it.
    /// </summary>
    /// <returns>Its name there.</returns>
    public static string Import(string file)
    {
        string name = Path.GetFileName(file), copy = Path.Combine(Folder, name);
        if (!IsSound(name) || new FileInfo(file).Length > 20_000_000 || !CanPlay(file))
        {
            var (samples, channels, rate) = ReadAny(file);
            name = $"{Path.GetFileNameWithoutExtension(file)} ({Path.GetExtension(file).TrimStart('.').ToLowerInvariant()}).wav";
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(Path.Combine(Folder, name), WavFile(samples, channels, rate));
            return name;
        }
        Directory.CreateDirectory(Folder);
        if (!string.Equals(Path.GetFullPath(file), copy, StringComparison.OrdinalIgnoreCase))
            File.Copy(file, copy, overwrite: true);
        return name;
    }

    private static (byte[] Samples, int Channels, int Rate) ReadAny(string file)
    {
        try { return AudioFile.Read(file, LongestConverted); }
        catch (IOException) when (Path.GetExtension(file).ToLowerInvariant() is ".ogg" or ".oga" or ".opus" or ".ac3")
        {
            throw new IOException("Windows can't read this kind of file. Convert it to MP3, WAV or FLAC first.");
        }
    }

    private static bool CanPlay(string file)
    {
        if (mciSendString($"open \"{file}\" type mpegvideo alias MiniMonTry", IntPtr.Zero, 0, IntPtr.Zero) != 0)
            return false;
        _ = mciSendString("close MiniMonTry", IntPtr.Zero, 0, IntPtr.Zero);
        return true;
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

    /// <summary>One of the sounds that are made here as a WAV file, or null if it isn't one.</summary>
    public static byte[]? Find(string name, int volume) =>
        Array.Find(Made, s => s.Name == name) is { Name: not null } made ? WavOf(made.Length, made.Wave, volume / 100.0) : null;

    /// <summary>16 bits, mono.</summary>
    private static byte[] WavOf(double length, Func<double, double> wave, double volume)
    {
        var samples = new byte[2 * (int)(length * Rate)];
        for (int i = 0; i < samples.Length / 2; i++)
        {
            double t = i / (double)Rate, edge = Math.Min(1, Math.Min(t, length - t) / 0.006); // no click at either end
            BitConverter.TryWriteBytes(samples.AsSpan(2 * i), (short)(Math.Clamp(wave(t) * edge * volume * 0.8, -1, 1) * short.MaxValue));
        }
        return WavFile(samples, 1, Rate);
    }

    /// <summary>16-bit samples as a WAV file.</summary>
    private static byte[] WavFile(byte[] samples, int channels, int rate)
    {
        var file = new MemoryStream(44 + samples.Length);
        using var w = new BinaryWriter(file, System.Text.Encoding.ASCII, leaveOpen: true);
        w.Write("RIFF"u8);
        w.Write(36 + samples.Length);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)channels);
        w.Write(rate);
        w.Write(2 * channels * rate);
        w.Write((short)(2 * channels));
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(samples.Length);
        w.Write(samples);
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
            if (temperature is not float t)
                continue; // nothing was read: what it was stays, but a sound is only for a temperature that was just read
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
