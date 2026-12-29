using System.Security.AccessControl;
using System.Security.Principal;

namespace MiniMon;

/// <summary>
/// The task "MiniMon (admin)" in Windows' Task Scheduler, which starts MiniMon as administrator without Windows asking. It's
/// made by tools\admin-shortcut.ps1: that's the installer's last choice, or the user by hand. Whatever is in MiniMon.exe's
/// place is started that way too. So where a program without those rights can change the file, MiniMon says so once, and
/// offers to remove the task.
/// </summary>
internal static class AdminTask
{
    public const string Name = "MiniMon (admin)";

    /// <summary>Task Scheduler's folder of tasks, where this one is. The checks put a made-up one here: they never touch a real task.</summary>
    internal static Func<object> Tasks = () =>
    {
        var type = Type.GetTypeFromProgID("Schedule.Service") ?? throw new InvalidOperationException("Windows' Task Scheduler isn't there.");
        dynamic service = Activator.CreateInstance(type)!;
        service.Connect();
        return service.GetFolder(@"\");
    };

    /// <summary>The program the task starts, or null if there's no such task, or nothing to ask about it.</summary>
    public static string? Program()
    {
        try
        {
            dynamic folder = Tasks();
            string path = folder.GetTask(Name).Definition.Actions.Item(1).Path;
            return path;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Whether the task starts this program: the same file, never an older copy somewhere else.</summary>
    internal static bool Starts(string? taskProgram, string? program)
    {
        if (string.IsNullOrWhiteSpace(taskProgram) || string.IsNullOrWhiteSpace(program))
            return false;
        try
        {
            return string.Equals(Path.GetFullPath(taskProgram), Path.GetFullPath(program), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Starts the task, if there is one and it starts this program. If it's already running, the task's "ignore new
    /// instance" setting makes this a no-op. False on any problem: then MiniMon just runs without admin rights.
    /// </summary>
    public static bool Run(string? program)
    {
        try
        {
            dynamic folder = Tasks();
            dynamic task = folder.GetTask(Name);
            string path = task.Definition.Actions.Item(1).Path;
            if (!Starts(path, program))
                return false;
            task.Run(null);
            return true;
        }
        catch
        {
            return false; // task missing, Task Scheduler unavailable, or the run was refused
        }
    }

    /// <summary>Removes the task, if it starts this program: another copy's task is left alone. It takes an administrator's rights, which MiniMon has when the task started it.</summary>
    /// <returns>Null when the task is gone, or why it's still there.</returns>
    public static string? Remove(string? program)
    {
        try
        {
            dynamic folder = Tasks();
            string path = folder.GetTask(Name).Definition.Actions.Item(1).Path;
            if (!Starts(path, program))
                return "it starts another MiniMon than this one.";
            folder.DeleteTask(Name, 0);
            return null;
        }
        catch (FileNotFoundException)
        {
            return null; // there's no such task
        }
        catch (Exception e)
        {
            return e.Message;
        }
    }

    /// <summary>The desktop shortcut that tools\admin-shortcut.ps1 makes. It only starts the task, so without the task it does nothing.</summary>
    /// <returns>Whether there was one, and it's gone.</returns>
    public static bool RemoveShortcut(string desktop)
    {
        string shortcut = Path.Combine(desktop, Name + ".lnk");
        try
        {
            if (!File.Exists(shortcut))
                return false;
            File.Delete(shortcut);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // ---- who can change the file ---------------------------------------------------------------

    /// <summary>Administrators, Windows itself, and Windows' own installer: who can put something in a program's place anyway.</summary>
    private static readonly SecurityIdentifier[] Trusted =
    {
        new(WellKnownSidType.BuiltinAdministratorsSid, null), new(WellKnownSidType.LocalSystemSid, null),
        new("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464"),
    };

    /// <summary>What it takes to put another file in one's place, or to give oneself the right to. The last two are "all" and "write" as Windows writes them in some folders.</summary>
    private const FileSystemRights Changes = FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles
        | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership | (FileSystemRights)0x10000000 | (FileSystemRights)0x40000000;

    /// <summary>
    /// Whether a program without an administrator's rights could put another file in this one's place: the file or its folder
    /// belongs to, or can be written to by, someone other than administrators and Windows. Under Program Files that's nobody;
    /// where the installer puts MiniMon, it's the user. False where Windows doesn't say: MiniMon claims nothing it can't see.
    /// </summary>
    public static bool OthersCanChange(string program)
    {
        try
        {
            return Lets(new FileInfo(program).GetAccessControl()) || Path.GetDirectoryName(program) is { Length: > 0 } folder && Lets(new DirectoryInfo(folder).GetAccessControl());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException or System.Security.SecurityException)
        {
            return false;
        }
    }

    private static bool Lets(FileSystemSecurity security)
    {
        if (security.GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner && !Trusted.Contains(owner))
            return true; // who owns it can give themselves any right to it
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
        {
            // One that's only handed down to what's inside says nothing about this one.
            if (rule.AccessControlType == AccessControlType.Allow && (rule.FileSystemRights & Changes) != 0 && (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0
                && rule.IdentityReference is SecurityIdentifier who && !Trusted.Contains(who))
                return true;
        }
        return false;
    }

    // ---- the question ------------------------------------------------------------------------

    /// <summary>
    /// Whether to tell the user about the task: MiniMon has an administrator's rights, the task starts this very program, a
    /// program without those rights can change it, and the user hasn't said to keep it. The cheap questions come first.
    /// </summary>
    public static bool IsToAsk(bool elevated, bool keeps, string? program, Func<string?> taskProgram, Func<string, bool> othersCanChange) =>
        elevated && !keeps && program is not null && Starts(taskProgram(), program) && othersCanChange(program);

    public const string StopText = "Stop starting as administrator", KeepText = "Keep it";

    /// <summary>What MiniMon says about the task, with the two answers. Closing it is no answer: MiniMon asks again the next time.</summary>
    public static TaskDialogPage Notice(string program, out TaskDialogButton stop, out TaskDialogButton keep)
    {
        stop = new TaskDialogButton(StopText);
        keep = new TaskDialogButton(KeepText);
        return new TaskDialogPage
        {
            Caption = "MiniMon",
            Heading = "MiniMon starts as administrator without Windows asking",
            Text = "A task in Windows does that, for the CPU and RAM temperatures and FPS. The installer set it up, or admin-shortcut.ps1.\n\n"
                + "It's less safe than it looks. MiniMon is in a folder that programs can change without administrator rights:\n"
                + Path.GetDirectoryName(program) + "\n"
                + "One that puts itself in MiniMon.exe's place there is started as administrator too, and Windows doesn't ask.\n\n"
                + "Without the task, MiniMon starts with ordinary rights. When you want those readings, choose \"Show the CPU temperature…\" in its menu, and Windows asks.",
            Footnote = "Keep it: MiniMon doesn't ask again. To stop later, uninstall MiniMon, or run admin-shortcut.ps1 -Remove.",
            Icon = TaskDialogIcon.Shield,
            Buttons = { stop, keep },
            DefaultButton = keep,
            AllowCancel = true,
        };
    }

    /// <summary>What MiniMon says when the task is gone.</summary>
    public static string Removed(string program, bool shortcutToo) =>
        "MiniMon no longer starts as administrator. It keeps the rights it has now until you close it.\n\n"
        + "When you want the CPU and RAM temperatures or FPS, choose \"Show the CPU temperature…\" in the menu, and Windows asks."
        + (shortcutToo ? $"\n\nThe desktop shortcut \"{Name}\" only started that task, so it's removed too. Start MiniMon from:\n{program}" : "");
}
