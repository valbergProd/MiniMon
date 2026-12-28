using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace MiniMon;

/// <summary>What touches the internet and foreign files runs without an administrator's rights, also when MiniMon itself has them.</summary>
internal static class OrdinaryRights
{
    /// <summary>Whether MiniMon has an administrator's rights. (The tests say no: GitHub runs them as one.)</summary>
    public static bool IsElevated { get; internal set; } = Elevated();

    /// <summary>Whether this user is an administrator whose programs run without those rights until Windows has asked. For another, someone else would have to
    /// sign in for it, and MiniMon would run as that one: with other settings.</summary>
    public static bool CanRise
    {
        get
        {
            const int limited = 3; // TokenElevationTypeLimited
            return Elevation() == limited;
        }
    }

    /// <summary>Whether MiniMon can't start itself with ordinary rights: the user has them, but wants Windows to always run it as an administrator. Then Explorer
    /// would do that too, and Windows would ask for permission each time.</summary>
    public static bool CantLower
    {
        get
        {
            const int full = 2; // TokenElevationTypeFull
            return IsElevated && Elevation() == full && AlwaysRises(Environment.ProcessPath!);
        }
    }

    /// <summary>Whether "Run this program as an administrator" is ticked in a program's properties.</summary>
    internal static bool AlwaysRises(string program)
    {
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            try
            {
                using var key = root.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers");
                if (key?.GetValue(program) is string how && how.Contains("RUNASADMIN", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
            {
                // Then it isn't known.
            }
        }
        return false;
    }

    private static int Elevation()
    {
        const int elevationType = 18; // TokenElevationType
        using var identity = WindowsIdentity.GetCurrent();
        return GetTokenInformation(identity.Token, elevationType, out int type, sizeof(int), out _) ? type : 0;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(IntPtr token, int what, out int value, int size, out int needed);

    private static bool Elevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    /// <summary>Starts a program with the rights the user has everywhere. From a MiniMon with more, Explorer is asked to start it: then it gets Explorer's.</summary>
    /// <param name="arguments">Without quotation marks in them.</param>
    public static bool Start(string program, params string[] arguments)
    {
        string line = string.Join(' ', arguments.Select(a => $"\"{a.Replace("\"", "").TrimEnd('\\')}\""));
        string folder = Path.GetDirectoryName(program)!;
        try
        {
            if (!IsElevated)
            {
                using var process = Process.Start(new ProcessStartInfo(program, line) { UseShellExecute = false, WorkingDirectory = folder });
                return process is not null;
            }
            return !CantLower && InTime(() => ByExplorer(program, line, folder));
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            return false; // no Explorer, say
        }
    }

    /// <summary>Does something that waits for Explorer. If that has got stuck, MiniMon goes on without it.</summary>
    /// <returns>False if it went wrong. Whether it does later isn't known: then it's as if it had been started and never came.</returns>
    internal static bool InTime(Action ask, int patience = 3000)
    {
        bool worked = true;
        var asking = new Thread(() =>
        {
            try
            {
                ask();
            }
            catch (Exception)
            {
                worked = false; // no Explorer, say
            }
        }) { IsBackground = true, Name = "Explorer" };
        asking.SetApartmentState(ApartmentState.STA);
        asking.Start();
        return !asking.Join(patience) || worked;
    }

    /// <summary>Asks the desktop, which is Explorer's, to start it.</summary>
    internal static void ByExplorer(string program, string line, string folder)
    {
        var windows = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39") /* ShellWindows */)!)!;
        var byReference = new ParameterModifier(5);
        byReference[0] = byReference[1] = byReference[3] = true;
        object?[] whichWindow = [0 /* the desktop */, Type.Missing, 8 /* SWC_DESKTOP */, 0, 1 /* SWFO_NEEDDISPATCH */];
        var desktop = windows.GetType().InvokeMember("FindWindowSW", BindingFlags.InvokeMethod, null, windows, whichWindow, [byReference], null, null)!;
        var explorer = Get(Get(desktop, "Document"), "Application");
        explorer.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, explorer, [program, line, folder, "open", 1]);
    }

    private static object Get(object from, string property) => from.GetType().InvokeMember(property, BindingFlags.GetProperty, null, from, null)!;
}
