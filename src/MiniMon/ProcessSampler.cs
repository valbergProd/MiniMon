using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace MiniMon;

/// <summary>One process in a <see cref="ProcessRow"/>, for ending it.</summary>
internal readonly record struct ProcessMember(int Pid, string Name);

/// <summary>
/// One row of the process list: an app and its helper processes, grouped like Task Manager's Processes
/// tab, with CPU and memory summed over them. <see cref="Cpu"/> is null until there are two samples
/// to compare, and <see cref="VramBytes"/> if Windows doesn't say. <see cref="Members"/> starts with the app's main process.
/// </summary>
internal sealed record ProcessRow(string Name, int Count, float? Cpu, long MemoryBytes, long? VramBytes, ProcessMember[] Members);

/// <summary>
/// Samples every running process with one NtQuerySystemInformation call: name, parent, CPU time and
/// private working set (the "Memory" Task Manager shows), so protected and elevated processes are
/// included and a sample costs a few milliseconds. The only handle opened is a brief one per new
/// process, to see which Store app package it belongs to. CPU % is the CPU time used
/// since the previous sample, over all cores. Processes are grouped the way Task Manager groups them
/// (see <see cref="Group"/>), so the numbers match its Processes tab. Only used while the process list
/// is open; call <see cref="Reset"/> when it closes. Not thread-safe: use from the sensor thread only.
/// </summary>
internal sealed class ProcessSampler
{
    private const int SystemProcessInformation = 5;
    private const int StatusInfoLengthMismatch = unchecked((int)0xC0000004);

    // Task Manager's Processes tab leaves this out: it holds compressed memory, it isn't a program.
    private const string MemoryCompression = "Memory Compression";

    private readonly record struct Raw(int Pid, int ParentPid, long Created, string Name, string? Package, float? Cpu, long Memory);

    private byte[] _buffer = new byte[512 * 1024];
    private readonly int _cores = Environment.ProcessorCount;
    private Dictionary<(int Pid, long Created), long> _lastCpu = new();
    private Dictionary<(int Pid, long Created), string> _names = new();
    private Dictionary<(int Pid, long Created), string?> _packages = new();
    private long _lastTimestamp;

    public void Reset()
    {
        _lastCpu.Clear();
        _names.Clear();
        _packages.Clear();
        _lastTimestamp = 0;
    }

    /// <param name="vram">Each process's video memory, if it's known (see <see cref="GpuProcessMemory"/>).</param>
    public List<ProcessRow> Sample(IReadOnlyDictionary<int, long>? vram = null)
    {
        var raw = new List<Raw>(_lastCpu.Count + 16);
        var handle = default(GCHandle);
        try
        {
            int status;
            while (true)
            {
                handle = GCHandle.Alloc(_buffer, GCHandleType.Pinned);
                status = NtQuerySystemInformation(SystemProcessInformation, handle.AddrOfPinnedObject(), _buffer.Length, out int needed);
                if (status != StatusInfoLengthMismatch)
                    break;
                handle.Free();
                _buffer = new byte[Math.Max(needed, _buffer.Length * 2) + 64 * 1024];
            }
            if (status != 0)
                return new List<ProcessRow>();

            long now = Stopwatch.GetTimestamp();
            double elapsed100ns = _lastTimestamp == 0 ? 0 : (now - _lastTimestamp) * 1e7 / Stopwatch.Frequency;
            _lastTimestamp = now;

            long baseAddress = handle.AddrOfPinnedObject().ToInt64();
            var cpuNow = new Dictionary<(int, long), long>(_lastCpu.Count + 16);
            var namesNow = new Dictionary<(int, long), string>(_names.Count + 16);
            var packagesNow = new Dictionary<(int, long), string?>(_packages.Count + 16);
            var b = _buffer.AsSpan();
            int offset = 0;
            while (true)
            {
                // SYSTEM_PROCESS_INFORMATION, 64-bit layout.
                var e = b[offset..];
                int next = BinaryPrimitives.ReadInt32LittleEndian(e);
                long privateWorkingSet = BinaryPrimitives.ReadInt64LittleEndian(e[8..]);
                long created = BinaryPrimitives.ReadInt64LittleEndian(e[32..]);
                long cpuTime = BinaryPrimitives.ReadInt64LittleEndian(e[40..]) + BinaryPrimitives.ReadInt64LittleEndian(e[48..]);
                int nameBytes = BinaryPrimitives.ReadUInt16LittleEndian(e[56..]);
                long namePointer = BinaryPrimitives.ReadInt64LittleEndian(e[64..]);
                int pid = (int)BinaryPrimitives.ReadInt64LittleEndian(e[80..]);
                int parentPid = (int)BinaryPrimitives.ReadInt64LittleEndian(e[88..]);

                if (pid != 0) // 0 is the idle process: idle time, not a program
                {
                    var key = (pid, created);
                    if (!_names.TryGetValue(key, out var name))
                    {
                        long index = namePointer - baseAddress;
                        name = nameBytes > 0 && index >= 0 && index + nameBytes <= _buffer.Length
                            ? Encoding.Unicode.GetString(_buffer, (int)index, nameBytes)
                            : pid == 4 ? "System" : $"PID {pid}";
                    }
                    if (!_packages.TryGetValue(key, out var package))
                        package = PackageOf(pid);
                    namesNow[key] = name;
                    packagesNow[key] = package;
                    cpuNow[key] = cpuTime;

                    float? cpu = null;
                    if (elapsed100ns > 0 && _lastCpu.TryGetValue(key, out long before))
                        cpu = (float)Math.Clamp((cpuTime - before) * 100.0 / (elapsed100ns * _cores), 0, 100);
                    if (name != MemoryCompression)
                        raw.Add(new Raw(pid, parentPid, created, name, package, cpu, privateWorkingSet));
                }

                if (next == 0)
                    break;
                offset += next;
            }
            _lastCpu = cpuNow;
            _names = namesNow;
            _packages = packagesNow;
        }
        catch
        {
            // A failed sample just leaves the list as it was.
            raw.Clear();
        }
        finally
        {
            if (handle.IsAllocated)
                handle.Free();
        }
        return raw.Count == 0 ? new List<ProcessRow>() : Group(raw, vram);
    }

    /// <summary>
    /// Groups processes the way Task Manager's Processes tab does: all processes of one Store (MSIX)
    /// app package are one row, and a process started by a process with the same name belongs to its
    /// group (a browser's tabs, an app's helpers: "chrome (12)"). Other child processes, such as a
    /// shell or Node.js started by an app, are rows of their own, as in Task Manager.
    /// </summary>
    private static List<ProcessRow> Group(List<Raw> raw, IReadOnlyDictionary<int, long>? vram)
    {
        // Union-find over the processes.
        var parentOf = new int[raw.Count];
        for (int i = 0; i < raw.Count; i++)
            parentOf[i] = i;
        int Find(int i)
        {
            while (parentOf[i] != i)
                i = parentOf[i] = parentOf[parentOf[i]];
            return i;
        }
        void Union(int a, int b) => parentOf[Find(a)] = Find(b);

        var byPid = new Dictionary<int, int>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
            byPid[raw[i].Pid] = i;

        // The process that started this one, if it's still running (and its ID wasn't reused since).
        int ParentOf(int i)
        {
            var p = raw[i];
            return p.Pid > 4 && byPid.TryGetValue(p.ParentPid, out int parent) && parent != i
                && raw[parent].Created <= p.Created ? parent : -1;
        }

        // Store apps: one row per app. A package's helper without an app ID of its own (a web view,
        // a broker) belongs to the app that started it, otherwise to an app of its package.
        var byApp = new Dictionary<string, int>();
        var byPackage = new Dictionary<string, int>();
        for (int i = 0; i < raw.Count; i++)
        {
            if (raw[i].Package is not string identity || identity.IndexOf('\n') is not (int split and >= 0))
                continue;
            string app = identity[..split], package = identity[(split + 1)..];
            if (byApp.TryGetValue(app, out int first))
                Union(i, first);
            else
                byApp[app] = i;
            byPackage.TryAdd(package, i);
        }
        for (int i = 0; i < raw.Count; i++)
        {
            if (raw[i].Package is not string package || package.Contains('\n'))
                continue;
            if (ParentOf(i) is int starter and >= 0 && raw[starter].Package is not null)
                Union(i, starter);
            else if (byPackage.TryGetValue(package, out int app))
                Union(i, app);
            else
                byPackage[package] = i;
        }

        var startedBySame = new bool[raw.Count];
        for (int i = 0; i < raw.Count; i++)
        {
            int parent = ParentOf(i);
            if (parent >= 0 && string.Equals(raw[parent].Name, raw[i].Name, StringComparison.OrdinalIgnoreCase))
            {
                Union(i, parent);
                startedBySame[i] = true;
            }
        }

        var groups = new Dictionary<int, List<int>>();
        for (int i = 0; i < raw.Count; i++)
        {
            int key = Find(i);
            if (!groups.TryGetValue(key, out var members))
                groups[key] = members = new List<int>();
            members.Add(i);
        }

        var rows = new List<ProcessRow>(groups.Count);
        foreach (var members in groups.Values)
        {
            // The main process, which names the row: a Store app's own process rather than a service
            // or helper of its package, then the program most of the group runs (claude.exe, not the
            // package's background service), then the first copy of it.
            var nameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (int m in members)
                nameCounts[raw[m].Name] = nameCounts.GetValueOrDefault(raw[m].Name) + 1;
            bool IsApp(int m) => raw[m].Package?.Contains('\n') == true;
            int main = members[0];
            foreach (int m in members)
            {
                int better = IsApp(m).CompareTo(IsApp(main));
                if (better == 0)
                    better = nameCounts[raw[m].Name].CompareTo(nameCounts[raw[main].Name]);
                if (better == 0)
                    better = (!startedBySame[m]).CompareTo(!startedBySame[main]);
                if (better == 0)
                    better = raw[main].Created.CompareTo(raw[m].Created);
                if (better > 0)
                    main = m;
            }

            float? cpu = null;
            long memory = 0;
            var list = new ProcessMember[members.Count];
            list[0] = new ProcessMember(raw[main].Pid, raw[main].Name);
            int k = 1;
            foreach (int m in members)
            {
                var p = raw[m];
                if (p.Cpu is float c)
                    cpu = (cpu ?? 0) + c;
                memory += p.Memory;
                if (m != main)
                    list[k++] = new ProcessMember(p.Pid, p.Name);
            }
            rows.Add(new ProcessRow(raw[main].Name, members.Count, cpu is float total ? Math.Min(total, 100) : null, memory, vram is null ? null : members.Sum(m => vram.GetValueOrDefault(raw[m].Pid)), list));
        }
        return rows;
    }

    /// <summary>
    /// The Store (MSIX) app a process belongs to, as "{app ID}\npkg:{package}" (a package can hold
    /// several apps, which Task Manager lists apart), just "pkg:{package}" for a package's helper
    /// without an app ID, or null for ordinary programs and processes MiniMon may not query. Looked
    /// up once per process.
    /// </summary>
    private static string? PackageOf(int pid)
    {
        if (pid <= 4)
            return null;
        var process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero)
            return null;
        try
        {
            var name = new char[512];
            uint length = (uint)name.Length;
            string? app = GetApplicationUserModelId(process, ref length, name) == 0 && length > 1
                ? new string(name, 0, (int)length - 1)
                : null;
            // A package's broker gets an app ID of its own ("…!runtimebroker…"), but is a helper.
            if (app is not null && app.Contains("!runtimebroker", StringComparison.OrdinalIgnoreCase))
                app = null;
            length = (uint)name.Length;
            if (GetPackageFullName(process, ref length, name) != 0 || length <= 1)
                return null;
            string package = "pkg:" + new string(name, 0, (int)length - 1);
            return app is null ? package : app + "\n" + package;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackageFullName(IntPtr process, ref uint length, [Out] char[] name);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref uint length, [Out] char[] id);

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int infoClass, IntPtr buffer, int length, out int returnLength);
}
