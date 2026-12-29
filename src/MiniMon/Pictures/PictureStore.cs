using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiniMon;

/// <summary>A picture that was found, with its background gone.</summary>
/// <param name="Id">Its file's name: made from the address it came from, so the same picture isn't kept twice.</param>
/// <param name="Title">What the product is called where it was found.</param>
/// <param name="From">Where that was: "newegg.com", or "your own".</param>
/// <param name="Credit">Who made it and under which license, for free photos.</param>
internal sealed record FoundPicture(string Id, string Title, string From, string Credit, int Width, int Height, bool Sure);

/// <summary>What was found for one product.</summary>
/// <param name="Words">What was searched for last; "" until that search is over.</param>
/// <param name="Next">Where the next page of the answer begins, or 0 if there's no more.</param>
/// <param name="Problem">Why there's nothing, or not more, in words for the user; "" if all went well.</param>
/// <param name="Model">What a graphics card turned out to be called; "" if the lists don't know it, and null if it hasn't been looked up.</param>
internal sealed record FoundPart(string Words, int Next, string Problem, IReadOnlyList<FoundPicture> Pictures, string? Model = null);

/// <summary>
/// The folder with the pictures that were found: found.json says what they are, and each one is a file of plain pixels. The process
/// that searches writes them, with ordinary rights. MiniMon, which may have an administrator's, only reads them, and takes nothing for granted.
/// </summary>
internal sealed class PictureStore(string folder)
{
    private const uint Mark = 0x31504D4D; // "MMP1"
    private const int MostText = 512 * 1024;

    /// <summary>
    /// The pictures this one has read of in the list, or written: only those are its to remove. A file it knows nothing of may be
    /// a picture of the user's own, from a list that was lost.
    /// </summary>
    private readonly HashSet<string> _known = new();

    public string Folder => folder;

    private string Index => Path.Combine(folder, "found.json");

    /// <summary>The list as it was last written, for when the list itself is damaged or can't be read.</summary>
    private string LastIndex => Index + WholeFile.Before;
    private string StatusFile => Path.Combine(folder, "status.json");
    private string FileOf(string id) => Path.Combine(folder, id + ".pixels");

    /// <summary>When something was last found, or not found.</summary>
    public DateTime WrittenAt
    {
        get
        {
            try { return File.GetLastWriteTimeUtc(Index); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return default; }
        }
    }

    // ---- What was found ----------------------------------------------------------------------

    public Dictionary<string, FoundPart> Read()
    {
        var all = Read(Index, out bool whole);
        // Damaged, in use or gone: the one that was written with it. If that's no better, what could be read counts.
        if (!whole && Read(LastIndex, out bool same) is var last && same)
            all = last;
        _known.UnionWith(all.Values.SelectMany(p => p.Pictures).Select(p => p.Id));
        return all;
    }

    /// <param name="whole">The file is there, and all of it was read.</param>
    private static Dictionary<string, FoundPart> Read(string path, out bool whole)
    {
        var all = new Dictionary<string, FoundPart>();
        whole = false;
        try
        {
            if (Text(path) is not byte[] text)
                return all;
            using var json = JsonDocument.Parse(text);
            foreach (var part in json.RootElement.GetProperty("parts").EnumerateObject())
            {
                var pictures = part.Value.GetProperty("pictures").EnumerateArray().Select(p => new FoundPicture(
                    p.GetProperty("id").GetString() ?? "", Plain(p.GetProperty("title").GetString()), Plain(p.GetProperty("from").GetString()), Plain(p.GetProperty("credit").GetString()),
                    p.GetProperty("width").GetInt32(), p.GetProperty("height").GetInt32(), p.GetProperty("sure").GetBoolean())).Where(p => IsId(p.Id) && p.Width > 0 && p.Height > 0).ToList();
                string? model = part.Value.TryGetProperty("model", out var called) ? HardwareParts.Safe(Plain(called.GetString())) : null;
                all[part.Name] = new FoundPart(Plain(part.Value.GetProperty("words").GetString()), part.Value.GetProperty("next").GetInt32(), Plain(part.Value.GetProperty("problem").GetString()), pictures, model);
            }
            whole = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            // Damaged, or in use: what could be read is all there is of this one.
        }
        return all;
    }

    public void Write(IReadOnlyDictionary<string, FoundPart> all)
    {
        var text = new MemoryStream();
        using (var json = new Utf8JsonWriter(text, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteStartObject("parts");
            foreach (var (key, part) in all)
            {
                json.WriteStartObject(key);
                if (part.Model is not null)
                    json.WriteString("model", part.Model);
                json.WriteString("words", part.Words);
                json.WriteNumber("next", part.Next);
                json.WriteString("problem", part.Problem);
                json.WriteStartArray("pictures");
                foreach (var p in part.Pictures)
                {
                    json.WriteStartObject();
                    json.WriteString("id", p.Id);
                    json.WriteString("title", p.Title);
                    json.WriteString("from", p.From);
                    json.WriteString("credit", p.Credit);
                    json.WriteNumber("width", p.Width);
                    json.WriteNumber("height", p.Height);
                    json.WriteBoolean("sure", p.Sure);
                    json.WriteEndObject();
                }
                json.WriteEndArray();
                json.WriteEndObject();
            }
            json.WriteEndObject();
            json.WriteEndObject();
        }
        var list = text.ToArray();
        if (list.Length > MostText)
            throw new IOException("The list of pictures is too long."); // Read takes no more: it would count as damaged from then on
        Replace(Index, list, onDisk: true);
        Replace(LastIndex, list, onDisk: true);

        // Pictures nobody asks for any more: of those this one knows, not whatever else is in the folder.
        var used = all.Values.SelectMany(p => p.Pictures).Select(p => p.Id).ToHashSet();
        foreach (string id in _known.Except(used).ToList())
            try { File.Delete(FileOf(id)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        _known.IntersectWith(used);
        _known.UnionWith(used);
    }

    // ---- The pictures ------------------------------------------------------------------------

    public static string IdOf(string address) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address)), 0, 8).ToLowerInvariant();

    public static bool IsId(string id) => Regex.IsMatch(id, "^[0-9a-f]{16}$");

    public void Save(string id, Pixels picture)
    {
        var file = new byte[12 + picture.Data.Length * 4];
        BinaryPrimitives.WriteUInt32LittleEndian(file, Mark);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(4), picture.Width);
        BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(8), picture.Height);
        MemoryMarshal.AsBytes(picture.Data.AsSpan()).CopyTo(file.AsSpan(12));
        Replace(FileOf(id), file);
        _known.Add(id);
    }

    /// <summary>The picture, or null if its file is gone or isn't what it should be.</summary>
    public Pixels? Load(string id)
    {
        if (!IsId(id))
            return null;
        try
        {
            var info = new FileInfo(FileOf(id));
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                return null;
            using var file = info.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var head = new byte[12];
            file.ReadExactly(head);
            int width = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(4)), height = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(8));
            if (BinaryPrimitives.ReadUInt32LittleEndian(head) != Mark || width is < 1 or > PictureWork.MostSide || height is < 1 or > PictureWork.MostSide || file.Length != 12 + width * height * 4)
                return null;
            var pixels = new int[width * height];
            file.ReadExactly(MemoryMarshal.AsBytes(pixels.AsSpan()));
            return new Pixels(width, height, pixels);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // ---- How far the search is ---------------------------------------------------------------

    /// <summary>What the search is doing for which product; "" when it's done. One that was stopped leaves the last it did.</summary>
    /// <param name="since">What was said before that doesn't count.</param>
    public (string Key, string Doing) Status(DateTime since = default)
    {
        try
        {
            if (Text(StatusFile) is not byte[] text || File.GetLastWriteTimeUtc(StatusFile) < since)
                return ("", "");
            using var json = JsonDocument.Parse(text);
            return (json.RootElement.GetProperty("key").GetString() ?? "", Plain(json.RootElement.GetProperty("doing").GetString()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return ("", ""); // it's being written: next time
        }
    }

    public void Say(string key, string doing)
    {
        var text = new MemoryStream();
        using (var json = new Utf8JsonWriter(text))
        {
            json.WriteStartObject();
            json.WriteString("key", key);
            json.WriteString("doing", doing);
            json.WriteEndObject();
        }
        try { Replace(StatusFile, text.ToArray()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it's only what the window says
    }

    // ---- Files -------------------------------------------------------------------------------

    private static byte[]? Text(string path)
    {
        var info = new FileInfo(path);
        return info.Exists && info.Length <= MostText && (info.Attributes & FileAttributes.ReparsePoint) == 0 ? File.ReadAllBytes(path) : null;
    }

    /// <summary>All of the new file or all of the old one, never half of it.</summary>
    /// <param name="onDisk">Not until it's on the disk: after a power cut, a file can have its length and nothing in it.</param>
    private void Replace(string path, byte[] content, bool onDisk = false)
    {
        Directory.CreateDirectory(folder);
        string beside = path + ".new";
        using (var file = new FileStream(beside, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(content);
            file.Flush(onDisk);
        }
        for (int attempt = 0; ; attempt++)
            try
            {
                File.Move(beside, path, overwrite: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && attempt < 20)
            {
                Thread.Sleep(25); // MiniMon is reading it
            }
    }

    /// <summary>Texts from the internet, before they're shown: one line, no odd characters, not endless.</summary>
    internal static string Plain(string? text)
    {
        text = Regex.Replace(text ?? "", @"[\p{C}\p{Zl}\p{Zp}\uFFFD\s]+", " ").Trim();
        return text.Length <= 200 ? text : text[..200].TrimEnd() + "…";
    }
}
