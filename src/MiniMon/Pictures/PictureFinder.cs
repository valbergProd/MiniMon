using System.Diagnostics;
using System.Net;

namespace MiniMon;

/// <summary>
/// The MiniMon that finds pictures: a process of its own with ordinary rights, there only while it searches. It finds out which model the graphics card
/// is, asks the database, gets the pictures, has the closed-off helper cut them out, and leaves plain pixels in the folder where the MiniMon that shows
/// them looks (<see cref="PictureStore"/>). What it doesn't find, it takes the closest of: another of the same kind and brand, or else one of the free
/// photos it knows (<see cref="KnownPhotos"/>).
/// </summary>
internal sealed class PictureFinder : IDisposable
{
    public const string Argument = "--pictures", Own = "your own";
    private const string RunningName = @"Local\MiniMon.PictureSearch";
    private const int MostProducts = 6, MostFile = 12_000_000;

    // ---- From the MiniMon that shows them ------------------------------------------------------

    public static bool IsRunning
    {
        get
        {
            try
            {
                if (!Mutex.TryOpenExisting(RunningName, out var running))
                    return false;
                running.Dispose();
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
        }
    }

    /// <summary>Searches for these parts, one after the other.</summary>
    public static bool Find(PictureStore store, Leash leash, IEnumerable<HardwarePart> parts) => Start(store, leash, "find", parts);

    /// <summary>The next page of what was last searched for.</summary>
    public static bool More(PictureStore store, Leash leash, HardwarePart part) => Start(store, leash, "more", [part]);

    /// <summary>One of the user's own pictures.</summary>
    public static bool Open(PictureStore store, Leash leash, HardwarePart part, string file) => OrdinaryRights.Start(Environment.ProcessPath!, Argument, store.Folder, leash.Name, "open", part.Key, file);

    /// <summary>All but the user's own pictures. That's for this process too: one with an administrator's rights deletes nothing in a folder that any program can change.</summary>
    public static bool Delete(PictureStore store, Leash leash) => OrdinaryRights.Start(Environment.ProcessPath!, Argument, store.Folder, leash.Name, "delete");

    private static bool Start(PictureStore store, Leash leash, string what, IEnumerable<HardwarePart> parts) =>
        OrdinaryRights.Start(Environment.ProcessPath!, [Argument, store.Folder, leash.Name, what, .. parts.SelectMany(p => new[] { p.Key, p.Kind.ToString(), p.Name, p.Family, p.Chip, string.Join('|', p.Words) })]);

    // ---- The process itself --------------------------------------------------------------------

    /// <param name="a">The folder, the leash (or nothing: it goes on until it's done), what to do, and for each part: key, kind, name, family, chip, words.</param>
    /// <returns>0 when it's done, 3 if it was let go before, or 4 if that was without the closed-off helper, because it didn't start here.</returns>
    public static int Run(string[] a)
    {
        if (a.Length < 3)
            return 1;
        if (a[1].Length > 0 && !Leash.Follow(a[1]))
            return 3;
        var store = new PictureStore(a[0]);
        using var running = new Mutex(false, RunningName);
        try
        {
            if (!running.WaitOne(TimeSpan.FromMinutes(3)))
                return 1;
        }
        catch (AbandonedMutexException)
        {
            // The one before was ended by force: it's this one's turn.
        }
        PictureHelper.FullSpeed();
        try
        {
            using var finder = new PictureFinder(store);
            if (a[2] == "open" && a.Length == 5)
                finder.OpenOwn(a[3], a[4]);
            else if (a[2] == "delete")
                finder.DeleteFound();
            else
                for (int i = 3; i + 6 <= a.Length; i += 6)
                    if (Enum.TryParse(a[i + 1], out PictureKind kind))
                        finder.Search(new HardwarePart(default, kind, a[i], a[i + 2], a[i + 5].Split('|', StringSplitOptions.RemoveEmptyEntries), a[i + 3], Chip: a[i + 4]), more: a[2] == "more");
            return finder._noHelper ? 4 : 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return 2; // the folder can't be written to
        }
        finally
        {
            store.Say("", "");
            running.ReleaseMutex();
        }
    }

    private readonly PictureStore _store;
    private readonly PictureFetch _fetch;
    private readonly Dictionary<string, FoundPart> _found;
    private readonly Queue<long> _searches = new();
    private readonly bool _isLater;
    private PictureHelper? _helper;
    private bool _noHelper, _noPhotos;

    private PictureFinder(PictureStore store)
    {
        _store = store;
        _isLater = DateTime.UtcNow - store.WrittenAt > TimeSpan.FromDays(1);
        _fetch = new PictureFetch();
        _found = store.Read();
    }

    public void Dispose()
    {
        _helper?.Dispose();
        _fetch.Dispose();
    }

    // ---- Searching -----------------------------------------------------------------------------

    private void Search(HardwarePart part, bool more)
    {
        var before = _found.GetValueOrDefault(part.Key) ?? new FoundPart("", 0, "", []);
        string? model = before.Model;
        var fresh = new List<(FoundPicture Picture, int Score)>();

        // After every picture, so the window can show it. Until the search is over, it doesn't say what was searched for:
        // if it never gets there, it begins again another time.
        void Keep(string words = "", int next = 0, string problem = "", bool isAll = false)
        {
            if (more && words.Length == 0)
                (words, next) = (before.Words, before.Next);
            var found = fresh.OrderByDescending(f => f.Score).Select(f => f.Picture);
            // The user's own stay, whatever is searched for. The others do until there are new ones, or it's certain that there are none.
            var pictures = more ? before.Pictures.Concat(found) : fresh.Count > 0 || isAll ? found.Concat(before.Pictures.Where(p => p.From == Own)) : before.Pictures;
            _found[part.Key] = new FoundPart(words, next, problem, pictures.DistinctBy(p => p.Id).ToList(), model);
            _store.Write(_found);
        }

        // Shops have one photo for all sizes of a product, and often the same as other shops. A much larger copy is sharper, so that's a choice too.
        bool IsThere(FoundPicture picture) => _store.Load(picture.Id) is { } it && fresh.Select(f => f.Picture).Concat(more ? before.Pictures : [])
            .Any(p => picture.Width < p.Width * 1.3 && _store.Load(p.Id)?.LooksLike(it) == true);

        Keep();
        // A card the lists don't know may be in them another day.
        if (part.Chip.Length > 0 && !more && (model is null || model.Length == 0 && _isLater))
        {
            _store.Say(part.Key, "Looking up which model it is");
            model = CardLists.Find(part.Key, part.Chip, address => _fetch.Get(address, "text/plain", CardLists.Most)) ?? model;
            if (model is { Length: > 0 })
                Keep();
        }
        if (part.Chip.Length > 0 && model is { Length: > 0 } && part.Name != part.Words.FirstOrDefault()) // else it's the user's own words that are wanted
            part = HardwareParts.Known(part, model);
        string words = "", problem = "";
        int next = 0;
        try
        {
            foreach (string search in more ? [before.Words] : part.Words)
            {
                words = search;
                _store.Say(part.Key, $"Searching for “{search}”");
                (var hits, next) = PictureSearch.Read(Ask(part, PictureSearch.Address(search, more ? before.Next : 0)), part.Kind, part.Name, search, part.Family);
                hits = hits.Take(MostProducts).ToList();
                for (int i = 0; i < hits.Count; i++)
                {
                    _store.Say(part.Key, $"Cutting out {i + 1} of {hits.Count}: {hits[i].Title}");
                    if (Best(hits[i], part) is not { } best || IsThere(best.Picture))
                        continue;
                    fresh.Add(best);
                    Keep();
                }
                if (fresh.Count > 0)
                    break; // the wider search is for when this one finds nothing
            }
        }
        catch (PictureFetch.Failed e)
        {
            (words, next) = ("", 0); // so it's tried again another time
            problem = e.Code != HttpStatusCode.TooManyRequests ? $"The search didn't work: {e.Message}." : e.Said.Contains("TOO_FAST") ? "The database is busy." :
                "The database allows about 20 searches a day, and today's are used up.";
            problem += more ? " Try again later." : " MiniMon tries again later."; // see HardwarePictures.TryAgain
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException)
        {
            (problem, next) = ("The search didn't work: the database's answer made no sense.", 0); // it would be the same the next time
        }
        bool isCertain = problem.Length == 0; // what wasn't found isn't there

        // Of processors shops show the box, so there it's what MiniMon begins with. For the rest it's better than nothing: until a search finds something, if that one couldn't be done.
        if (!more && fresh.Count == 0 && (isCertain || before.Pictures.All(p => p.From == Own)))
            foreach (var photo in KnownPhotos.Of(part))
            {
                if (_noPhotos)
                    break;
                _store.Say(part.Key, $"Getting a free photo: {photo.Title}");
                if (Get(photo.Address, photo.Title, part, photo) is not { } one)
                    continue;
                fresh.Add((one.Picture, 0));
                Keep();
            }
        if (isCertain && fresh.Count == 0)
            problem = more ? "Nothing more was found." : part.Words.Length == 0 ? "The photo couldn't be had just now." : "Nothing was found. Try other words, such as the model on its box.";
        Keep(words, next, problem, isAll: isCertain && part.Words.Length > 0);
    }

    /// <summary>The database's answer. It allows two searches in 30 seconds, so the third waits.</summary>
    private byte[] Ask(HardwarePart part, string address)
    {
        for (int attempt = 0; ; attempt++)
        {
            while (_searches.Count > 1 && Stopwatch.GetElapsedTime(_searches.Peek()) is var ago && ago < TimeSpan.FromSeconds(31))
            {
                _store.Say(part.Key, $"Waiting {Math.Ceiling(31 - ago.TotalSeconds):0} seconds: the database allows two searches in 30");
                Thread.Sleep(1000);
            }
            if (_searches.Count > 1)
                _searches.Dequeue();
            _searches.Enqueue(Stopwatch.GetTimestamp());
            try
            {
                return _fetch.Get(address, "application/json", 2_000_000);
            }
            catch (PictureFetch.Failed e) when (e.Code == HttpStatusCode.TooManyRequests && e.Said.Contains("TOO_FAST") && attempt < 2)
            {
                _searches.Enqueue(Stopwatch.GetTimestamp()); // another program or an earlier search: wait as if both were ours
            }
            catch (PictureFetch.Failed e) when (e.Code == HttpStatusCode.NotFound)
            {
                return "{}"u8.ToArray(); // how it says that it knows no such product
            }
        }
    }

    // ---- Getting the pictures --------------------------------------------------------------------

    /// <summary>The best of a product's pictures: from the front, and nothing else in it. The first that's fine is taken.</summary>
    private (FoundPicture Picture, int Score)? Best(PictureSearch.Hit hit, HardwarePart part)
    {
        (FoundPicture Picture, int Good)? best = null;
        foreach (string address in hit.Pictures)
        {
            if (Get(address, hit.Title, part) is not { } one)
                continue;
            if (best is null || one.Good > best.Value.Good)
                best = one;
            if (one.Good >= 5)
                break;
        }
        return best is { } b ? (b.Picture, hit.Score * 2 + b.Good) : null;
    }

    /// <summary>One picture, cut out and stored, and how good it is (0 to 6); null if it can't be had or has a background that can't be taken away.</summary>
    private (FoundPicture Picture, int Good)? Get(string address, string title, HardwarePart part, KnownPhoto? photo = null)
    {
        byte[] file;
        try { file = _fetch.Get(address, "image/jpeg, image/png", MostFile); }
        catch (PictureFetch.Failed e)
        {
            // Wikimedia can't be reached, or has been asked too often: then the next one isn't asked for.
            _noPhotos |= photo is not null && e.Code is null or HttpStatusCode.TooManyRequests;
            return null; // or it's gone, as shops' pictures are at times
        }
        if (PictureFile.KindOf(file) is not ("PNG" or "JPEG") || Cut(file, photo?.Area is null ? PictureWork.CutOrRefuse : PictureWork.Whole) is not { Picture: { } picture } cut)
            return null;
        if (photo is not null)
            picture = photo.Within(picture);
        else if (part.Family == DriveModels.Stick)
            picture = Lying(picture);
        string id = PictureStore.IdOf(address), host = new Uri(address).Host;
        _store.Save(id, picture);
        int good = PictureSearch.Shape(part.Kind, picture.Width, picture.Height, part.Family) + (cut.Sure ? 2 : 0) + (Math.Max(picture.Width, picture.Height) >= 380 ? 1 : 0);
        string from = string.Join('.', host.Split('.').TakeLast(2)).Replace("neweggimages", "newegg").Replace("bbystatic", "bestbuy").Replace("walmartimages", "walmart");
        return (new FoundPicture(id, title, from, photo?.Credit ?? "", picture.Width, picture.Height, cut.Sure), good);
    }

    /// <summary>
    /// An M.2 SSD that stands upright in its photo, laid down. What's written on them can mostly be read with the contacts on the right,
    /// so the end with more gold goes there; if neither has any, that's the lower one, as they're mostly held.
    /// </summary>
    internal static Pixels Lying(Pixels stick)
    {
        if (stick.Height < stick.Width * 1.8)
            return stick;
        int Gold(int from, int to)
        {
            int found = 0;
            for (int i = from * stick.Width; i < to * stick.Width; i++)
            {
                int v = stick.Data[i], r = v >> 16 & 255, g = v >> 8 & 255, b = v & 255;
                if (v >>> 24 > 200 && r > 130 && r > b + 60 && g > b + 25 && r >= g)
                    found++;
            }
            return found;
        }
        int end = stick.Height / 8;
        return stick.Turned(Gold(0, end) > Gold(stick.Height - end, stick.Height) ? 1 : 3);
    }

    private void DeleteFound()
    {
        foreach (var (key, part) in _found.ToList())
        {
            var own = part.Pictures.Where(p => p.From == Own).ToList();
            if (own.Count > 0)
                _found[key] = new FoundPart("", 0, "", own);
            else
                _found.Remove(key);
        }
        _store.Write(_found);
    }

    private void OpenOwn(string key, string path)
    {
        var before = _found.GetValueOrDefault(key) ?? new FoundPart("", 0, "", []);
        _store.Say(key, $"Cutting out {Path.GetFileName(path)}");
        string problem = "";
        var pictures = before.Pictures.ToList();
        try
        {
            var info = new FileInfo(path);
            if (info.Length > PictureFile.MostBytes)
                problem = "That file is larger than 25 MB.";
            else if (Cut(File.ReadAllBytes(path), PictureWork.CutOrKeep) is not { Picture: { } picture } cut)
                problem = "MiniMon can't open that file. It takes PNG and JPEG pictures.";
            else
            {
                string id = PictureStore.IdOf($"{path}|{info.Length}|{info.LastWriteTimeUtc.Ticks}");
                _store.Save(id, picture);
                pictures.RemoveAll(p => p.Id == id);
                pictures.Insert(0, new FoundPicture(id, Path.GetFileNameWithoutExtension(path), Own, "", picture.Width, picture.Height, cut.Sure));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem = "MiniMon can't read that file.";
        }
        _found[key] = before with { Pictures = pictures, Problem = problem };
        _store.Write(_found);
    }

    /// <summary>In the closed-off helper. Where Windows doesn't let one start, here: but never with an administrator's rights.</summary>
    private PictureWork.Cut? Cut(byte[] file, byte what)
    {
        if (_helper is null && !_noHelper)
        {
            _helper = PictureHelper.Start();
            _noHelper = _helper is null;
        }
        try
        {
            return _helper is not null ? PictureWork.Read(_helper.Ask(what, file, TimeSpan.FromSeconds(30))) :
                OrdinaryRights.IsElevated ? null : PictureWork.Read(PictureWork.Do(what, file));
        }
        catch (Exception e) when (e is IOException or TimeoutException)
        {
            // This picture was too much for it. The next one gets a new helper.
            _helper?.Dispose();
            _helper = null;
            return null;
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException)
        {
            return null; // damaged, or not a picture
        }
    }
}
