using System.Reflection;
using MiniMon;

namespace PictureCheck;

/// <summary>What must not get lost: the sessions of games, and what's saved of a look. And what must not be said without a reading to go by.</summary>
internal static partial class Checks
{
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
}
