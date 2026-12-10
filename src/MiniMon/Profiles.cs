using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiniMon;

/// <summary>
/// The user's saved appearances, to switch between: one text file each, in
/// %APPDATA%\MiniMon\profiles. What's in them is up to the window (see MainForm.CaptureProfile).
/// </summary>
internal static class Profiles
{
    private static string Folder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniMon", "profiles");

    private static string FileOf(string name) => Path.Combine(Folder, name + ".ini");

    /// <summary>A name that can be a file's: without the characters that can't be in one.</summary>
    public static string CleanName(string name) =>
        string.Concat(name.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim().TrimEnd('.');

    public static string[] Names()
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

    public static bool Exists(string name) => File.Exists(FileOf(name));

    public static string Load(string name) => File.ReadAllText(FileOf(name));

    public static void Save(string name, string profile)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FileOf(name), profile);
    }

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
    public static string FromFile(string text)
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

        bool IsOurs(string key) => key is "Design" or "Transparency" or "TextTransparency" || key.StartsWith("Color.", StringComparison.Ordinal)
            || key.StartsWith("Look.", StringComparison.Ordinal) || key.StartsWith("Text.", StringComparison.Ordinal);
        var ours = lines.Where(l => IsOurs(l.Key) && l.Value.Length <= 300 && !(l.Key + l.Value).Any(char.IsControl)).ToList();
        if (ours.Count == 0)
            throw new FormatException("There's no MiniMon profile in the file.");
        return string.Join('\n', ours.Select(l => $"{l.Key}={l.Value}"));
    }

    public static void Delete(string name) => File.Delete(FileOf(name));
}
