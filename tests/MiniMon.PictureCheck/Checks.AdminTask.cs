using MiniMon;

namespace PictureCheck;

/// <summary>A made-up folder of tasks, which looks to MiniMon as Task Scheduler's own does. Public, so that MiniMon is let in.</summary>
public sealed class MadeUpTasks
{
    /// <summary>What the task starts. Null: there's no task.</summary>
    public string? Program;
    public int Runs, Deletes;
    /// <summary>As when MiniMon has no administrator's rights.</summary>
    public bool Refuses;

    public MadeUpTask GetTask(string name) => name == "MiniMon (admin)" && Program is not null ? new MadeUpTask(this) : throw new FileNotFoundException();

    public void DeleteTask(string name, int flags)
    {
        if (Refuses)
            throw new UnauthorizedAccessException("Access is denied.");
        Deletes++;
        Program = null;
    }
}

public sealed class MadeUpTask
{
    private readonly MadeUpTasks _all;
    public MadeUpTask(MadeUpTasks all) => _all = all;
    public MadeUpTask Definition => this;
    public MadeUpTask Actions => this;
    public MadeUpTask Item(int number) => this;
    public string Path => _all.Program!;
    public void Run(object? with) => _all.Runs++;
}

/// <summary>The task that starts MiniMon as administrator: when MiniMon tells about it, and that only this copy's own is started or removed.</summary>
internal static partial class Checks
{
    /// <summary>With a made-up task: Windows' Task Scheduler is never asked, and no task of this PC is touched.</summary>
    private static void TheAdminTask(string work)
    {
        var real = AdminTask.Tasks;
        var tasks = new MadeUpTasks();
        AdminTask.Tasks = () => tasks;
        try
        {
            string here = Path.Combine(Directory.CreateDirectory(Path.Combine(work, "task")).FullName, "MiniMon.exe"), other = @"C:\Somewhere else\MiniMon.exe";
            System.IO.File.WriteAllText(here, "not a program");

            Check("no task: none is found or started, and there's nothing to remove", AdminTask.Program() is null && !AdminTask.Run(here) && AdminTask.Remove(here) is null && tasks is { Runs: 0, Deletes: 0 });
            tasks.Program = other;
            Check("another copy's task: it's found", AdminTask.Program() == other);
            Check("another copy's task: it isn't started", !AdminTask.Run(here) && tasks.Runs == 0);
            Check("another copy's task: it isn't removed, and MiniMon says why", AdminTask.Remove(here) is { Length: > 0 } && tasks is { Deletes: 0, Program: not null });
            tasks.Program = here.ToUpperInvariant();
            Check("this copy's task, in other letters: it's started", AdminTask.Run(here) && tasks.Runs == 1);
            tasks.Refuses = true;
            Check("a task that Windows won't remove: MiniMon says why, and it's still there", AdminTask.Remove(here) == "Access is denied." && tasks is { Deletes: 0, Program: not null });
            tasks.Refuses = false;
            Check("this copy's task: it's removed", AdminTask.Remove(here) is null && tasks is { Deletes: 1, Program: null });
            Check("nothing to compare with: it's not the same file", !AdminTask.Starts(other, null) && !AdminTask.Starts(null, other) && !AdminTask.Starts("", ""));
            Check("a path that goes out and in again is the same file", AdminTask.Starts(Path.Combine(work, "task", "..", "task", "MiniMon.exe"), here));

            Check("a file of the user's own: others than administrators can change it", AdminTask.OthersCanChange(here));
            Check("one of Windows' own: they can't", !AdminTask.OthersCanChange(Path.Combine(Environment.SystemDirectory, "kernel32.dll")));
            Check("a file that isn't there: MiniMon claims nothing", !AdminTask.OthersCanChange(Path.Combine(work, "task", "none.exe")));

            Func<string?> own = () => here, none = () => null, elsewhere = () => other;
            bool Asks(bool elevated, bool keeps, Func<string?> task, bool changeable) => AdminTask.IsToAsk(elevated, keeps, here, task, _ => changeable);
            Check("the question: asked when MiniMon's own task starts it from a folder others can change", Asks(true, false, own, true));
            Check("the question: not without an administrator's rights", !Asks(false, false, own, true));
            Check("the question: not after \"Keep it\"", !Asks(true, true, own, true));
            Check("the question: not without a task", !Asks(true, false, none, true));
            Check("the question: not for another copy's task", !Asks(true, false, elsewhere, true));
            Check("the question: not where only administrators can change MiniMon", !Asks(true, false, own, false));
            Check("the question: not when MiniMon doesn't know where it is", !AdminTask.IsToAsk(true, false, null, own, _ => true));
            int asked = 0;
            AdminTask.IsToAsk(false, false, here, () => { asked++; return here; }, _ => { asked++; return true; });
            AdminTask.IsToAsk(true, true, here, () => { asked++; return here; }, _ => { asked++; return true; });
            Check("the question: Task Scheduler isn't asked when the answer is no anyway", asked == 0);

            var page = AdminTask.Notice(here, out var stop, out var keep);
            Check("the notice: it names the folder MiniMon is in", page.Text!.Contains(Path.GetDirectoryName(here)!) && page.Heading!.Contains("administrator"));
            Check("the notice: two answers, and Enter gives the one that leaves the task alone", page.Buttons.Count == 2 && page.Buttons[0] == stop && page.Buttons[1] == keep
                && stop.Text == "Stop starting as administrator" && keep.Text == "Keep it" && page.DefaultButton == keep && page.AllowCancel);
            Check("afterwards: the shortcut is named only when it went too", AdminTask.Removed(here, true).Contains(here) && !AdminTask.Removed(here, false).Contains("shortcut"));

            string desktop = Directory.CreateDirectory(Path.Combine(work, "desktop")).FullName, shortcut = Path.Combine(desktop, "MiniMon (admin).lnk"), usual = Path.Combine(desktop, "MiniMon.lnk");
            System.IO.File.WriteAllText(usual, "");
            Check("no shortcut to the task: nothing is removed", !AdminTask.RemoveShortcut(desktop) && System.IO.File.Exists(usual));
            System.IO.File.WriteAllText(shortcut, "");
            Check("the shortcut to the task goes, and the usual one stays", AdminTask.RemoveShortcut(desktop) && !System.IO.File.Exists(shortcut) && System.IO.File.Exists(usual));

            if (WouldChangeSettings())
                return;
            string ini = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiniMon", "settings.ini");
            var settings = AppSettings.Load();
            Check("no answer yet: the settings say nothing about it", settings.Save() && !System.IO.File.ReadAllText(ini).Contains("KeepAdminTask") && !AppSettings.Load().KeepAdminTask);
            settings.KeepAdminTask = true;
            Check("\"Keep it\" is remembered", settings.Save() && System.IO.File.ReadAllText(ini).Contains("KeepAdminTask=True") && AppSettings.Load().KeepAdminTask);
            settings.KeepAdminTask = false;
            settings.Save();
        }
        finally
        {
            AdminTask.Tasks = real;
        }
    }
}
