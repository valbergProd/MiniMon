using System.Text;

namespace MiniMon;

/// <summary>
/// Writes a file so that there's always all of the new one or all of the old one, never half of it: into a file of its own
/// beside it, which takes its place once it's on the disk. What was there before stays as "name.bak", to go back to if the
/// newest should turn out to be damaged.
/// </summary>
internal static class WholeFile
{
    public const string Before = ".bak";
    private const string Beside = ".new";

    /// <exception cref="IOException">It couldn't be written; so is <see cref="UnauthorizedAccessException"/>. What was there is as it was.</exception>
    public static void Write(string path, string text) => Write(path, new UTF8Encoding(false).GetBytes(text));

    /// <inheritdoc cref="Write(string, string)"/>
    public static void Write(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string beside = path + Beside;
        using (var file = new FileStream(beside, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(content);
            file.Flush(flushToDisk: true); // or a power cut right after could leave a file of the right length with nothing in it
        }
        try
        {
            for (int attempt = 0; ; attempt++)
                try
                {
                    if (File.Exists(path))
                        File.Replace(beside, path, path + Before, ignoreMetadataErrors: true);
                    else
                        File.Move(beside, path); // the first one: there's nothing to keep
                    return;
                }
                catch (IOException) when (attempt < 5)
                {
                    Thread.Sleep(20); // something is reading it just now
                }
        }
        catch
        {
            try { File.Delete(beside); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>The file's text, or if it's in use just now, a moment later.</summary>
    /// <exception cref="IOException">It can't be read; so is <see cref="UnauthorizedAccessException"/>.</exception>
    public static string Read(string path)
    {
        for (int attempt = 0; ; attempt++)
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException e) when (e is not (FileNotFoundException or DirectoryNotFoundException) && attempt < 5)
            {
                Thread.Sleep(20);
            }
    }
}
