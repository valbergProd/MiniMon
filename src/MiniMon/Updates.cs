using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MiniMon;

/// <summary>A release of MiniMon on GitHub: its version, what's new, and its MiniMon.exe.</summary>
/// <param name="ExeSha256">The exe's checksum as GitHub has it, lowercase hex, if it says.</param>
/// <param name="Needs">The oldest .NET it runs on, if it says (see <see cref="Updates.NeedsIn"/>).</param>
internal sealed record Release(Version Version, string Name, string Notes, string Page, string? ExeUrl, long ExeSize, string? ExeSha256, Version? Needs);

/// <summary>
/// Newer versions of MiniMon: it asks GitHub for the latest release, and can put the new MiniMon.exe in
/// place of its own. Only GitHub's own address is asked, and nothing is sent but the version that runs.
/// </summary>
internal static class Updates
{
    private const string Repository = "valbergProd/MiniMon";
    public const string ExeName = "MiniMon.exe";

    /// <summary>Where the installer lists MiniMon for Windows: its AppId, in installer\MiniMon.iss.</summary>
    private const string InstalledKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{6E0C2C1B-5B7E-4D4B-9C3A-6C1D2F3A9B10}_is1";

    /// <summary>Where the latest release is told, and where its files may come from.</summary>
    internal static string LatestUrl = $"https://api.github.com/repos/{Repository}/releases/latest";
    internal static string DownloadsFrom = $"https://github.com/{Repository}/releases/download/";
    public static readonly string ReleasesPage = $"https://github.com/{Repository}/releases/latest";

#if UPDATE_TEST
    // A test build asks a release server on this PC instead.
    static Updates()
    {
        if (Environment.GetEnvironmentVariable("MINIMON_TEST_RELEASES") is { Length: > 0 } latest)
        {
            LatestUrl = latest;
            DownloadsFrom = new Uri(latest).GetLeftPart(UriPartial.Authority) + "/";
        }
    }
#endif

    /// <summary>The version that runs.</summary>
    public static Version Current { get; } = Normalize(typeof(Updates).Assembly.GetName().Version ?? new Version(0, 0));

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    private static readonly Lazy<HttpClient> Client = new(() =>
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("MiniMon", Current.ToString()));
        return client;
    });

    /// <summary>Asks GitHub for the latest release.</summary>
    /// <exception cref="HttpRequestException">No answer, or not one that's a release.</exception>
    public static async Task<Release> LatestAsync(CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var response = await Client.Value.SendAsync(request, timeout.Token);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
            return Parse(json.RootElement);
        }
        catch (Exception e) when (e is JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            throw new HttpRequestException($"GitHub's answer wasn't a release ({e.Message})", e);
        }
        catch (TaskCanceledException e) when (!cancel.IsCancellationRequested)
        {
            throw new HttpRequestException("GitHub didn't answer in time.", e);
        }
    }

    /// <summary>A release, from what GitHub says about it.</summary>
    public static Release Parse(JsonElement root)
    {
        string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        string tag = Text(root, "tag_name") ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version))
            throw new FormatException($"the release's tag isn't a version: \"{tag}\"");
        string? url = null, sha = null;
        long size = 0;
        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                if (Text(asset, "name") != ExeName)
                    continue;
                url = Text(asset, "browser_download_url");
                size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out long n) ? n : 0;
                if (Text(asset, "digest") is string digest && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    sha = digest[7..].ToLowerInvariant();
            }
        }
        string notes = Text(root, "body") ?? "";
        return new Release(Normalize(version), Text(root, "name") ?? tag, notes, Text(root, "html_url") ?? ReleasesPage, url, size, sha, NeedsIn(notes));
    }

    /// <summary>
    /// The oldest .NET that a new MiniMon runs on: "Needs .NET 10.0 or newer". Its release says it, at the end of its text
    /// (tools\next-release.ps1), and its exe does, in its description (MiniMon.csproj): both from what it's built for.
    /// MiniMon doesn't put a new exe in place of its own if this PC can't start it. One from before 1.9 doesn't ask.
    /// </summary>
    internal static Version? NeedsIn(string? text) =>
        Regex.Match(text ?? "", @"Needs \.NET (\d+\.\d+) or newer", RegexOptions.RightToLeft) is { Success: true } said ? Version.Parse(said.Groups[1].Value) : null;

    /// <summary>A release's notes as plain text: no pictures, links or markup, and not how to download it.</summary>
    public static string PlainNotes(string markdown)
    {
        var lines = new List<string>();
        foreach (var raw in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (Regex.IsMatch(line, @"^#+\s*Download", RegexOptions.IgnoreCase))
                break; // the rest is for the release page
            if (Regex.IsMatch(line, @"^\s*!\["))
                continue; // a picture
            line = Regex.Replace(line, @"^#+\s*", "");
            line = Regex.Replace(line, @"!?\[([^\]]*)\]\([^)]*\)", "$1");
            line = line.Replace("**", "").Replace("__", "").Replace("`", "");
            line = Regex.Replace(line, @"^(\s*)[-*]\s+", "$1• ");
            if (line.Length == 0 && (lines.Count == 0 || lines[^1].Length == 0))
                continue;
            lines.Add(line);
        }
        return string.Join("\r\n", lines).Trim();
    }

    /// <summary>Downloads a release's MiniMon.exe into a folder, and makes sure it's that (its size, checksum and version), and that it can start here.</summary>
    /// <returns>Where it is.</returns>
    /// <exception cref="UnauthorizedAccessException">MiniMon can't write in that folder.</exception>
    public static async Task<string> DownloadAsync(Release release, string folder, IProgress<double>? progress, CancellationToken cancel)
    {
        if (release.ExeUrl is not string url || !url.StartsWith(DownloadsFrom, StringComparison.Ordinal))
            throw new InvalidDataException($"MiniMon {release.Version} has no {ExeName} to download.");
        string path = Path.Combine(folder, "MiniMon.update.exe");
        try
        {
            using (var response = await Client.Value.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel))
            {
                response.EnsureSuccessStatusCode();
                long total = response.Content.Headers.ContentLength ?? release.ExeSize;
                await using var from = await response.Content.ReadAsStreamAsync(cancel);
                await using var to = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await from.ReadAsync(buffer, cancel)) > 0)
                {
                    await to.WriteAsync(buffer.AsMemory(0, read), cancel);
                    done += read;
                    if (total > 0)
                        progress?.Report(Math.Min(1, done / (double)total));
                }
            }
            Verify(path, release);
            return path;
        }
        catch
        {
            TryDelete(path);
            throw;
        }
    }

    /// <summary>Whether a downloaded file is the release's MiniMon.exe, and this PC has the .NET it needs.</summary>
    /// <exception cref="InvalidDataException">It isn't, or it hasn't.</exception>
    public static void Verify(string path, Release release)
    {
        if (release.ExeSize > 0 && new FileInfo(path).Length != release.ExeSize)
            throw new InvalidDataException("The download isn't complete.");
        if (release.ExeSha256 is string expected)
        {
            using var stream = File.OpenRead(path);
            if (Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant() != expected)
                throw new InvalidDataException("The download isn't the file GitHub has (its checksum differs).");
        }
        var info = FileVersionInfo.GetVersionInfo(path);
        if (info.ProductName != "MiniMon" || !Version.TryParse(info.ProductVersion?.Split('+')[0], out var version) || Normalize(version) != release.Version)
            throw new InvalidDataException($"The download isn't MiniMon {release.Version}.");
        if (NeedsIn(info.Comments) is Version needs && needs > DotNet.Newest)
            throw new InvalidDataException($"MiniMon {release.Version} needs .NET {needs.Major}, which isn't on this PC.");
    }

    /// <summary>Puts the new exe in place of the one that runs, which can be renamed while it runs but not overwritten.</summary>
    public static void PutInPlace(string running, string downloaded)
    {
        string old = running + ".old";
        TryDelete(old);
        File.Move(running, old, overwrite: true);
        try
        {
            File.Move(downloaded, running);
        }
        catch
        {
            File.Move(old, running); // as it was
            throw;
        }
    }

    /// <summary>After an update: the old exe, once it has stopped running.</summary>
    public static void CleanUp(string running)
    {
        for (int i = 0; i < 20 && File.Exists(running + ".old"); i++)
        {
            if (TryDelete(running + ".old"))
                return;
            Thread.Sleep(250);
        }
    }

    /// <summary>After an update: Windows' list of installed apps shows the version that runs now, if the installer put it there.</summary>
    public static void TellWindows(string running)
    {
        try
        {
            using var installed = Registry.CurrentUser.OpenSubKey(InstalledKey, writable: true);
            if (installed?.GetValue("InstallLocation") is string folder &&
                string.Equals(folder.TrimEnd('\\'), Path.GetDirectoryName(running), StringComparison.OrdinalIgnoreCase))
            {
                installed.SetValue("DisplayVersion", Current.ToString());
                installed.SetValue("DisplayName", "MiniMon");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            // Only what the list says.
        }
    }

    /// <summary>Opens a page in the browser.</summary>
    public static void Open(string page)
    {
        try
        {
            using var browser = Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // No browser: nothing to do about it here.
        }
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
