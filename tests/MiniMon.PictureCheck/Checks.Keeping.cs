using System.Reflection;
using MiniMon;

namespace PictureCheck;

/// <summary>What must not get lost: the sessions of games, and what's saved of a look. And what must not be said without a reading to go by.</summary>
internal static partial class Checks
{
    /// <summary>These write where MiniMon keeps its own. tools\run-tests.ps1 gives them a folder of their own; without it, they're left out.</summary>
    private static bool WouldChangeSettings()
    {
        if (!Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft")))
            return false;
        Console.WriteLine("  Skipped: it would change your settings. tools\\run-tests.ps1 gives it some of its own.");
        return true;
    }

    private static object Private(object of, string name) => of.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(of)!;

    // ---- A reading that goes missing ---------------------------------------------------------

    /// <summary>With made-up temperatures, and sounds that are only counted: nothing is shown and nothing is heard.</summary>
    private static void LostReading()
    {
        var settings = new AppSettings { SoundsOn = true, SoundRepeat = true };
        settings.SetSound(Alert.Gpu, new AlertSound("heat", 90));
        settings.SetSound(Alert.StatusOptimal, new AlertSound("calm", 0));
        var played = new List<string>();
        var (overheat, status, alerts) = (new OverheatTracker(), new StatusTracker(), new SoundAlerts(settings, (sound, _) => played.Add(sound)));
        (List<HotSpot> Hot, Status Message) At(int seconds, Readings r)
        {
            var hot = overheat.Update(r, seconds * 1000L);
            var message = status.Update(r, hot.Count > 0);
            alerts.Update(r, message, seconds * 1000L);
            return (hot, message);
        }
        static Readings Card(float? temperature) => new(temperature, 40, 4000, 24000, null, 20, 8000, 32000, null);
        string Heard() => string.Join(", ", played);

        for (int s = 0; s < 8; s += 2)
            At(s, Card(60));
        Check("cool: no warning, and the message for that", At(8, Card(60)) is { Hot.Count: 0, Message: Status.Optimal } && played.Count == 0, Heard());
        Check("94 degrees: the warning, its message at once, and its sound", At(10, Card(94)) is { Hot: [{ Label: "gpu", Temp: 94, Lost: false }], Message: Status.Warning } && played.SequenceEqual(["heat"]), Heard());
        // The card's temperature is gone first, then everything.
        for (int i = 1; i <= 3; i++)
        {
            var lost = At(10 + i * 2, i == 1 ? Card(null) : default);
            Check($"no reading, the {i}. time: the warning stays, with the last temperature there was", lost is { Hot: [{ Label: "gpu", Temp: 94, Lost: true }], Message: Status.Warning }, $"{lost.Hot.FirstOrDefault()}, {lost.Message}");
        }
        Check("still none a minute later: the same, and no sound for a temperature that nobody has read", At(72, default) is { Hot: [{ Temp: 94, Lost: true, Age: 62, Ago: "1 min ago" }], Message: Status.Warning } && played.Count == 1, Heard());
        Check("how long ago it was read, in words", new[] { 0, 9, 10, 59, 60, 3599, 3600, 90000 }.Select(age => new HotSpot("gpu", 94, true, age).Ago).SequenceEqual(["last", "last", "10 s ago", "50 s ago", "1 min ago", "59 min ago", "1 h ago", "25 h ago"])
            && new HotSpot("gpu", 94).Ago == "");
        Check("it's back, at 89 degrees: still too hot, and that's a reading again", At(74, Card(89)) is { Hot: [{ Temp: 89, Lost: false, Age: 0, Ago: "" }], Message: Status.Warning });
        Check("for that one the sound is repeated", played.SequenceEqual(["heat", "heat"]), Heard());
        Check("87 degrees: the warning is gone", At(76, Card(87)).Hot.Count == 0);
        At(78, Card(87));
        Check("and its message after a few readings, for one that's a lot but no danger", At(80, Card(87)).Message == Status.Heavy && !played.Contains("calm"), Heard());

        // Without a warning, too: a reading with nothing in it makes nothing better.
        var (tracker, busy) = (new StatusTracker(), new Readings(85, 99, 4000, 24000, null, 20, 8000, 32000, null));
        Status After(int times, Readings r) { var message = Status.None; for (int i = 0; i < times; i++) message = tracker.Update(r, false); return message; }
        Check("nothing has been read yet: no message", tracker.Update(default, false) == Status.None);
        Check("a PC that works hard: the message for that", After(4, busy) == Status.Heavy);
        Check("then nothing can be read: the message stays", Enumerable.Range(0, 5).All(_ => tracker.Update(default, false) == Status.Heavy));
        Check("with readings again, it follows them", After(2, Card(50)) == Status.Heavy && After(1, Card(50)) == Status.Optimal);

        // What a PC never had a reading of is never too hot, and the rest is as ever.
        var plain = new OverheatTracker();
        static Readings Without(float? processor) => new(null, 10, null, null, processor, 10, 8000, 32000, null);
        Check("a PC without some temperatures: no warning", plain.Update(Without(null)).Count == 0 && plain.Update(default).Count == 0);
        Check("but one for what it has", plain.Update(Without(95)) is [{ Label: "cpu", Temp: 95, Lost: false }]);
        Check("two that are too hot, in the order they got so: one cools down, the other has no reading", plain.Update(new(96, 10, null, null, 93, 10, 8000, 32000, null)) is [{ Label: "cpu" }, { Label: "gpu" }]
            && plain.Update(new(null, 10, null, null, 80, 10, 8000, 32000, null)) is [{ Label: "gpu", Temp: 96, Lost: true }]);
        Check("it's not too hot any more when a reading says so", plain.Update(new(70, 10, null, null, 80, 10, 8000, 32000, null)).Count == 0);
    }

    // ---- The sessions of games ---------------------------------------------------------------

    private static void Sessions()
    {
        if (WouldChangeSettings())
            return;
        string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniMon", "sessions.json"), before = file + ".bak", damaged = Path.ChangeExtension(file, ".damaged.json");
        void Forget() { foreach (string f in new[] { file, before, damaged }) System.IO.File.Delete(f); }
        Forget();
        var a = new GameSession { Started = new DateTime(2026, 12, 27, 20, 0, 0, DateTimeKind.Local), Game = "Game A", Seconds = 600, AverageFps = 120.5f, LowFps = 80, Driver = "566.36", CurveStep = 5, FpsCurve = "120,121,119" };
        GameSession b = a with { Started = a.Started.AddDays(1), Game = "Game B", Note = "" }, c = a with { Started = a.Started.AddDays(2), Game = "Game C" };

        Check("nothing is recorded yet", GameSessions.Load().Count == 0);
        Check("one is kept as it is", GameSessions.Add(a) && GameSessions.Load() is [var one] && one == a, GameSessions.Load().FirstOrDefault());

        // The window read them while there was only A. B ends while a note about A is in its box, not yet kept.
        using (var window = new SessionsForm(new AppSettings(), 1f))
        {
            var (list, note) = ((ListView)Private(window, "_list"), (TextBox)Private(window, "_note"));
            _ = (window.Handle, list.Handle, note.Handle); // as when it's open, but nobody sees it
            list.Items[0].Selected = true;
            Check("the window: a note can be written about the one that's selected", note.Enabled && list.Items.Count == 1);
            note.Text = "DLSS Quality";
            Check("a game ends meanwhile", GameSessions.Add(b));
            window.Reload(); // as MiniMon does then
            Check("the window: the game that ended is there, the other one too, and its note", GameSessions.Load() is [{ Note: "DLSS Quality" } first, var second] && GameSessions.Same(first, a) && second == b, string.Join(" | ", GameSessions.Load().Select(s => $"{s.Game}: {s.Note}")));
            Check("the window: it shows both, with the same one selected and its note in the box", list.Items.Count == 2 && list.SelectedItems is [{ Tag: GameSession chosen }] && GameSessions.Same(chosen, a) && note.Text == "DLSS Quality" && note.Enabled, $"{list.Items.Count}, {list.SelectedItems.Count}, {note.Text}");
            note.Text = "DLSS Balanced";
            window.Close();
        }
        Check("the window: the note is kept when it closes", GameSessions.Load() is [{ Note: "DLSS Balanced" }, { Note: "" }]);
        Check("one is removed: the others stay", GameSessions.Add(c) && GameSessions.Remove([b]) && GameSessions.Load().Select(s => s.Game).SequenceEqual(["Game A", "Game C"]));
        Check("the one from before is beside it", System.IO.File.Exists(before) && !System.IO.File.Exists(damaged) && !System.IO.File.Exists(file + ".new"));

        // In use: nothing is known, so nothing is written, and that's said.
        string whole = System.IO.File.ReadAllText(file);
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None))
            Check("a file that's in use: nothing is written over it, and that's told", !GameSessions.Add(b) && !GameSessions.Note(a, "x") && !GameSessions.Remove([a]) && GameSessions.Load().Count == 0);
        Check("a file that was in use is as it was", System.IO.File.ReadAllText(file) == whole && GameSessions.Load().Count == 2);

        // Damaged: the one from before counts, and the damaged one is put aside.
        System.IO.File.WriteAllText(file, whole[..(whole.Length / 2)]);
        Check("a file that's cut off: the one from before it", GameSessions.Load().Select(s => s.Game).SequenceEqual(["Game A", "Game B", "Game C"]), string.Join(", ", GameSessions.Load().Select(s => s.Game)));
        Check("a file that's cut off: another session is added to those", GameSessions.Add(c with { Game = "Game D", Started = c.Started.AddDays(1) }) && GameSessions.Load().Count == 4 && System.IO.File.ReadAllText(damaged) == whole[..(whole.Length / 2)]);
        System.IO.File.WriteAllText(file, "");
        Check("an empty file: the same", GameSessions.Load().Count == 3 && GameSessions.Note(a, "after") && GameSessions.Load() is [{ Note: "after" }, _, _]);
        System.IO.File.WriteAllText(file, "[null, " + System.Text.Json.JsonSerializer.Serialize(a with { Game = null!, Note = null! }) + "]");
        Check("one that's nothing, and one without a name: what there is of them", GameSessions.Load() is [{ Game: "", Note: "", Seconds: 600 }]);
        System.IO.File.WriteAllText(file, "null");
        System.IO.File.Delete(before);
        Check("nothing to go by at all: none, and the next one is kept", GameSessions.Load().Count == 0 && GameSessions.Add(a) && GameSessions.Load() is [var again] && again == a && System.IO.File.ReadAllText(damaged) == "null");

        // Replacing it was interrupted: only the one from before is there, or half a new one beside it.
        GameSessions.Add(b);
        System.IO.File.Delete(file);
        Check("only the one from before is left: it counts", GameSessions.Load() is [var only] && only == a && GameSessions.Add(c) && GameSessions.Load().Count == 2);
        System.IO.File.WriteAllText(file + ".new", "[{");
        Check("half a new one beside it changes nothing", GameSessions.Load().Count == 2 && GameSessions.Add(b) && GameSessions.Load().Count == 3 && !System.IO.File.Exists(file + ".new"));
        Forget();
    }

    // ---- What's saved: any file, the settings, a profile --------------------------------------

    private static void Saving(string work)
    {
        static bool Refuses(Action write)
        {
            try { write(); return false; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
        }
        string file = Path.Combine(work, "whole", "a.txt"), before = file + ".bak", beside = file + ".new";
        WholeFile.Write(file, "one");
        Check("a first file: there, and nothing beside it", System.IO.File.ReadAllText(file) == "one" && Directory.GetFiles(Path.GetDirectoryName(file)!).Length == 1);
        WholeFile.Write(file, "two");
        Check("the next: in its place, with the one before beside it", System.IO.File.ReadAllText(file) == "two" && System.IO.File.ReadAllText(before) == "one" && !System.IO.File.Exists(beside));
        System.IO.File.WriteAllText(beside, "half of th"); // what one that was interrupted leaves
        WholeFile.Write(file, "three");
        Check("half a file that was left beside it is no trouble", System.IO.File.ReadAllText(file) == "three" && System.IO.File.ReadAllText(before) == "two" && !System.IO.File.Exists(beside));
        System.IO.File.SetAttributes(file, FileAttributes.ReadOnly);
        Check("a file that mustn't be written to: it says so, and all is as it was", Refuses(() => WholeFile.Write(file, "four")) && System.IO.File.ReadAllText(file) == "three" && System.IO.File.ReadAllText(before) == "two" && !System.IO.File.Exists(beside));
        System.IO.File.SetAttributes(file, FileAttributes.Normal);
        using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
            Check("a file that's in use: the same", Refuses(() => WholeFile.Write(file, "five")) && !System.IO.File.Exists(beside));
        Check("a file that was in use is as it was", System.IO.File.ReadAllText(file) == "three" && WholeFile.Read(file) == "three");

        if (WouldChangeSettings())
            return;
        string own = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniMon"), ini = Path.Combine(own, "settings.ini");
        var settings = AppSettings.Load();
        settings.HoverOver = false;
        Check("the settings: saved, and read as they were", settings.Save() && settings.SaveProblem is null && AppSettings.Load() is { HoverOver: false, Unread: null });
        settings.HoverOver = true;
        Check("the settings: those from before are beside them", settings.Save() && System.IO.File.ReadAllText(ini + ".bak").Contains("HoverOver=False") && AppSettings.Load().HoverOver);
        System.IO.File.Delete(ini);
        Check("settings that are gone: those from before count, and MiniMon isn't new", AppSettings.Load() is { IsNew: false, HoverOver: false, Unread: null });
        System.IO.File.WriteAllText(ini, "");
        Check("settings with nothing in them: the same", AppSettings.Load() is { IsNew: false, HoverOver: false, Unread: null });
        settings.Save();
        var whole = System.IO.File.ReadAllBytes(ini);
        using (new FileStream(ini, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var unread = AppSettings.Load();
            unread.HoverOver = false;
            Check("settings that are in use: MiniMon knows that it hasn't read them, and writes nothing in their place", unread is { Unread.Length: > 0, IsNew: false } && !unread.Save() && unread.SaveProblem is { Length: > 0 });
        }
        Check("settings that were in use are as they were", System.IO.File.ReadAllBytes(ini).SequenceEqual(whole) && AppSettings.Load().HoverOver);
        System.IO.File.SetAttributes(ini, FileAttributes.ReadOnly);
        settings.HoverOver = false;
        Check("settings that mustn't be written to: saving says so", !settings.Save() && settings.SaveProblem is { Length: > 0 } && AppSettings.Load().HoverOver);
        System.IO.File.SetAttributes(ini, FileAttributes.Normal);
        Check("and when they may be again, they're written", settings.Save() && settings.SaveProblem is null && !AppSettings.Load().HoverOver);

        const string name = "Check of saving";
        string profile = Path.Combine(own, "profiles", name + ".ini");
        var profiles = Profiles.OfWindow;
        profiles.Save(name, "Look.TextSize=80");
        profiles.Save(name, "Look.TextSize=90");
        Check("a profile: as it was saved, the one before beside it, and once in the list", profiles.Load(name) == "Look.TextSize=90" && System.IO.File.ReadAllText(profile + ".bak") == "Look.TextSize=80" && profiles.Names().Count(n => n.StartsWith(name)) == 1);
        System.IO.File.SetAttributes(profile, FileAttributes.ReadOnly);
        Check("a profile that mustn't be written to: saving says so, and it's as it was", Refuses(() => profiles.Save(name, "Look.TextSize=100")) && profiles.Load(name) == "Look.TextSize=90");
        System.IO.File.SetAttributes(profile, FileAttributes.Normal);
        profiles.Delete(name);
        Check("a profile that's deleted: nothing of it is left", !profiles.Exists(name) && Directory.GetFiles(Path.GetDirectoryName(profile)!, name + "*").Length == 0);
    }
}
