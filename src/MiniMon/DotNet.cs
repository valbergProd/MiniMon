using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// The .NET that MiniMon runs on: the newest Desktop Runtime on the PC when it starts (RollForward in MiniMon.csproj).
/// An update only brings a new MiniMon.exe. A newer .NET comes from Microsoft, or with MiniMon's installer.
/// </summary>
internal static class DotNet
{
    /// <summary>The oldest that Microsoft still fixes: .NET 8 and 9 got their last security fixes on 10 November 2026.</summary>
    public static readonly Version StillFixed = new(10, 0);

    /// <summary>The newest one on this PC now. It may have been installed after MiniMon started, and is used from its next start.</summary>
    public static Version Newest => NewestIn(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), @"..\..\Microsoft.WindowsDesktop.App"), Environment.Version);

    /// <param name="folder">Where the Desktop Runtimes are, each in a folder with its version as name.</param>
    /// <param name="running">The one that runs, which is there in any case.</param>
    internal static Version NewestIn(string folder, Version running)
    {
        try
        {
            // As .NET itself chooses: not a preview (such as 11.0.0-rc.1), and not a folder that's left of one that's been removed.
            return Directory.EnumerateDirectories(folder)
                .Where(path => File.Exists(Path.Combine(path, "Microsoft.WindowsDesktop.App.deps.json")))
                .Select(path => Version.TryParse(Path.GetFileName(path), out var version) ? version : running)
                .Append(running).Max()!;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return running;
        }
    }

    /// <summary>Microsoft's page for one. It's the Desktop Runtime there, under "Run desktop apps".</summary>
    public static string Page(Version version) => $"https://dotnet.microsoft.com/download/dotnet/{version.Major}.{version.Minor}/runtime";
}
