using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace MiniMon;

internal static class Program
{
    /// <summary>Created by tools\admin-shortcut.ps1; runs this exe with highest privileges.</summary>
    private const string AdminTaskName = "MiniMon (admin)";

    [STAThread]
    private static void Main()
    {
        // Started without admin rights (e.g. double-clicked) while the admin task exists:
        // hand over to the task so CPU/DIMM temperatures work, without a UAC prompt.
        if (!IsElevated() && TryRunAdminTask())
        {
            BringExistingToFront(waitMs: 3000);
            return;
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
            return;
        }

        using (mutex)
        {
            if (!isFirst)
            {
                BringExistingToFront(waitMs: 0);
                return;
            }

            ApplicationConfiguration.Initialize();
            Application.Run(new MainForm());
        }
    }

    private static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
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
