using System.Globalization;

namespace MiniMon;

/// <summary>Window position and size and the Settings choices, stored as key=value lines in %APPDATA%\MiniMon\settings.ini.</summary>
internal sealed class AppSettings
{
    public Point? Location { get; set; }
    public Size? Size { get; set; }

    /// <summary>
    /// Which table layout <see cref="Size"/> was saved for (stored as "Layout"). When the table gains
    /// a column, a size saved for the narrower table would shrink the text, so it's ignored once.
    /// </summary>
    public int LayoutVersion { get; set; }

    /// <summary>
    /// Keep the window above all others. On by default. Stored as "HoverOver"; the older "TopMost"
    /// key is deliberately ignored so the new default applies to existing installs too.
    /// </summary>
    public bool HoverOver { get; set; } = true;

    /// <summary>The minimal dark design (the default) instead of the classic gray one. Stored as "Design=Minimal|Classic".</summary>
    public bool Minimal { get; set; } = true;

    /// <summary>The user's own colors, font and so on (Settings → Appearance).</summary>
    public Look Look { get; } = new();

    /// <summary>Readings hidden with Settings → Readings; none by default. Stored as "Hidden", e.g. "GpuLoad, RamFree".</summary>
    public Reading Hidden { get; set; }

    /// <summary>How see-through the minimal design's background is, in percent: 0 (the default) is solid. Stored as "Transparency".</summary>
    public int Transparency { get; set; }

    /// <summary>The same for what's on it, the text. Stored as "TextTransparency".</summary>
    public int TextTransparency { get; set; }

    /// <summary>The background can go away completely; the text can't, or the window couldn't be found again.</summary>
    public const int MaxTransparency = 100, MaxTextTransparency = 80;

    /// <summary>Period for the "(…°C top)" peak: 24, 12, 6 or 3 hours. Stored as "PeakHours".</summary>
    public int PeakHours { get; set; } = 24;

    /// <summary>Whether the "(…°C top)" peaks are shown at all. On by default. Stored as "ShowPeaks".</summary>
    public bool ShowPeaks { get; set; } = true;

    public static readonly int[] PeakHourChoices = { 24, 12, 6, 3 };

    /// <summary>The process list feature (its button below the readout). On by default. Stored as "Processes".</summary>
    public bool ProcessesEnabled { get; set; } = true;

    /// <summary>Whether the process list was open. Closed by default. Stored as "ProcessesOpen".</summary>
    public bool ProcessesOpen { get; set; }

    /// <summary>Process list sort column and direction; memory, biggest first, by default.</summary>
    public ProcessSort ProcessSort { get; set; } = ProcessSort.Memory;
    public bool ProcessSortDescending { get; set; } = true;

    /// <summary>Frames per second of the app in front, next to CPU. Off by default (it starts a trace session). Stored as "ShowFps".</summary>
    public bool ShowFps { get; set; }

    /// <summary>The message that sums up how the PC is doing. Off by default. Stored as "ShowStatus".</summary>
    public bool ShowStatus { get; set; }

    /// <summary>The status message showing when <see cref="Size"/> was saved: the window's size follows it. Stored as "SizeStatus".</summary>
    public Status SizeStatus { get; set; } = Status.Optimal;

    /// <summary>Corner for the small FPS overlay over full-screen games; off by default. Stored as "FpsOverlay".</summary>
    public FpsCorner FpsOverlay { get; set; } = FpsCorner.Off;

    /// <summary>The graphics card's name when it was last known: finding it takes a moment. Stored as "GpuName".</summary>
    public string? GpuName { get; set; }

    /// <summary>Temperatures in °F instead of °C. Stored as "Fahrenheit".</summary>
    public bool Fahrenheit { get; set; }

    private static string FilePath => PathFor("MiniMon");

    /// <summary>Where the app kept its settings when it was called MiniTemp; read once if no MiniMon file exists yet.</summary>
    private static string LegacyFilePath => PathFor("MiniTemp");

    private static string PathFor(string appName) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), appName, "settings.ini");

    public static AppSettings Load()
    {
        var settings = new AppSettings();
        try
        {
            var path = File.Exists(FilePath) ? FilePath : LegacyFilePath;
            if (!File.Exists(path))
                return settings;

            int? x = null, y = null, w = null, h = null;
            foreach (var line in File.ReadAllLines(path))
            {
                var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
                if (parts.Length != 2)
                    continue;
                switch (parts[0])
                {
                    case "X" when int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var vx): x = vx; break;
                    case "Y" when int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var vy): y = vy; break;
                    case "Width" when int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var vw): w = vw; break;
                    case "Height" when int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var vh): h = vh; break;
                    case "HoverOver" when bool.TryParse(parts[1], out var t): settings.HoverOver = t; break;
                    case "Layout" when int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var lv): settings.LayoutVersion = lv; break;
                    case "Design": settings.Minimal = parts[1].Equals("Minimal", StringComparison.OrdinalIgnoreCase); break;
                    case "PeakHours" when int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var ph)
                                          && PeakHourChoices.Contains(ph): settings.PeakHours = ph; break;
                    case "Hidden" when Enum.TryParse<Reading>(parts[1], ignoreCase: true, out var hd):
                        // Something must be left to show.
                        settings.Hidden = (hd & Reading.All) == Reading.All ? Reading.None : hd & Reading.All; break;
                    case "Transparency" when int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var tp):
                        settings.Transparency = Math.Clamp(tp, 0, MaxTransparency); break;
                    case "TextTransparency" when int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var tt):
                        settings.TextTransparency = Math.Clamp(tt, 0, MaxTextTransparency); break;
                    case "ShowPeaks" when bool.TryParse(parts[1], out var sp): settings.ShowPeaks = sp; break;
                    case "Processes" when bool.TryParse(parts[1], out var pe): settings.ProcessesEnabled = pe; break;
                    case "ProcessesOpen" when bool.TryParse(parts[1], out var po): settings.ProcessesOpen = po; break;
                    case "ProcessSort" when Enum.TryParse<ProcessSort>(parts[1], ignoreCase: true, out var ps): settings.ProcessSort = ps; break;
                    case "ProcessSortDescending" when bool.TryParse(parts[1], out var pd): settings.ProcessSortDescending = pd; break;
                    case "SizeStatus" when Enum.TryParse<Status>(parts[1], out var st) && Enum.IsDefined(st): settings.SizeStatus = st; break;
                    case "ShowStatus" when bool.TryParse(parts[1], out var ss): settings.ShowStatus = ss; break;
                    case "ShowFps" when bool.TryParse(parts[1], out var sf): settings.ShowFps = sf; break;
                    case var look when look.StartsWith("Color.", StringComparison.Ordinal) || look.StartsWith("Look.", StringComparison.Ordinal) || look.StartsWith("Text.", StringComparison.Ordinal):
                        settings.Look.Load(look, parts[1]); break;
                    case "GpuName" when parts[1].Length > 0: settings.GpuName = parts[1]; break;
                    case "Fahrenheit" when bool.TryParse(parts[1], out var fh): settings.Fahrenheit = fh; break;
                    case "FpsOverlay" when Enum.TryParse<FpsCorner>(parts[1], ignoreCase: true, out var fo): settings.FpsOverlay = fo; break;
                }
            }
            if (x is not null && y is not null)
                settings.Location = new Point(x.Value, y.Value);
            if (w > 0 && h > 0)
                settings.Size = new Size(w.Value, h.Value);
        }
        catch
        {
            // Unreadable settings fall back to defaults.
        }
        return settings;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var lines = new List<string>();
            if (Location is Point p)
            {
                lines.Add(FormattableString.Invariant($"X={p.X}"));
                lines.Add(FormattableString.Invariant($"Y={p.Y}"));
            }
            if (Size is Size s)
            {
                lines.Add(FormattableString.Invariant($"Width={s.Width}"));
                lines.Add(FormattableString.Invariant($"Height={s.Height}"));
                lines.Add(FormattableString.Invariant($"Layout={LayoutVersion}"));
            }
            lines.Add($"HoverOver={HoverOver}");
            lines.Add($"Design={(Minimal ? "Minimal" : "Classic")}");
            lines.Add(FormattableString.Invariant($"PeakHours={PeakHours}"));
            lines.Add($"Hidden={Hidden}");
            lines.Add(FormattableString.Invariant($"Transparency={Transparency}"));
            lines.Add(FormattableString.Invariant($"TextTransparency={TextTransparency}"));
            lines.Add($"ShowPeaks={ShowPeaks}");
            lines.Add($"Processes={ProcessesEnabled}");
            lines.Add($"ProcessesOpen={ProcessesOpen}");
            lines.Add($"ProcessSort={ProcessSort}");
            lines.Add($"ProcessSortDescending={ProcessSortDescending}");
            lines.Add($"SizeStatus={SizeStatus}");
            lines.Add($"ShowStatus={ShowStatus}");
            lines.Add($"ShowFps={ShowFps}");
            lines.Add($"FpsOverlay={FpsOverlay}");
            lines.Add($"Fahrenheit={Fahrenheit}");
            if (GpuName is not null)
                lines.Add($"GpuName={GpuName}");
            lines.AddRange(Look.Save());
            File.WriteAllLines(FilePath, lines);
        }
        catch
        {
            // Not being able to persist settings must never break the monitor.
        }
    }
}
