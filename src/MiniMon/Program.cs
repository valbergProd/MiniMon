using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MiniMon;

internal static class Program
{
    /// <summary>Created by tools\admin-shortcut.ps1; runs this exe with highest privileges.</summary>
    private const string AdminTaskName = "MiniMon (admin)";

    /// <summary>Set when MiniMon has been updated, or is to use a newer .NET: this exe is started again when it has closed.</summary>
    internal static string? RestartWith;

    /// <summary>With the id of the MiniMon this one replaces, which is on its way out.</summary>
    internal const string AfterArgument = "--after";

    [STAThread]
    private static int Main(string[] args)
    {
        // Started by MiniMon itself, for the pictures of the hardware: to search for them, and to open what was found.
        if (args is [PictureFinder.Argument, ..])
            return PictureFinder.Run(args[1..]);
        if (args is [PictureHelper.Argument])
            return PictureHelper.Serve(PictureWork.Do);

        // The installer, or its uninstaller: the MiniMon that runs is asked to close.
        if (args is ["--exit"])
        {
            AskToExit();
            return 0;
        }

        // The uninstaller, after that: what only Windows' own functions can remove. The pictures themselves it deletes itself.
        if (args is ["--forget"])
        {
            PictureHelper.Forget();
            return 0;
        }

        // Started by the MiniMon this one replaces: it's on its way out.
        if (args is ["--updated", var before] && int.TryParse(before, out int pid))
        {
            WaitForExit(pid);
            Updates.CleanUp(Environment.ProcessPath!);
            Updates.TellWindows(Environment.ProcessPath!);
        }

        // The same, started as administrator for the temperatures (see MainForm.StartElevated).
        if (args is [AfterArgument, var last] && int.TryParse(last, out int id))
            WaitForExit(id);

        // Started without admin rights (e.g. double-clicked) while the admin task exists:
        // hand over to the task so CPU/DIMM temperatures work, without a UAC prompt.
        if (!OrdinaryRights.IsElevated && TryRunAdminTask())
        {
            BringExistingToFront(waitMs: 3000);
            return 0;
        }

        // One instance only: two copies would double the sensor polling.
        bool isFirst;
        Mutex mutex;
        try
        {
            mutex = new Mutex(true, @"Local\MiniMon.SingleInstance", out isFirst);
        }
        catch (UnauthorizedAccessException)
        {
            // The mutex belongs to an elevated MiniMon, so one is already running.
            BringExistingToFront(waitMs: 0);
            return 0;
        }

        using (mutex)
        {
            if (!isFirst)
            {
                BringExistingToFront(waitMs: 0);
                return 0;
            }

            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());

            // Updated: the new exe now, with the same rights as this one (it waits for this one to be gone).
            if (RestartWith is string exe)
            {
                mutex.ReleaseMutex();
                try
                {
                    using var next = Process.Start(new ProcessStartInfo(exe, $"--updated {Environment.ProcessId}") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
                {
                    // Not started: the user starts it, as usual.
                }
            }
        }
        return 0;
    }

    private static void WaitForExit(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            process.WaitForExit(20_000);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Gone already.
        }
    }

    /// <summary>Asks the MiniMon that runs to close, as if Exit were chosen, and waits a while for it to have.</summary>
    private static void AskToExit()
    {
        var window = FindWindow(null, "MiniMon");
        if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out int owner) == 0)
            return;
        PostMessage(window, MainForm.ExitMessage, IntPtr.Zero, IntPtr.Zero);
        var deadline = Environment.TickCount64 + 10_000;
        while (Environment.TickCount64 < deadline && FindWindow(null, "MiniMon") == window)
            Thread.Sleep(100);
        WaitForExit(owner);
    }

    /// <summary>
    /// Starts the admin task if it exists and points at this exe. If it is already running,
    /// the task's "ignore new instance" setting makes this a no-op. Returns false on any problem,
    /// in which case MiniMon just runs normally without admin rights.
    /// </summary>
    private static bool TryRunAdminTask()
    {
        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");
            if (type is null)
                return false;
            dynamic service = Activator.CreateInstance(type)!;
            service.Connect();
            dynamic task = service.GetFolder(@"\").GetTask(AdminTaskName);

            // Only hand over to the same exe, never to an older copy somewhere else.
            string taskExe = task.Definition.Actions.Item(1).Path;
            if (!string.Equals(Path.GetFullPath(taskExe), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                return false;

            task.Run(null);
            return true;
        }
        catch
        {
            return false; // task missing, Task Scheduler unavailable, or the run was refused
        }
    }

    /// <summary>
    /// Brings an already running (possibly elevated) MiniMon to the front. Allowed because
    /// this process was just started by the user and may pass on foreground rights.
    /// </summary>
    private static void BringExistingToFront(int waitMs)
    {
        var deadline = Environment.TickCount64 + waitMs;
        int self = Environment.ProcessId;
        do
        {
            // It may be in the tray, with no window to see: ask it to come out.
            var window = FindWindow(null, "MiniMon");
            if (window != IntPtr.Zero && GetWindowThreadProcessId(window, out int owner) != 0 && owner != self)
            {
                AllowSetForegroundWindow(owner);
                if (PostMessage(window, MainForm.ShowMessage, IntPtr.Zero, IntPtr.Zero))
                    return;
            }
            foreach (var p in Process.GetProcessesByName("MiniMon"))
            {
                using (p)
                {
                    if (p.Id == self || p.MainWindowHandle == IntPtr.Zero)
                        continue;
                    AllowSetForegroundWindow(p.Id);
                    SetForegroundWindow(p.MainWindowHandle);
                    return;
                }
            }
            Thread.Sleep(100);
        }
        while (Environment.TickCount64 < deadline);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string title);

    [DllImport("user32.dll")]
    private static extern int GetWindowThreadProcessId(IntPtr hWnd, out int processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
