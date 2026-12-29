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

    /// <summary>What's shown of "Extra nerdy monitoring" (see <see cref="Extras"/>); nothing by default. Stored as "Extra".</summary>
    public Reading Nerdy { get; set; }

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

    /// <summary>Clicks go through MiniMon (Settings → Lock). Stored as "Locked".</summary>
    public bool Locked { get; set; }

    private readonly Dictionary<HotkeyAction, Hotkey> _hotkeys = new();

    /// <summary>The keys that do something in any program. Stored as "Hotkey.Overlay" and so on, unless they're the standard ones.</summary>
    public Hotkey HotkeyOf(HotkeyAction action) => _hotkeys.TryGetValue(action, out var key) ? key : Hotkey.StandardOf(action);
    public void SetHotkey(HotkeyAction action, Hotkey key) => _hotkeys[action] = key;

    /// <summary>Whether games get the overlay; off by default. Stored as "FpsOverlay" with its corner, as before 1.8 when that was all it had.</summary>
    public bool ShowOverlay { get; set; }

    /// <summary>The overlay in games without one of their own. Stored with "Overlay." before each key.</summary>
    public OverlaySetup Overlay { get; } = new();

    /// <summary>The overlay profile that's in use for those, if any. Stored as "OverlayProfile".</summary>
    public string? OverlayProfile { get; set; }

    /// <summary>The overlay profile of each game that has one, by its program's file name. Stored as "OverlayGame.name.exe".</summary>
    public Dictionary<string, string> OverlayPerGame { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The graphics card's name when it was last known: finding it takes a moment. Stored as "GpuName".</summary>
    public string? GpuName { get; set; }

    /// <summary>Temperatures in °F instead of °C. Stored as "Fahrenheit".</summary>
    public bool Fahrenheit { get; set; }

    /// <summary>The profile in use, if any: Save in Appearance saves to it. Stored as "Profile".</summary>
    public string? Profile { get; set; }

    /// <summary>
    /// The window as it was with each of the user's own profiles when they chose another look, and the status message it was as wide as: it's like that
    /// again when they come back. Stored as "WindowOf=x,y,width,height,status|name".
    /// </summary>
    public Dictionary<string, (Rectangle Bounds, Status Status)> Windows { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Which of the profiles MiniMon comes with is in use, if one is (see <see cref="ReadyMade"/>). Stored as "ReadyProfile".</summary>
    public string? ReadyProfile { get; set; }

    /// <summary>There were no settings to read: MiniMon hasn't run here before, and starts as <see cref="ReadyMade.Standard"/>. Not stored.</summary>
    public bool IsNew { get; private set; }

    /// <summary>
    /// What a new MiniMon shows, which is what the design it starts as was made for: each part's temperature and load, the memory that's free, the
    /// network's speeds and the status message. Not the memory in use, the memory's temperature or the top temperatures: those are a click away in
    /// Settings. Whoever had MiniMon already keeps what they show.
    /// </summary>
    public void ShowAsStandard()
    {
        Hidden = Reading.GpuMemory | Reading.RamTemp | Reading.RamMemory;
        Nerdy = Reading.NetDown | Reading.NetUp;
        (ShowPeaks, ShowStatus) = (false, true);
    }

    /// <summary>How the text was arranged when something in it was moved from its place (see <see cref="Look.MoveOf"/>): that stays, or the rest would move too. Stored as "Arranged".</summary>
    public string? Arranged { get; set; }

    /// <summary>
    /// The menus have everything, instead of only the profiles and the basics. Off for who's new; whoever had
    /// MiniMon before there was a choice keeps what they're used to. Stored as "Advanced".
    /// </summary>
    public bool Advanced { get; set; }

    /// <summary>Modules click into place next to each other and MiniMon. On by default. Stored as "SnapModules".</summary>
    public bool SnapModules { get; set; } = true;

    /// <summary>A module that's dropped comes to rest like a thing with some weight. On by default. Stored as "ModulePhysics".</summary>
    public bool ModulePhysics { get; set; } = true;

    /// <summary>Where log files go, if the user has chosen. Stored as "LogFolder".</summary>
    public string? LogFolder { get; set; }

    /// <summary>The icon in the notification area: whether it's always there, whether it shows the highest load instead of temperature, and whether it's all there is now.</summary>
    public bool TrayIcon { get; set; }
    public bool TrayShowsLoad { get; set; }
    public bool InTray { get; set; }

    /// <summary>Game sessions: the programs (file names) to record, and whether to. Stored as "RecordGames" and "Games".</summary>
    public bool RecordGames { get; set; } = true;
    public List<string> Games { get; } = new();

    /// <summary>
    /// The FPS overlay also over a game in a window, not only one that fills its screen. On by default.
    /// Stored as "FpsOverlayWindowed". What's a game: see <see cref="KnownGames"/>, with the programs (file
    /// names) the user says are games, or aren't: "OverlayGames" and "NotGames".
    /// </summary>
    public bool FpsOverlayWindowed { get; set; } = true;
    public List<string> OverlayGames { get; } = new();
    public List<string> NotGames { get; } = new();

    /// <summary>Sound alerts: whether there are any, how loud (percent), and whether one that a component is too hot is repeated.</summary>
    public bool SoundsOn { get; set; } = true;
    public int SoundVolume { get; set; } = 70;
    public bool SoundRepeat { get; set; }

    private readonly Dictionary<Alert, AlertSound> _sounds = new();

    /// <summary>What to play for an alert. Stored as "Sound.Gpu" and so on.</summary>
    public AlertSound SoundOf(Alert alert) => _sounds.TryGetValue(alert, out var sound) ? sound : AlertSound.DefaultOf(alert);

    public void SetSound(Alert alert, AlertSound sound) => _sounds[alert] = sound;

    /// <summary>Whether MiniMon asks GitHub for a newer version when it starts, and every hour. On by default. Stored as "CheckUpdates".</summary>
    public bool CheckUpdates { get; set; } = true;

    /// <summary>The user's answer to what MiniMon says about the task that starts it as administrator (AdminTask): keep it, and don't ask again. Stored as "KeepAdminTask".</summary>
    public bool KeepAdminTask { get; set; }

    /// <summary>A newer version the user doesn't want to hear about. Stored as "SkipUpdate".</summary>
    public string? SkipUpdate { get; set; }

    /// <summary>Whether MiniMon gets pictures of the hardware from the internet, once there's somewhere to show them. On by default. Stored as "Pictures".</summary>
    public bool PicturesOn { get; set; } = true;

    /// <summary>What the user has chosen for one product, by its key (see <see cref="HardwarePart"/>). Stored as "Picture.key=id|words".</summary>
    public Dictionary<string, PictureChoice> PictureChoices { get; } = new();

    /// <summary>What the motherboard's sensors have told so far. Stored as "Board.Seen".</summary>
    public BoardSeen BoardSeen { get; set; } = BoardSeen.Nothing;

    /// <summary>What the user calls their fans, by the sensors' names; "" for one that isn't shown. Stored as "Board.Fan.name".</summary>
    public Dictionary<string, string> FanNames { get; } = new();

    /// <summary>Where the user has put something on the live motherboard, by its picture and what it is. That goes with the PC, not with the look. Stored as "Board.At.picture.spot".</summary>
    public Dictionary<string, BoardPlace> BoardPlaces { get; } = new();

    /// <summary>
    /// Why the settings couldn't be read though they're there, in Windows' words: in use, or without the rights to them. These are
    /// the standard ones then, and <see cref="Save"/> writes nothing, or it would be in the place of the user's own.
    /// </summary>
    public string? Unread { get; private set; }

    /// <summary>Why the last <see cref="Save"/> wrote nothing, in Windows' words; null if it did.</summary>
    public string? SaveProblem { get; private set; }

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
            // The one from before is all there is if the newest got lost on its way, or has nothing in it (see WholeFile).
            bool isThere = File.Exists(FilePath), hasBefore = File.Exists(FilePath + WholeFile.Before);
            var path = isThere && !(hasBefore && new FileInfo(FilePath).Length == 0) ? FilePath : hasBefore ? FilePath + WholeFile.Before : LegacyFilePath;
            if (!File.Exists(path))
            {
                settings.IsNew = true;
                settings.ShowAsStandard();
                return settings;
            }

            int? x = null, y = null, w = null, h = null;
            var oldCorner = FpsCorner.Off;
            settings.Advanced = true; // unless it says otherwise
            bool oldOverlay = true; // from before 1.8, when it was only the FPS in a corner
            string[] lines;
            try
            {
                lines = WholeFile.Read(path).Split('\n');
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                settings.Unread = e.Message;
                return settings;
            }
            foreach (var line in lines)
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
                    case "Extra" when Enum.TryParse<Reading>(parts[1], ignoreCase: true, out var nerdy): settings.Nerdy = nerdy & Reading.Extra; break;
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
                    case "Profile" when parts[1].Length > 0: settings.Profile = parts[1]; break;
                    case "WindowOf" when parts[1].Split('|', 2) is [var window, { Length: > 0 } of] && window.Split(',') is { Length: 5 } its:
                        var n = its.Take(4).Select(p => int.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out int px) ? px : 0).ToArray();
                        if (n[2] > 0 && n[3] > 0 && Enum.TryParse<Status>(its[4], out var message) && Enum.IsDefined(message))
                            settings.Windows[of] = (new Rectangle(n[0], n[1], n[2], n[3]), message);
                        break;
                    case "Arranged" when parts[1].Length > 0: settings.Arranged = parts[1]; break;
                    case "ReadyProfile" when parts[1].Length > 0: settings.ReadyProfile = parts[1] switch { "Live board" => ReadyMade.WithBoard, "Showcase" => ReadyMade.WithPictures, "One line - crisp" => ReadyMade.Standard, _ => parts[1] }; break; // what they were called before 2.0 was out
                    case "Advanced" when bool.TryParse(parts[1], out var av): settings.Advanced = av; break;
                    case "CheckUpdates" when bool.TryParse(parts[1], out var cu): settings.CheckUpdates = cu; break;
                    case "SkipUpdate" when parts[1].Length > 0: settings.SkipUpdate = parts[1]; break;
                    case "KeepAdminTask" when bool.TryParse(parts[1], out var kt): settings.KeepAdminTask = kt; break;
                    case "ModulePhysics" when bool.TryParse(parts[1], out var mp): settings.ModulePhysics = mp; break;
                    case "LogFolder" when parts[1].Length > 0: settings.LogFolder = parts[1]; break;
                    case "TrayIcon" when bool.TryParse(parts[1], out var ti): settings.TrayIcon = ti; break;
                    case "TrayShowsLoad" when bool.TryParse(parts[1], out var tl): settings.TrayShowsLoad = tl; break;
                    case "InTray" when bool.TryParse(parts[1], out var it): settings.InTray = it; break;
                    case "RecordGames" when bool.TryParse(parts[1], out var rg): settings.RecordGames = rg; break;
                    case "Games": settings.Games.AddRange(parts[1].Split('|', StringSplitOptions.RemoveEmptyEntries)); break;
                    case "FpsOverlayWindowed" when bool.TryParse(parts[1], out var ow): settings.FpsOverlayWindowed = ow; break;
                    case "OverlayGames": settings.OverlayGames.AddRange(parts[1].Split('|', StringSplitOptions.RemoveEmptyEntries)); break;
                    case "NotGames": settings.NotGames.AddRange(parts[1].Split('|', StringSplitOptions.RemoveEmptyEntries)); break;
                    case "Sounds" when bool.TryParse(parts[1], out var so): settings.SoundsOn = so; break;
                    case "SoundVolume" when int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sv): settings.SoundVolume = Math.Clamp(sv, 0, 100); break;
                    case "SoundRepeat" when bool.TryParse(parts[1], out var sr): settings.SoundRepeat = sr; break;
                    case var sound when sound.StartsWith("Sound.", StringComparison.Ordinal) && Enum.TryParse<Alert>(sound[6..], out var alert) && Enum.IsDefined(alert):
                        // The temperature it's above, and the sound (a file name may have anything in it).
                        if (parts[1].Split('|', 2) is [var above, var which] && int.TryParse(above, NumberStyles.Integer, CultureInfo.InvariantCulture, out int limit))
                            settings.SetSound(alert, new AlertSound(which, Math.Clamp(limit, AlertSound.Lowest, AlertSound.Highest)));
                        break;
                    case "Pictures" when bool.TryParse(parts[1], out var pics): settings.PicturesOn = pics; break;
                    case var picture when picture.StartsWith("Picture.", StringComparison.Ordinal) && parts[1].Split('|', 2) is [var id, var words]:
                        settings.PictureChoices[picture[8..]] = new PictureChoice(id, HardwareParts.Safe(words)); break;
                    case "Board.Seen": settings.BoardSeen = BoardSeen.Parse(parts[1]); break;
                    case var fan when fan.StartsWith("Board.Fan.", StringComparison.Ordinal): settings.FanNames[fan[10..]] = parts[1]; break;
                    case var place when place.StartsWith("Board.At.", StringComparison.Ordinal) && BoardPlace.Parse(parts[1]) is BoardPlace at: settings.BoardPlaces[place[9..]] = at; break;
                    case "SnapModules" when bool.TryParse(parts[1], out var sm): settings.SnapModules = sm; break;
                    case "Fahrenheit" when bool.TryParse(parts[1], out var fh): settings.Fahrenheit = fh; break;
                    case "Locked" when bool.TryParse(parts[1], out var locked): settings.Locked = locked; break;
                    case var key when key.StartsWith("Hotkey.", StringComparison.Ordinal):
                        if (Enum.TryParse<HotkeyAction>(key[7..], out var action) && Enum.IsDefined(action) && Hotkey.Parse(parts[1]) is Hotkey hotkey)
                            settings.SetHotkey(action, hotkey);
                        break;
                    case "FpsOverlay" when Enum.TryParse<FpsCorner>(parts[1], ignoreCase: true, out var fo) && Enum.IsDefined(fo):
                        settings.ShowOverlay = fo != FpsCorner.Off;
                        oldCorner = fo;
                        break;
                    case "OverlayProfile" when parts[1].Length > 0: settings.OverlayProfile = parts[1]; break;
                    case var key when key.StartsWith("OverlayGame.", StringComparison.Ordinal) && parts[1].Length > 0: settings.OverlayPerGame[key[12..]] = parts[1]; break;
                    case var key when key.StartsWith("Overlay.", StringComparison.Ordinal): settings.Overlay.Load(key[8..], parts[1]); oldOverlay = false; break;
                }
            }
            if (oldOverlay)
            {
                if (oldCorner != FpsCorner.Off)
                    settings.Overlay.Corner = oldCorner;
                settings.Overlay.Look[LookColor.Fps] = settings.Look[LookColor.Fps]; // it had the same color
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

    /// <returns>False if nothing was written (see <see cref="SaveProblem"/>). What was there is as it was then.</returns>
    public bool Save()
    {
        if (Unread is not null)
        {
            SaveProblem = Unread;
            return false;
        }
        try
        {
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
            lines.Add($"Advanced={Advanced}");
            lines.Add($"Design={(Minimal ? "Minimal" : "Classic")}");
            lines.Add(FormattableString.Invariant($"PeakHours={PeakHours}"));
            lines.Add($"Hidden={Hidden}");
            lines.Add($"Extra={Nerdy}");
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
            lines.Add($"Locked={Locked}");
            lines.AddRange(_hotkeys.Where(h => h.Value != Hotkey.StandardOf(h.Key)).OrderBy(h => h.Key).Select(h => $"Hotkey.{h.Key}={h.Value}"));
            lines.Add($"FpsOverlay={(ShowOverlay ? Overlay.Corner : FpsCorner.Off)}");
            lines.AddRange(Overlay.Save().Select(line => "Overlay." + line));
            if (OverlayProfile is not null)
                lines.Add($"OverlayProfile={OverlayProfile}");
            lines.AddRange(OverlayPerGame.OrderBy(g => g.Key).Select(g => $"OverlayGame.{g.Key}={g.Value}"));
            lines.Add($"Fahrenheit={Fahrenheit}");
            lines.Add($"SnapModules={SnapModules}");
            lines.Add($"ModulePhysics={ModulePhysics}");
            lines.Add($"CheckUpdates={CheckUpdates}");
            if (SkipUpdate is not null)
                lines.Add($"SkipUpdate={SkipUpdate}");
            if (KeepAdminTask)
                lines.Add($"KeepAdminTask={KeepAdminTask}");
            lines.Add($"Pictures={PicturesOn}");
            lines.AddRange(PictureChoices.OrderBy(c => c.Key).Select(c => $"Picture.{c.Key}={c.Value.Id}|{c.Value.Words}"));
            if (BoardSeen != BoardSeen.Nothing)
                lines.Add($"Board.Seen={BoardSeen.Save()}");
            lines.AddRange(FanNames.OrderBy(f => f.Key).Select(f => $"Board.Fan.{f.Key}={f.Value}"));
            lines.AddRange(BoardPlaces.OrderBy(p => p.Key).Select(p => $"Board.At.{p.Key}={p.Value.Save()}"));
            if (LogFolder is not null)
                lines.Add($"LogFolder={LogFolder}");
            lines.Add($"TrayIcon={TrayIcon}");
            lines.Add($"TrayShowsLoad={TrayShowsLoad}");
            lines.Add($"InTray={InTray}");
            lines.Add($"RecordGames={RecordGames}");
            if (Games.Count > 0)
                lines.Add($"Games={string.Join('|', Games)}");
            lines.Add($"FpsOverlayWindowed={FpsOverlayWindowed}");
            if (OverlayGames.Count > 0)
                lines.Add($"OverlayGames={string.Join('|', OverlayGames)}");
            if (NotGames.Count > 0)
                lines.Add($"NotGames={string.Join('|', NotGames)}");
            lines.Add($"Sounds={SoundsOn}");
            lines.Add(FormattableString.Invariant($"SoundVolume={SoundVolume}"));
            lines.Add($"SoundRepeat={SoundRepeat}");
            foreach (var (alert, sound) in _sounds.OrderBy(s => s.Key))
                lines.Add(FormattableString.Invariant($"Sound.{alert}={sound.Above}|{sound.Sound}"));
            if (Profile is not null)
                lines.Add($"Profile={Profile}");
            lines.AddRange(Windows.OrderBy(w => w.Key).Select(w => FormattableString.Invariant($"WindowOf={w.Value.Bounds.X},{w.Value.Bounds.Y},{w.Value.Bounds.Width},{w.Value.Bounds.Height},{w.Value.Status}|{w.Key}")));
            if (Arranged is not null && Look.MovesKey.Length > 0)
                lines.Add($"Arranged={Arranged}");
            if (ReadyProfile is not null)
                lines.Add($"ReadyProfile={ReadyProfile}");
            if (GpuName is not null)
                lines.Add($"GpuName={GpuName}");
            lines.AddRange(Look.Save());
            lines.AddRange(Look.SavePlaces());
            WholeFile.Write(FilePath, string.Concat(lines.Select(line => line + Environment.NewLine)));
            SaveProblem = null;
            return true;
        }
        catch (Exception e)
        {
            // Not being able to persist settings must never break the monitor.
            SaveProblem = e.Message;
            return false;
        }
    }
}
