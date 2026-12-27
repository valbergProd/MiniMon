using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;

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
            const int elevationType = 18, limited = 3; // TokenElevationType, TokenElevationTypeLimited
            using var identity = WindowsIdentity.GetCurrent();
            return GetTokenInformation(identity.Token, elevationType, out int type, sizeof(int), out _) && type == limited;
        }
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
            ByExplorer(program, line, folder);
            return true;
        }
        catch (Exception e) when (e is Win32Exception or COMException or TargetInvocationException or InvalidCastException or NullReferenceException or IOException or MissingMemberException)
        {
            return false; // no Explorer, say
        }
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
