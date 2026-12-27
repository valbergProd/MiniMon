using System.Diagnostics;
using System.Net;

namespace MiniMon;

/// <summary>
/// The MiniMon that finds pictures: a process of its own with ordinary rights, there only while it searches. It asks the database, gets the
/// pictures, has the closed-off helper cut them out, and leaves plain pixels in the folder where the MiniMon that shows them looks (<see cref="PictureStore"/>).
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
        OrdinaryRights.Start(Environment.ProcessPath!, [Argument, store.Folder, leash.Name, what, .. parts.SelectMany(p => new[] { p.Key, p.Kind.ToString(), p.Name, p.Family, string.Join('|', p.Words) })]);

    // ---- The process itself --------------------------------------------------------------------

    /// <param name="a">The folder, the leash (or nothing: it goes on until it's done), what to do, and for each part: key, kind, name, family, words.</param>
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
                for (int i = 3; i + 5 <= a.Length; i += 5)
                    if (Enum.TryParse(a[i + 1], out PictureKind kind))
                        finder.Search(new HardwarePart(default, kind, a[i], a[i + 2], a[i + 4].Split('|', StringSplitOptions.RemoveEmptyEntries), a[i + 3]), more: a[2] == "more");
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
    private PictureHelper? _helper;
    private bool _noHelper;

    private PictureFinder(PictureStore store)
    {
        _store = store;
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
            _found[part.Key] = new FoundPart(words, next, problem, pictures.DistinctBy(p => p.Id).ToList());
            _store.Write(_found);
        }

        Keep();
        string words = "";
        try
        {
            int next = 0;
            if (part.Words.Length == 0)
                foreach (var photo in KnownPhotos.Of(part.Family) ?? [])
                {
                    _store.Say(part.Key, $"Getting a free photo: {photo.Title}");
                    if (Get(photo.Address, photo.Title, photo.Credit, part.Kind) is not { } one)
                        continue;
                    fresh.Add((one.Picture, 0));
                    break;
                }
            foreach (string search in more ? [before.Words] : part.Words)
            {
                words = search;
                _store.Say(part.Key, $"Searching for “{search}”");
                (var hits, next) = PictureSearch.Read(Ask(part, PictureSearch.Address(search, more ? before.Next : 0)), part.Kind, part.Name, search);
                hits = hits.Take(MostProducts).ToList();
                for (int i = 0; i < hits.Count; i++)
                {
                    _store.Say(part.Key, $"Cutting out {i + 1} of {hits.Count}: {hits[i].Title}");
                    if (Best(hits[i], part.Kind) is not { } best)
                        continue;
                    fresh.Add(best);
                    Keep();
                }
                if (fresh.Count > 0)
                    break; // the wider search is for when this one finds nothing
            }
            Keep(words, next, fresh.Count > 0 ? "" : more ? "Nothing more was found." : part.Words.Length == 0 ? "The photo couldn't be had just now." :
                "Nothing was found. Try other words, such as the model on its box.", isAll: part.Words.Length > 0);
        }
        catch (PictureFetch.Failed e)
        {
            Keep(problem: e.Code != HttpStatusCode.TooManyRequests ? $"The search didn't work: {e.Message}." : e.Said.Contains("TOO_FAST") ? "The database is busy. Try again in a minute." :
                "The database allows about 20 searches a day, and today's are used up. Try again tomorrow.");
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException)
        {
            Keep(words, problem: "The search didn't work: the database's answer made no sense."); // it would be the same the next time
        }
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
    private (FoundPicture Picture, int Score)? Best(PictureSearch.Hit hit, PictureKind kind)
    {
        (FoundPicture Picture, int Good)? best = null;
        foreach (string address in hit.Pictures)
        {
            if (Get(address, hit.Title, "", kind) is not { } one)
                continue;
            if (best is null || one.Good > best.Value.Good)
                best = one;
            if (one.Good >= 5)
                break;
        }
        return best is { } b ? (b.Picture, hit.Score * 2 + b.Good) : null;
    }

    /// <summary>One picture, cut out and stored, and how good it is (0 to 6); null if it can't be had or has a background that can't be taken away.</summary>
    private (FoundPicture Picture, int Good)? Get(string address, string title, string credit, PictureKind kind)
    {
        byte[] file;
        try { file = _fetch.Get(address, "image/jpeg, image/png", MostFile); }
        catch (PictureFetch.Failed) { return null; } // gone, as shops' pictures are at times
        if (PictureFile.KindOf(file) is not ("PNG" or "JPEG") || Cut(file, PictureWork.CutOrRefuse) is not { Picture: { } picture } cut)
            return null;
        string id = PictureStore.IdOf(address), host = new Uri(address).Host;
        _store.Save(id, picture);
        int good = PictureSearch.Shape(kind, picture.Width, picture.Height) + (cut.Sure ? 2 : 0) + (Math.Max(picture.Width, picture.Height) >= 380 ? 1 : 0);
        string from = string.Join('.', host.Split('.').TakeLast(2)).Replace("neweggimages", "newegg").Replace("bbystatic", "bestbuy").Replace("walmartimages", "walmart");
        return (new FoundPicture(id, title, from, credit, picture.Width, picture.Height, cut.Sure), good);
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
                OrdinaryRights.IsElevated ? null : PictureWork.Do(file, what == PictureWork.CutOrKeep);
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
