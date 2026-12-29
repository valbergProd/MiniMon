using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiniMon;

/// <summary>
/// The user's saved appearances, to switch between: one text file each, in %APPDATA%\MiniMon\profiles
/// for MiniMon itself, and \overlays for the game overlay. What's in them is up to what they're for
/// (see MainForm.CaptureProfile and <see cref="OverlaySetup"/>).
/// </summary>
internal sealed class Profiles
{
    public static readonly Profiles OfWindow = new("profiles", "MiniMon profile"), OfOverlay = new("overlays", "MiniMon overlay profile");

    private readonly string _folder, _kind;

    private Profiles(string folder, string kind) => (_folder, _kind) = (folder, kind);

    private string Folder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniMon", _folder);

    private string FileOf(string name) => Path.Combine(Folder, name + ".ini");

    /// <summary>A name that can be a file's: without the characters that can't be in one.</summary>
    public static string CleanName(string name) =>
        string.Concat(name.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim().TrimEnd('.');

    public string[] Names()
    {
        try
        {
            return Directory.GetFiles(Folder, "*.ini").Select(f => Path.GetFileNameWithoutExtension(f)!).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>(); // none saved yet
        }
    }

    public bool Exists(string name) => File.Exists(FileOf(name));

    public string Load(string name) => File.ReadAllText(FileOf(name));

    /// <summary>All of it or nothing: one that can't be written is as it was. What it was before is kept beside it (see <see cref="WholeFile"/>).</summary>
    public void Save(string name, string profile) => WholeFile.Write(FileOf(name), profile);

    // ---- files to share --------------------------------------------------------------------

    /// <summary>The profile as a JSON file's text: {"app": "MiniMon", "profile": name, "settings": {…}}.</summary>
    public static string ToJson(string name, string profile)
    {
        var settings = new JsonObject();
        foreach (var line in profile.Split('\n'))
        {
            var parts = line.Trim().Split('=', 2);
            if (parts.Length == 2)
                settings[parts[0]] = parts[1];
        }
        var file = new JsonObject { ["app"] = "MiniMon", ["version"] = 1, ["profile"] = name, ["settings"] = settings };
        return file.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    /// <summary>
    /// A profile from a JSON or config (key=value) file's text. What's in it was written by anyone:
    /// the values are checked when they're applied, and lines that aren't a profile's are left out.
    /// </summary>
    /// <exception cref="FormatException">It isn't a profile.</exception>
    public string FromFile(string text)
    {
        var lines = new List<(string Key, string Value)>();
        if (text.TrimStart().StartsWith('{'))
        {
            try
            {
                if ((JsonNode.Parse(text) as JsonObject)?["settings"] is JsonObject settings)
                    lines.AddRange(settings.Select(s => (s.Key, s.Value?.ToString() ?? "")));
            }
            catch (Exception e) when (e is JsonException or ArgumentException)
            {
                throw new FormatException("The file isn't valid JSON.", e);
            }
        }
        else
        {
            lines.AddRange(text.Split('\n').Select(l => l.Trim().Split('=', 2)).Where(p => p.Length == 2).Select(p => (p[0], p[1])));
        }

        // An overlay's has what it shows and where it is as well: that's how the two are told apart.
        if (lines.Exists(l => IsOverlays(l.Key)) != (this == OfOverlay))
            throw new FormatException($"There's no {_kind} in the file.");
        bool IsOurs(string key) => IsOverlays(key) || key is "Design" or "Transparency" or "TextTransparency" || key.StartsWith("Color.", StringComparison.Ordinal)
            || key.StartsWith("Look.", StringComparison.Ordinal) || key.StartsWith("Text.", StringComparison.Ordinal);
        var ours = lines.Where(l => IsOurs(l.Key) && l.Value.Length <= 300 && !(l.Key + l.Value).Any(char.IsControl)).ToList();
        if (ours.Count == 0)
            throw new FormatException($"There's no {_kind} in the file.");
        return string.Join('\n', ours.Select(l => $"{l.Key}={l.Value}"));
    }

    private static bool IsOverlays(string key) => key.StartsWith("Show.", StringComparison.Ordinal) || key.StartsWith("Place.", StringComparison.Ordinal);

    public void Delete(string name)
    {
        File.Delete(FileOf(name));
        File.Delete(FileOf(name) + WholeFile.Before); // what it was before goes with it
    }
}
