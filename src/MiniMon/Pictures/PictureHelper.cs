using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace MiniMon;

/// <summary>
/// Starts MiniMon once more as a helper that opens foreign picture files, closed off by Windows (an AppContainer): no internet, no files but
/// MiniMon's own, no other programs, no clipboard, and only so much memory. What a harmful picture could do ends there.
/// </summary>
internal sealed unsafe class PictureHelper : IDisposable
{
    public const int MostSide = PictureFile.MostSide, MostText = 4096;
    private const uint Hello = 0x31484D4D; // "MMH1"

    private readonly SafeProcessHandle _process;
    private IntPtr _job;
    private readonly FileStream _to, _from;
    private readonly StringBuilder _said = new(); // Windows' own JPEG reader writes its warnings to the error output, .NET why it stopped

    public int Id { get; }

    // ---- The container -----------------------------------------------------------------------

    public const string Argument = "--picture-helper";
    internal static string Name { get; set; } = "MiniMon.Pictures"; // the tests have one of their own

    /// <summary>Why the last one didn't start (for the tests).</summary>
    internal static string WhyNot { get; private set; } = "";

    /// <summary>Starts one from MiniMon's own exe, or returns null if this PC doesn't let it: the exe or .NET is where the container can't read it.</summary>
    public static PictureHelper? Start()
    {
        try
        {
            string program = System.Environment.ProcessPath!;
            var container = Container();
            LetRead(program, container);
            var helper = new PictureHelper(program, Argument, container, 1L << 30);
            if (helper.Ask(PictureWork.Ready, default, TimeSpan.FromSeconds(20)).Text == "ready")
                return helper;
            helper.Dispose();
        }
        catch (Exception e) when (e is Win32Exception or IOException or TimeoutException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or InvalidOperationException)
        {
            WhyNot = e.Message; // a USB stick has no rights to give, for one
        }
        return null;
    }

    /// <summary>The container is registered with Windows once per user. The same name always gives the same one.</summary>
    private static SecurityIdentifier Container()
    {
        int result = CreateAppContainerProfile(Name, "MiniMon picture helper", "Opens pictures for MiniMon, closed off from everything else", 0, 0, out IntPtr sid);
        if (result == unchecked((int)0x800700B7)) // it's there already
            result = DeriveAppContainerSidFromAppContainerName(Name, out sid);
        Worked(result);
        try { return new SecurityIdentifier(sid); }
        finally { FreeSid(sid); }
    }

    /// <summary>When MiniMon is uninstalled.</summary>
    public static void Forget() => _ = DeleteAppContainerProfile(Name);

    /// <summary>The only folder the helper can write to.</summary>
    private static string FolderOf(SecurityIdentifier container)
    {
        Worked(GetAppContainerFolderPath(container.Value, out IntPtr path));
        try { return Marshal.PtrToStringUni(path)!; }
        finally { Marshal.FreeCoTaskMem(path); }
    }

    /// <summary>The container can read what's below Program Files, but nothing in the user's own folders. There, it gets the right to read MiniMon.exe: that one file, not what lies beside it.</summary>
    private static void LetRead(string program, SecurityIdentifier container)
    {
        var info = new FileInfo(program);
        var rights = info.GetAccessControl(AccessControlSections.Access);
        var packages = new SecurityIdentifier("S-1-15-2-1"); // all of them
        if (rights.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Any(r => r.AccessControlType == AccessControlType.Allow && (r.IdentityReference.Equals(container) || r.IdentityReference.Equals(packages)) && r.FileSystemRights.HasFlag(FileSystemRights.ReadAndExecute)))
            return;
        rights.AddAccessRule(new FileSystemAccessRule(container, FileSystemRights.ReadAndExecute, AccessControlType.Allow));
        info.SetAccessControl(rights);
    }

    // ---- Starting ------------------------------------------------------------------------------

    private PictureHelper(string program, string arguments, SecurityIdentifier container, long memory)
    {
        var inherit = new SecurityAttributes { Size = sizeof(SecurityAttributes), Inherit = 1 };
        IntPtr childReads, weWrite, weRead, childWrites, weHear, childSays, list = 0;
        Ok(CreatePipe(&childReads, &weWrite, &inherit, 0));
        Ok(CreatePipe(&weRead, &childWrites, &inherit, 0));
        Ok(CreatePipe(&weHear, &childSays, &inherit, 0));
        try
        {
            Ok(SetHandleInformation(weWrite, 1, 0));
            Ok(SetHandleInformation(weRead, 1, 0));
            Ok(SetHandleInformation(weHear, 1, 0));
            var errors = new FileStream(new SafeFileHandle(weHear, true), FileAccess.Read, 1);
            _ = Task.Run(() => Listen(errors));
            _to = new FileStream(new SafeFileHandle(weWrite, true), FileAccess.Write, 1 << 16);
            _from = new FileStream(new SafeFileHandle(weRead, true), FileAccess.Read, 1 << 16);

            // It ends when MiniMon does, can't start anything, and gets no more memory than this
            _job = CreateJobObjectW(0, 0);
            Ok(_job != 0);
            var limits = new JobLimits { Flags = 0x2000 | 0x400 | 0x100 | 0x8, Processes = 1, ProcessMemory = (nuint)memory };
            Ok(SetInformationJobObject(_job, 9, &limits, sizeof(JobLimits)));
            uint nothing = 0xFF; // no clipboard, no other program's windows, no shutting down, no settings
            Ok(SetInformationJobObject(_job, 4, &nothing, sizeof(uint)));

            var sid = new byte[container.BinaryLength];
            container.GetBinaryForm(sid, 0);
            nint size = 0;
            InitializeProcThreadAttributeList(0, 5, 0, &size);
            list = Marshal.AllocHGlobal(size);
            Ok(InitializeProcThreadAttributeList(list, 5, 0, &size));
            fixed (byte* who = sid)
            fixed (char* environment = Environment(container))
            fixed (char* line = $"\"{program}\" {arguments}\0".ToCharArray())
            {
                var security = new SecurityCapabilities { Container = (IntPtr)who }; // no capabilities at all, so no internet either
                IntPtr* handles = stackalloc IntPtr[] { childReads, childWrites, childSays };
                IntPtr job = _job;
                uint noChildren = 1;
                // No add-ins from other programs, no libraries from the network or from places anyone can write to, no fonts from files
                ulong hardened = 1UL << 32 | 1UL << 48 | 1UL << 52 | 1UL << 56;
                Ok(UpdateProcThreadAttribute(list, 0, 0x20009, &security, sizeof(SecurityCapabilities), 0, 0));
                Ok(UpdateProcThreadAttribute(list, 0, 0x20002, handles, 3 * sizeof(IntPtr), 0, 0));
                Ok(UpdateProcThreadAttribute(list, 0, 0x2000D, &job, sizeof(IntPtr), 0, 0));
                Ok(UpdateProcThreadAttribute(list, 0, 0x2000E, &noChildren, sizeof(uint), 0, 0));
                Ok(UpdateProcThreadAttribute(list, 0, 0x20007, &hardened, sizeof(ulong), 0, 0));
                var start = new StartupInfo { Size = sizeof(StartupInfo), Flags = 0x100, Input = childReads, Output = childWrites, Error = childSays, Attributes = list };
                ProcessInfo made;
                fixed (char* file = program)
                fixed (char* folder = System.Environment.SystemDirectory)
                    Ok(CreateProcessW(file, line, 0, 0, 1, 0x80000 | 0x400 | 0x08000000 | 0x4000, environment, folder, &start, &made));
                CloseHandle(made.Thread);
                _process = new SafeProcessHandle(made.Process, true);
                Id = made.ProcessId;
            }
        }
        catch
        {
            _to?.Dispose();
            _from?.Dispose();
            if (_job != 0)
                CloseHandle(_job);
            throw;
        }
        finally
        {
            CloseHandle(childReads);
            CloseHandle(childWrites);
            CloseHandle(childSays);
            if (list != 0)
            {
                DeleteProcThreadAttributeList(list);
                Marshal.FreeHGlobal(list);
            }
        }
    }

    /// <summary>Only what Windows and .NET need. Without LOCALAPPDATA no container starts ("could not find the environment option").</summary>
    private static char[] Environment(SecurityIdentifier container)
    {
        string windows = System.Environment.GetFolderPath(System.Environment.SpecialFolder.Windows), own = FolderOf(container), temp = Path.Combine(own, "Temp");
        var all = new SortedDictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = windows, ["SystemDrive"] = windows[..2], ["PATH"] = System.Environment.SystemDirectory, ["LOCALAPPDATA"] = own, ["TEMP"] = temp, ["TMP"] = temp,
            ["DOTNET_EnableDiagnostics"] = "0", ["DOTNET_ROOT"] = System.Environment.GetEnvironmentVariable("DOTNET_ROOT"),
        };
        var text = new StringBuilder();
        foreach (var (name, value) in all)
            if (value != null)
                text.Append(name).Append('=').Append(value).Append('\0');
        return text.Append('\0').ToString().ToCharArray();
    }

    // ---- Asking ----------------------------------------------------------------------------------

    public sealed record Answer(Pixels? Picture, string Text);

    /// <summary>Asks for one thing and waits this long at most. Whatever comes back is foreign, so it's checked before it's used.</summary>
    public Answer Ask(byte what, ReadOnlyMemory<byte> data, TimeSpan within)
    {
        var work = Task.Run(() =>
        {
            var head = new byte[9];
            BitConverter.TryWriteBytes(head, Hello);
            head[4] = what;
            BitConverter.TryWriteBytes(head.AsSpan(5), data.Length);
            _to.Write(head);
            _to.Write(data.Span);
            _to.Flush();

            var back = new byte[16];
            _from.ReadExactly(back);
            int width = BitConverter.ToInt32(back, 4), height = BitConverter.ToInt32(back, 8), letters = BitConverter.ToInt32(back, 12);
            if (BitConverter.ToUInt32(back) != Hello || width < 0 || height < 0 || width > MostSide || height > MostSide || (width == 0) != (height == 0) || letters < 0 || letters > MostText)
                throw new InvalidDataException("the helper's answer makes no sense");
            var text = new byte[letters];
            _from.ReadExactly(text);
            Pixels? picture = null;
            if (width > 0)
            {
                var pixels = new int[width * height];
                _from.ReadExactly(MemoryMarshal.AsBytes(pixels.AsSpan()));
                picture = new Pixels(width, height, pixels);
            }
            return new Answer(picture, new string(Encoding.UTF8.GetString(text).Select(c => char.IsControl(c) && c != '\n' ? ' ' : c).ToArray()));
        });
        try
        {
            if (work.Wait(within))
                return work.Result;
        }
        catch (AggregateException e) when (e.InnerException is IOException or EndOfStreamException)
        {
            _process.WaitForExit(2000, out uint code);
            throw new IOException($"the helper stopped (0x{code:X}){(Said is { Length: > 0 } said ? ": " + said : "")}");
        }
        catch (AggregateException e)
        {
            throw e.InnerException!;
        }
        Dispose();
        throw new TimeoutException("the helper took too long, so it was stopped");
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _job, 0) is var job && job != 0)
            CloseHandle(job); // what's in it ends with it
        try { _to.Dispose(); } catch (IOException) { }
        _from.Dispose();
        _process.Dispose();
    }

    private void Listen(FileStream errors)
    {
        using (errors)
            try
            {
                var part = new byte[1024];
                for (int n; (n = errors.Read(part)) > 0;) // to the end, or the helper would stop at a full pipe
                    lock (_said)
                        if (_said.Length < 600)
                            _said.Append(Encoding.UTF8.GetString(part, 0, n));
            }
            catch (IOException) { }
    }

    private string Said { get { lock (_said) return new string(_said.ToString().Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim(); } }

    /// <summary>Windows 11 runs programs without a window slowly, to save power. This one is only there while somebody waits for it.</summary>
    public static bool FullSpeed()
    {
        var wish = new Throttling { Version = 1, Control = 1, State = 0 };
        return SetProcessInformation(-1, 4, &wish, sizeof(Throttling)) != 0;
    }

    private struct Throttling { public uint Version, Control, State; }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern int SetProcessInformation(IntPtr process, int what, void* info, int size);

    /// <summary>The helper's own side: one question after the other, until MiniMon goes away.</summary>
    public static int Serve(Func<byte, byte[], Answer> work)
    {
        using var from = Console.OpenStandardInput();
        using var to = Console.OpenStandardOutput();
        var head = new byte[9];
        while (from.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length)
        {
            int length = BitConverter.ToInt32(head, 5);
            if (BitConverter.ToUInt32(head) != Hello || length < 0 || length > PictureFile.MostBytes)
                return 1;
            var data = new byte[length];
            from.ReadExactly(data);
            Answer answer;
            try { answer = work(head[4], data); }
            catch (Exception e) { answer = new Answer(null, "failed: " + e.GetType().Name + ": " + e.Message); }
            var text = Encoding.UTF8.GetBytes(answer.Text.Length > MostText / 4 ? answer.Text[..(MostText / 4)] : answer.Text);
            var back = new byte[16];
            BitConverter.TryWriteBytes(back, Hello);
            BitConverter.TryWriteBytes(back.AsSpan(4), answer.Picture?.Width ?? 0);
            BitConverter.TryWriteBytes(back.AsSpan(8), answer.Picture?.Height ?? 0);
            BitConverter.TryWriteBytes(back.AsSpan(12), text.Length);
            to.Write(back);
            to.Write(text);
            if (answer.Picture is { } picture)
                to.Write(MemoryMarshal.AsBytes(picture.Data.AsSpan()));
            to.Flush();
            answer = null!;
            data = [];
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true); // .NET would clear up late, and the memory has a limit
        }
        return 0;
    }

    // ---- Windows ------------------------------------------------------------------------------------

    private static void Ok(bool worked) { if (!worked) throw new Win32Exception(); }
    private static void Ok(int worked) => Ok(worked != 0);
    private static void Worked(int result) { if (result < 0) throw new Win32Exception(result); }

    private struct SecurityAttributes { public int Size; public IntPtr Descriptor; public int Inherit; }
    private struct SecurityCapabilities { public IntPtr Container, Capabilities; public uint Count, Reserved; }
    private struct StartupInfo { public int Size; public IntPtr R1, Desktop, Title; public int X, Y, Width, Height, Columns, Rows, Fill, Flags; public short Show, R2; public IntPtr R3, Input, Output, Error, Attributes; }
    private struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }
    private struct JobLimits { public long PerProcess, PerJob; public uint Flags; public nuint Least, Most; public uint Processes; public nuint Affinity; public uint Priority, Scheduling; public ulong I1, I2, I3, I4, I5, I6; public nuint ProcessMemory, JobMemory, PeakProcess, PeakJob; }

    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] private static extern int CreateAppContainerProfile(string name, string display, string about, IntPtr capabilities, uint count, out IntPtr sid);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] private static extern int DeriveAppContainerSidFromAppContainerName(string name, out IntPtr sid);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] private static extern int DeleteAppContainerProfile(string name);
    [DllImport("userenv.dll", CharSet = CharSet.Unicode)] private static extern int GetAppContainerFolderPath(string sid, out IntPtr path);
    [DllImport("advapi32.dll")] private static extern IntPtr FreeSid(IntPtr sid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern int CreatePipe(IntPtr* read, IntPtr* write, SecurityAttributes* security, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern int SetHandleInformation(IntPtr handle, uint mask, uint flags);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateJobObjectW(IntPtr security, IntPtr name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern int SetInformationJobObject(IntPtr job, int what, void* info, int size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern int InitializeProcThreadAttributeList(IntPtr list, int count, int flags, nint* size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern int UpdateProcThreadAttribute(IntPtr list, uint flags, nint what, void* value, nint size, IntPtr before, IntPtr returned);
    [DllImport("kernel32.dll")] private static extern void DeleteProcThreadAttributeList(IntPtr list);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern int CreateProcessW(char* file, char* line, IntPtr process, IntPtr thread, int inherit, uint flags, char* environment, char* folder, StartupInfo* start, ProcessInfo* made);
    [DllImport("kernel32.dll")] private static extern int CloseHandle(IntPtr handle);
}

internal static class ProcessHandles
{
    [DllImport("kernel32.dll")] private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint ms);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(SafeProcessHandle handle, out uint code);
    public static bool WaitForExit(this SafeProcessHandle handle, uint ms, out uint code)
    {
        bool ended = WaitForSingleObject(handle, ms) == 0;
        GetExitCodeProcess(handle, out code);
        return ended;
    }
}
