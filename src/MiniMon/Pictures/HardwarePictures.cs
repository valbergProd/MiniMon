using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace MiniMon;

/// <summary>What the user has said about one part's picture.</summary>
/// <param name="Id">The picture they chose, <see cref="HardwarePictures.Drawing"/>, or "" for the best that was found.</param>
/// <param name="Words">What they want to have searched for, or "" for what MiniMon makes of the hardware.</param>
internal readonly record struct PictureChoice(string Id, string Words);

/// <summary>
/// The pictures of this PC's hardware, as MiniMon shows them: found on the internet, the user's own, or drawn. Finding
/// them is another process's work (see <see cref="PictureFinder"/>); this starts it and follows what it leaves in the folder.
/// </summary>
internal sealed partial class HardwarePictures : IPicturePainter, IDisposable
{
    /// <summary>A choice: no photo.</summary>
    public const string Drawing = "drawing";

    private readonly AppSettings _settings;
    private readonly PictureStore _store = new(Folder);
    private readonly System.Windows.Forms.Timer _follow = new() { Interval = 300 };
    private List<HardwarePart>? _parts, _named;
    private Dictionary<string, FoundPart>? _found;
    private ShownPicture[]? _shown;

    /// <summary>Not among the settings, which may follow the user from PC to PC. (Unless it's told not to look, Windows' function says nothing if the folder isn't there yet.)</summary>
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "MiniMon", "Pictures");

    /// <summary>Other pictures are shown, or there are more to choose from, or a search got a step further.</summary>
    public event Action? Changed;

    /// <param name="parts">What's in the PC, for the tests; else it's found out when it's needed.</param>
    public HardwarePictures(AppSettings settings, List<HardwarePart>? parts = null)
    {
        (_settings, _parts) = (settings, parts);
        _follow.Tick += (_, _) => Follow();
        _again.Tick += (_, _) => FindNew();
        _tidy.Tick += (_, _) =>
        {
            _tidy.Stop();
            ForgetSizes();
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        };
    }

    public void Dispose()
    {
        _follow.Dispose();
        _again.Dispose();
        _tidy.Dispose();
        _search?.Dispose();
        _work?.Dispose();
        foreach (var picture in _ready)
            picture.Dispose();
        _ready.Clear();
        ForgetModels();
    }

    // ---- What there is -----------------------------------------------------------------------

    /// <summary>What this PC has of <see cref="PicturePart"/>, in that order. The card's model may have been looked up meanwhile.</summary>
    public IReadOnlyList<HardwarePart> Parts => _named ??= (_parts ??= HardwareParts.Read(_settings.GpuName))
        .Select(p => p.Chip.Length > 0 && FoundOf(p)?.Model is { Length: > 0 } model ? HardwareParts.Known(p, model) : p).ToList();

    /// <summary>Null if this PC doesn't have it.</summary>
    public HardwarePart? this[PicturePart part] => Parts.FirstOrDefault(p => p.Part == part);

    /// <summary>The sensors have found another graphics card than the one from last time.</summary>
    public void CardChanged()
    {
        if (_parts is null)
            return;
        _parts = null;
        Forget();
        FindNew();
    }

    private Dictionary<string, FoundPart> Found => _found ??= _store.Read();

    public FoundPart? FoundOf(HardwarePart part) => Found.GetValueOrDefault(part.Key);

    /// <summary>The pictures the user can choose from: with the search off, just their own.</summary>
    public IReadOnlyList<FoundPicture> ChoicesOf(HardwarePart part) =>
        FoundOf(part)?.Pictures.Where(p => _settings.PicturesOn || p.From == PictureFinder.Own).ToList() ?? [];

    /// <summary>Whether a picture only looks like the product, as far as MiniMon can tell: it's a photo of another, or the shop's title doesn't have all of its name.</summary>
    public bool IsAlike(HardwarePart part, FoundPicture picture) => picture.From != PictureFinder.Own && (picture.Credit.Length > 0 ? picture.Title != part.Model :
        ChoiceOf(part).Words.Length == 0 && !(part.IsExact && PictureSearch.IsSame(picture.Title, part, isFirst: FoundOf(part)?.Words == part.Words.FirstOrDefault())));

    public PictureChoice ChoiceOf(HardwarePart part) => _settings.PictureChoices.GetValueOrDefault(part.Key, new PictureChoice("", ""));

    /// <summary>What is searched for: the user's words, or those that MiniMon thinks fit.</summary>
    public string WordsOf(HardwarePart part) => ChoiceOf(part).Words is { Length: > 0 } own ? own : part.Words.FirstOrDefault("");

    /// <summary>The picture of a part: the chosen one, or the best that was found, or a drawing. For one that isn't there it's empty, and takes no room.</summary>
    public ShownPicture ShownOf(PicturePart part)
    {
        _shown ??= Enum.GetValues<PicturePart>().Select(p => this[p] is { } there ? Pick(there) : new ShownPicture("", 0, 0)).ToArray();
        return _shown[(int)part];
    }

    private ShownPicture Pick(HardwarePart part)
    {
        string chosen = ChoiceOf(part).Id;
        var all = ChoicesOf(part);
        if (chosen != Drawing)
            foreach (var picture in all.Where(p => p.Id == chosen).Concat(_settings.PicturesOn ? all : []))
                if (Source(picture.Id) is { } pixels)
                    return new(picture.Id, pixels.Width, pixels.Height);
        var size = Drawings.SizeOf(part);
        return new(Drawings.IdOf(part), size.Width, size.Height);
    }

    private void Forget() => (_shown, _found, _named, _fromAbove) = (null, null, null, null);

    /// <summary>
    /// The motherboard's picture for the live one, and its size: the picture the user has chosen, or else the best that was taken from
    /// straight above, or a drawing. There's one even if the PC doesn't say which motherboard it has.
    /// </summary>
    public (ShownPicture Picture, string Family) BoardFromAbove
    {
        get
        {
            if (_fromAbove is { } ready)
                return ready;
            var part = this[PicturePart.Board] ?? HardwareParts.AnyBoard;
            string chosen = ChoiceOf(part).Id;
            var shown = ShownOf(PicturePart.Board);
            var all = ChoicesOf(part);
            if (shown.Width <= 0 || chosen != Drawing && !(chosen.Length > 0 && shown.Id == chosen))
                shown = all.Select(p => (p.Id, Pixels: Source(p.Id))).Where(p => p.Pixels is not null && BoardPlan.IsFromAbove(p.Pixels))
                    .Select(p => new ShownPicture(p.Id, p.Pixels!.Width, p.Pixels.Height)).FirstOrDefault();
            if (shown.Width <= 0)
                shown = new(Drawings.IdOf(part), Drawings.SizeOf(part).Width, Drawings.SizeOf(part).Height);
            return (_fromAbove = (shown, part.Family)).Value;
        }
    }

    private (ShownPicture, string)? _fromAbove;

    // ---- What the user wants -----------------------------------------------------------------

    /// <summary>Whether there's somewhere to show pictures, or the window where they're chosen is open. Only then it searches by itself: nothing is sent for someone who has none.</summary>
    public bool Needed
    {
        get => _needed;
        set
        {
            bool begins = value && !_needed;
            _needed = value;
            if (begins)
                FindNew();
        }
    }

    private bool _needed;

    /// <summary>Whether pictures come from the internet. Turned on, it searches for what has never been searched for.</summary>
    public bool On
    {
        get => _settings.PicturesOn;
        set
        {
            if (value == _settings.PicturesOn)
                return;
            _settings.PicturesOn = value;
            _settings.Save();
            Problem = "";
            if (!value)
                StopSearch();
            Forget();
            FindNew();
            Changed?.Invoke();
        }
    }

    // What the other process goes on for: a search only while it's wanted, the rest until it's done.
    private Leash? _search, _work;
    private bool _isWork, _findAfter;

    /// <summary>Off is off, also for a search that has begun: it ends as soon as nobody wants it.</summary>
    private void StopSearch()
    {
        _search?.Dispose();
        _search = null;
        _again.Stop();
        _wentWrong = 0;
        if (!IsSearching || _isWork)
            return;
        for (int i = 0; i < 100 && PictureFinder.IsRunning; i++)
            Thread.Sleep(5);
        _follow.Stop();
        Doing = ("", "");
    }

    public void Choose(HardwarePart part, string id) => Keep(part, ChoiceOf(part) with { Id = id });

    private void Keep(HardwarePart part, PictureChoice choice)
    {
        if (choice == new PictureChoice("", ""))
            _settings.PictureChoices.Remove(part.Key);
        else
            _settings.PictureChoices[part.Key] = choice;
        _settings.Save();
        (_shown, _fromAbove) = (null, null);
        Changed?.Invoke();
    }

    /// <summary>Whether a search for it was gone through to the end, and for the user's words if they have any.</summary>
    private bool WasSearched(HardwarePart part) => FoundOf(part) is { } found &&
        (ChoiceOf(part).Words is { Length: > 0 } own ? found.Words == own : part.Words.Length > 0 ? found.Words.Length > 0 : found.Pictures.Any(p => p.From != PictureFinder.Own));

    /// <summary>Searches for what's new in the PC, if pictures are needed and may come from the internet. What was searched for once isn't again, unless that was interrupted.</summary>
    private void FindNew()
    {
        _again.Stop();
        _findAfter = IsSearching; // one at a time: then that's next
        if (!_settings.PicturesOn || !_needed || IsSearching)
            return;
        var fresh = Parts.Where(p => !WasSearched(p)).DistinctBy(p => p.Key).ToList();
        if (fresh.Count > 0)
            Start(fresh[0].Key, PictureFinder.Find(_store, _search ??= new Leash(), fresh.Select(Asked)));
    }

    private readonly System.Windows.Forms.Timer _again = new();
    private int _wentWrong; // how many times in a row

    /// <summary>When it searches again by itself for what it couldn't search for; null if there's nothing like that.</summary>
    public TimeSpan? TriesAgainIn => _again.Enabled ? TimeSpan.FromMilliseconds(_again.Interval) : null;

    /// <summary>
    /// A search is over. If it went wrong, that may be for now: Windows has just started and isn't connected yet, or the database has had enough
    /// searches for today. So it's tried again, after a longer wait each time: 1, 5, 25 minutes, 2 hours, and then every 10.
    /// </summary>
    private void TryAgain()
    {
        _again.Stop();
        if (!_settings.PicturesOn || Parts.All(WasSearched))
        {
            _wentWrong = 0;
            return;
        }
        _again.Interval = (int)TimeSpan.FromMinutes(Math.Min(600, Math.Pow(5, _wentWrong++))).TotalMilliseconds;
        _again.Start();
    }

    /// <summary>Searches for a part (again), from now on with these words; without any, for what MiniMon makes of the hardware.</summary>
    public void Search(HardwarePart part, string words)
    {
        words = HardwareParts.Safe(words);
        // The best of the new ones, not the one that was chosen among the old.
        Keep(part, new PictureChoice("", words == part.Words.FirstOrDefault("") ? "" : words));
        Start(part.Key, PictureFinder.Find(_store, _search ??= new Leash(), [Asked(part)]));
    }

    public void More(HardwarePart part) => Start(part.Key, PictureFinder.More(_store, _search ??= new Leash(), Asked(part)));

    /// <summary>One of the user's own files. It doesn't wait for a search, which can take minutes: that goes on afterwards, with what it hasn't got to.</summary>
    public void Open(HardwarePart part, string file)
    {
        if (IsSearching && !_isWork)
        {
            StopSearch();
            _findAfter = true;
        }
        _own = (part.Key, Found.GetValueOrDefault(part.Key)?.Pictures.Select(p => p.Id).ToHashSet() ?? []);
        Start(part.Key, PictureFinder.Open(_store, _work ??= new Leash(), part, file), isWork: true);
    }

    /// <summary>Whether there's anything from the internet on this PC.</summary>
    public bool HasFound => Found.Values.Any(f => f.Words.Length > 0 || f.Model is not null || f.Pictures.Any(p => p.From != PictureFinder.Own));

    /// <summary>Deletes everything from the internet, and gets no more of it. The user's own pictures stay.</summary>
    public void Delete()
    {
        _settings.PicturesOn = false;
        _settings.Save();
        StopSearch();
        Forget();
        Start("", PictureFinder.Delete(_store, _work ??= new Leash()), isWork: true);
    }

    private (string Key, HashSet<string> Before)? _own; // a file of the user's is being opened: it's chosen when it's there

    /// <summary>With the user's words, if they have any: then those say what's a good find, too.</summary>
    private HardwarePart Asked(HardwarePart part) => ChoiceOf(part).Words is { Length: > 0 } own ? part with { Words = [own], Name = own } : part;

    // ---- While it searches -------------------------------------------------------------------

    private long _started;
    private DateTime _startedAt;
    private bool _seen;

    public bool IsSearching => _follow.Enabled;

    /// <summary>What it's doing, and for which part.</summary>
    public (string Key, string Doing) Doing { get; private set; }

    /// <summary>Why the search couldn't even be started, or "".</summary>
    public string Problem { get; private set; } = "";

    private void Start(string key, bool started, bool isWork = false)
    {
        (_started, _startedAt, _seen, _isWork) = (Environment.TickCount64, DateTime.UtcNow, false, isWork);
        Doing = started ? (key, "Starting") : ("", "");
        Problem = started ? "" : OrdinaryRights.CantLower ? "First turn off “Run as administrator” for MiniMon.exe: it's under Compatibility in the file's properties. MiniMon only searches without those rights." : "MiniMon couldn't start its search.";
        _follow.Enabled = started;
        if (!started && !isWork)
            TryAgain();
        Changed?.Invoke();
    }

    /// <summary>Takes over what the other process has written since.</summary>
    private void Follow()
    {
        bool running = PictureFinder.IsRunning;
        _seen |= running;
        bool wrote = _store.WrittenAt > _startedAt;
        // It may be over before it's been seen; if it never came, something keeps it from starting.
        bool over = !running && (_seen || wrote || Environment.TickCount64 - _started > 20_000);
        if (over)
        {
            _follow.Stop();
            if (!wrote)
                Problem = _seen ? $"MiniMon can't write to {Folder}." : "MiniMon couldn't start its search.";
            else if (_store.Status(_startedAt).Key.Length > 0)
                Problem = "The search ended before it was done.";
        }
        var doing = over ? ("", "") : _store.Status(_startedAt) is { Key.Length: > 0 } status ? status : Doing;
        bool changed = over || doing != Doing || _store.WrittenAt != _readAt;
        Doing = doing;
        if (!changed)
            return;
        if (_store.WrittenAt != _readAt)
        {
            _readAt = _store.WrittenAt;
            Forget();
        }
        if (over && _own is var (key, before))
        {
            _own = null;
            if (Found.GetValueOrDefault(key)?.Pictures.FirstOrDefault(p => p.From == PictureFinder.Own && !before.Contains(p.Id)) is { } own && Parts.FirstOrDefault(p => p.Key == key) is { } part)
                Choose(part, own.Id);
        }
        if (over && _findAfter)
            FindNew();
        else if (over)
            TryAgain();
        Changed?.Invoke();
    }

    private DateTime _readAt;

    // ---- Drawing them ------------------------------------------------------------------------

    /// <summary>A picture at the size it's shown in, and in its color now.</summary>
    private sealed class Ready(string id, Pixels plain) : IDisposable
    {
        public string Id => id;
        public Pixels Plain => plain;
        public readonly Tint.Tones Tones = Tint.Tones.Of(plain);
        public readonly Bitmap Picture = new(plain.Width, plain.Height, PixelFormat.Format32bppArgb);
        public (int? Color, int Strength, int Level)? Drawn;
        public long Used;

        /// <summary>Its outline and glow, if it has any, and how far that reaches.</summary>
        public Bitmap? Around;
        public int Reach;
        private readonly DistanceField _far = new();
        private int _measured = -1;
        private object? _around;

        public Bitmap Surrounded(PictureLook look, float scale, int reach, Color color)
        {
            object wanted = (reach, scale, look.Outline, look.OutlineColor ?? color, look.Glow, look.GlowStrength, look.GlowColor ?? color);
            if (Around is not null && wanted.Equals(_around))
                return Around;
            if (_measured != reach)
            {
                _far.Measure(plain.Data, plain.Width, plain.Height, reach);
                _far.Trim();
            }
            (_measured, _around, Reach) = (reach, wanted, reach);
            var size = new Size(plain.Width + 2 * reach, plain.Height + 2 * reach);
            var pixels = new int[size.Width * size.Height];
            Surround.Paint(_far.Values, pixels, pixels.Length, Surround.WidthOf(look, scale), look.OutlineColor ?? color, look.Glow * scale, look.GlowStrength, look.GlowColor ?? color);
            if (Around?.Size != size)
            {
                Around?.Dispose();
                Around = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
            }
            var bits = Around.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, bits.Scan0, pixels.Length);
            Around.UnlockBits(bits);
            return Around;
        }

        public void Dispose()
        {
            Picture.Dispose();
            Around?.Dispose();
        }
    }

    private const int MostReady = 20; // one for each part in the window, and in the window where they're chosen, and those in modules

    private readonly List<Ready> _ready = [];
    private readonly Dictionary<string, WeakReference<Pixels>> _sources = [];
    private readonly System.Windows.Forms.Timer _tidy = new() { Interval = 5000 }; // a while after a picture was sized: .NET would leave the large one lying around for long

    /// <summary>A picture in full size: null if it's gone. It's only kept until the memory is needed, as it's rarely used again.</summary>
    public Pixels? Source(string id)
    {
        if (_sources.TryGetValue(id, out var kept) && kept.TryGetTarget(out var pixels))
            return pixels;
        pixels = PictureStore.IsId(id) ? _store.Load(id) : Parts.Append(HardwareParts.AnyBoard).Append(HardwareParts.AnyChip).FirstOrDefault(p => Drawings.IdOf(p) == id) is { } part ? Drawings.Draw(part) : null;
        if (pixels is not null)
            _sources[id] = new WeakReference<Pixels>(pixels);
        return pixels;
    }

    /// <summary>While the window's edges are dragged, the pictures are stretched from the size they had: to size them properly takes too long for each step of that.</summary>
    public bool Hurried { get; set; }

    /// <summary>A picture at that size; or while the user is in a hurry, at the one it had.</summary>
    /// <returns>Null if it was deleted meanwhile: the next time it's looked for, there's another.</returns>
    private Ready? ReadyFor(Size size, ShownPicture shown, out bool stretched)
    {
        stretched = false;
        var ready = _ready.Find(r => r.Id == shown.Id && r.Plain.Width == size.Width && r.Plain.Height == size.Height);
        if (ready is null && Hurried && _ready.Where(r => r.Id == shown.Id && r.Drawn is not null).MaxBy(r => r.Used) is { } last)
        {
            stretched = true;
            return last;
        }
        if (ready is null)
        {
            if (Source(shown.Id) is not { } source)
                return null;
            if (_ready.Count >= MostReady && _ready.MinBy(r => r.Used) is { } oldest)
            {
                _ready.Remove(oldest);
                oldest.Dispose();
            }
            _ready.Add(ready = new Ready(shown.Id, source.Sized(size.Width, size.Height)));
            _tidy.Stop();
            _tidy.Start();
        }
        ready.Used = Environment.TickCount64;
        return ready;
    }

    /// <summary>Draws a part's picture. The colored ones are kept, so this is only work when a value has changed.</summary>
    public void Paint(Graphics g, Rectangle area, ShownPicture shown, PictureLook look, Level now, int warmFrom, int hotAbove, Palette palette)
    {
        if (area.Width < 1 || area.Height < 1 || ReadyFor(area.Size, shown, out bool stretched) is not { } ready)
            return;
        if (stretched)
        {
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(ready.Picture, area);
            g.Restore(state);
            return;
        }
        var color = Tint.ColorOf(now, look, warmFrom, hotAbove, palette);
        const int steps = 4; // to a row of pixels
        int level = look.Fill && now.Load is int full ? (int)Math.Round(Math.Clamp(full, 0, 100) / 100.0 * area.Height * steps) : area.Height * steps;
        var wanted = (color?.ToArgb(), look.Strength, level);
        if (ready.Drawn != wanted)
        {
            Tint.Into(ready.Picture, ready.Plain, ready.Tones, color, look.Strength / 100.0, level / (double)(area.Height * steps));
            ready.Drawn = wanted;
        }
        var before = g.Save();
        g.InterpolationMode = InterpolationMode.NearestNeighbor; // pixel for pixel
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(ready.Picture, area);
        g.Restore(before);
    }
}
