using Microsoft.Win32;

namespace MiniMon;

/// <summary>
/// Whether a program is a game, for the FPS overlay over games that run in a window (one that fills
/// its screen is taken for a game anyway). A game is one Windows itself has recognized (the Game
/// Bar's list), one chosen for game sessions, or one the user has said is a game; and not one the
/// user has said isn't.
/// </summary>
internal static class KnownGames
{
    private static HashSet<string> _byWindows = new(StringComparer.OrdinalIgnoreCase);
    private static long? _readAt; // when, Environment.TickCount64

    /// <summary>
    /// The file names of the games Windows has recognized on this PC: the Game Bar keeps them in
    /// HKCU\System\GameConfigStore\Children, each with the exe it was matched to. Read again every minute.
    /// </summary>
    public static IReadOnlySet<string> RecognizedByWindows
    {
        get
        {
            if (_readAt is long at && Environment.TickCount64 - at < 60_000)
                return _byWindows;
            _readAt = Environment.TickCount64;
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var children = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
                foreach (var name in children?.GetSubKeyNames() ?? Array.Empty<string>())
                {
                    using var child = children!.OpenSubKey(name);
                    if (child?.GetValue("MatchedExeFullPath") is string exe && exe.Length > 0 && child.GetValue("Type") is null or 1)
                        found.Add(Path.GetFileName(exe));
                }
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException)
            {
                // Not readable: only the user's own games, then.
            }
            return _byWindows = found;
        }
    }

    public static bool IsGame(string program, AppSettings settings)
    {
        string name = Path.GetFileName(program);
        bool Listed(List<string> list) => list.Contains(name, StringComparer.OrdinalIgnoreCase);
        if (Listed(settings.NotGames))
            return false;
        return Listed(settings.OverlayGames) || Listed(settings.Games) || RecognizedByWindows.Contains(name);
    }

    /// <summary>Whether the user has said what a program is.</summary>
    public static bool IsChosen(string program, AppSettings settings) =>
        settings.OverlayGames.Concat(settings.NotGames).Contains(Path.GetFileName(program), StringComparer.OrdinalIgnoreCase);

    // What's often in front, and never a game.
    private static readonly HashSet<string> OrdinaryApps = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "ApplicationFrameHost", "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "SystemSettings", "Taskmgr", "notepad", "WindowsTerminal", "cmd", "powershell", "pwsh",
        "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi", "arc",
        "claude", "ChatGPT", "Discord", "Slack", "ms-teams", "Teams", "WhatsApp", "Telegram", "Signal", "Zoom", "OUTLOOK", "olk", "Spotify", "obs64", "vlc",
        "Code", "Cursor", "devenv", "rider64", "idea64", "WINWORD", "EXCEL", "POWERPNT", "ONENOTE",
        "steam", "steamwebhelper", "EpicGamesLauncher", "Battle.net", "EADesktop", "UbisoftConnect", "GalaxyClient",
    };

    /// <summary>Whether a program is a browser, chat, launcher or the like.</summary>
    public static bool IsOrdinaryApp(string program) => OrdinaryApps.Contains(Path.GetFileNameWithoutExtension(program));

    /// <summary>The user says a program is a game, or isn't.</summary>
    public static void Set(string program, bool game, AppSettings settings)
    {
        string name = Path.GetFileName(program);
        settings.OverlayGames.RemoveAll(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        settings.NotGames.RemoveAll(n => n.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (game != IsGame(program, settings))
            (game ? settings.OverlayGames : settings.NotGames).Add(name);
    }
}
