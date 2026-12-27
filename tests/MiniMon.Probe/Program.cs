using System.Diagnostics;
using LibreHardwareMonitor.Hardware;
using MiniMon;

// Prints what MiniMon would select and show on this machine, plus every temperature
// sensor the library exposes, so sensor choices can be checked on real hardware.
// Exit code 0 = reader opened and produced readings without throwing.

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine($"On .NET {Environment.Version}");

// --groups: open each hardware group on its own and time it, to find one that hangs.
if (args.Contains("--groups"))
{
    foreach (var (name, make) in new (string, Func<Computer>)[]
    {
        ("Cpu", () => new Computer { IsCpuEnabled = true }),
        ("Gpu", () => new Computer { IsGpuEnabled = true }),
        ("Memory", () => new Computer { IsMemoryEnabled = true }),
    })
    {
        Console.WriteLine($"{name}: opening...");
        var t = Stopwatch.StartNew();
        var c = make();
        c.Open();
        Console.WriteLine($"{name}: Open {t.ElapsedMilliseconds} ms");
        t.Restart();
        foreach (var hw in c.Hardware)
            Dump(hw, "  ");
        Console.WriteLine($"{name}: Update+dump {t.ElapsedMilliseconds} ms");
        c.Close();
    }
    return 0;
}

// --gpuload: compare NVML's GPU utilization with Task Manager's method (busiest "GPU Engine"
// counter), and measure what the counter read costs per poll.
if (args.Contains("--gpuload"))
{
    using var sensors = new SensorReader();
    sensors.Open();
    sensors.OpenGpuEngines();
    var name = sensors.GpuDescription.Split(" [")[0];
    using var rawNvml = NvmlGpu.TryOpen(name);
    var t = Stopwatch.StartNew();
    using var engine = GpuEngineLoad.TryOpen(name);
    Console.WriteLine($"GPU: {name}; engine counters: {(engine is null ? "unavailable" : "open")} ({t.ElapsedMilliseconds} ms)");
    if (engine is null)
        return 1;
    var self = Process.GetCurrentProcess();
    long ws0 = self.WorkingSet64;
    double worstMs = 0, totalCpuMs = 0;
    const int samples = 15;
    for (int i = 0; i < samples; i++)
    {
        Thread.Sleep(2000);
        var shown = sensors.Read().GpuLoad;
        var nvml = rawNvml?.Read().Load;
        self.Refresh();
        var cpu0 = self.TotalProcessorTime;
        t.Restart();
        var taskManager = engine.Read();
        double ms = t.Elapsed.TotalMilliseconds;
        self.Refresh();
        double cpuMs = (self.TotalProcessorTime - cpu0).TotalMilliseconds;
        worstMs = Math.Max(worstMs, ms);
        totalCpuMs += cpuMs;
        Console.WriteLine($"  NVML {Fmt(nvml, "%"),7}   MiniMon shows {Fmt(shown, "%"),7}   Task Manager method {Fmt(taskManager, "%"),7}   read {ms,5:0.0} ms, {engine.EngineCount} engines");
    }
    self.Refresh();
    Console.WriteLine($"worst read {worstMs:0.0} ms; CPU time {totalCpuMs / samples:0.0} ms per read (timer resolution ~15.6 ms); working set {ws0 / 1048576.0:0.0} -> {self.WorkingSet64 / 1048576.0:0.0} MB");
    return 0;
}

// --processes: the process list as MiniMon groups it (largest memory first), and what a sample costs.
if (args.Contains("--processes"))
{
    var sampler = new ProcessSampler();
    sampler.Sample();
    Thread.Sleep(1000);
    var t = Stopwatch.StartNew();
    var rows = sampler.Sample();
    double ms = t.Elapsed.TotalMilliseconds;
    foreach (var row in rows.OrderByDescending(r => r.MemoryBytes).Take(30))
        Console.WriteLine($"  {row.Name,-40} {row.Count,3} procs  {row.MemoryBytes / 1048576.0,8:0.0} MB  {Fmt(row.Cpu, "%"),6}   {string.Join(", ", row.Members.Select(m => m.Name).Distinct().Take(5))}");
    Console.WriteLine($"{rows.Count} rows from {rows.Sum(r => r.Count)} processes; sample took {ms:0.0} ms");
    return 0;
}

// --fps [seconds] [log file]: what the frame counter sees each second: the busiest presenting processes
// with their FPS, the events per provider and ID, and what the counter itself costs. Needs admin.
if (args.Contains("--fps"))
{
    var rest = args.SkipWhile(a => a != "--fps").Skip(1).ToArray();
    int seconds = rest.Length > 0 && int.TryParse(rest[0], out var s) ? s : 15;
    using var log = rest.Length > 1 ? new StreamWriter(rest[1]) { AutoFlush = true } : null;
    void Say(string line) { Console.WriteLine(line); log?.WriteLine(line); }

    var self = Process.GetCurrentProcess();
    var t = Stopwatch.StartNew();
    using var meter = FpsMeter.TryStart(out var error);
    Say($"start: {(meter is null ? "FAILED: " + error : "ok")} ({t.ElapsedMilliseconds} ms)");
    if (meter is null)
        return 1;

    var events = new Dictionary<string, int>();
    var byPid = new Dictionary<int, int>();
    meter.Diagnostic = (provider, id, pid) =>
    {
        string p = provider == new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9") ? "DXGI" : provider == new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D") ? "Kernel" : "D3D9";
        lock (events)
        {
            events[$"{p}:{id}"] = events.GetValueOrDefault($"{p}:{id}") + 1;
            byPid[pid] = byPid.GetValueOrDefault(pid) + 1;
        }
    };
    self.Refresh();
    var cpu0 = self.TotalProcessorTime;
    for (int i = 0; i < seconds; i++)
    {
        Thread.Sleep(1000);
        string Name(int pid) { try { return Process.GetProcessById(pid).ProcessName; } catch { return "?"; } }
        lock (events)
        {
            int fg = ForegroundPid();
            string F(float? v) => v is float f ? f.ToString("0.0") : "--";
            var top = byPid.OrderByDescending(p => p.Value).Take(4)
                .Select(p => meter.RatesOf(p.Key) is var r ? $"{Name(p.Key)}({p.Key}) shown {F(meter.FpsOf(p.Key))} = api {F(r.Api)} / kernel {F(r.Kernel)}" : "");
            Say($"[{i + 1,2}] foreground {Name(fg)}: {F(meter.FpsOfApp(fg))} fps | {string.Join(" | ", top)}");
            Say($"     events: {string.Join(", ", events.OrderBy(e => e.Key).Select(e => $"{e.Key}={e.Value}"))}");
            events.Clear();
            byPid.Clear();
        }
    }
    self.Refresh();
    Say($"frame counter cost: {(self.TotalProcessorTime - cpu0).TotalMilliseconds / seconds:0.0} ms CPU per second, working set {self.WorkingSet64 / 1048576.0:0.0} MB");
    return 0;
}

var isAdmin = new System.Security.Principal.WindowsPrincipal(System.Security.Principal.WindowsIdentity.GetCurrent())
    .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
Console.WriteLine($"Administrator: {isAdmin}");
Console.WriteLine($"PawnIO installed: {LibreHardwareMonitor.PawnIo.PawnIo.IsInstalled}");

Console.WriteLine();
Console.WriteLine("== All temperature sensors (GPU/CPU/Memory groups) ==");
var computer = new Computer { IsGpuEnabled = true, IsCpuEnabled = true, IsMemoryEnabled = true };
computer.Open();
foreach (var hw in computer.Hardware)
    Dump(hw, "");

Console.WriteLine();
Console.WriteLine("== Update() cost per device (avg of 3, wall ms / CPU ms) ==");
foreach (var hw in computer.Hardware)
{
    var p = Process.GetCurrentProcess();
    var cpu0 = p.TotalProcessorTime;
    var t = Stopwatch.StartNew();
    for (int i = 0; i < 3; i++)
        hw.Update();
    p.Refresh();
    Console.WriteLine($"{hw.Name}: {t.ElapsedMilliseconds / 3.0:0.0} / {(p.TotalProcessorTime - cpu0).TotalMilliseconds / 3:0.0}");
}
computer.Close();

Console.WriteLine();
Console.WriteLine("== MiniMon selection ==");
using var reader = new SensorReader();
var sw = Stopwatch.StartNew();
var first = reader.Read();
Console.WriteLine($"Before Open: RAM={Fmt(first.RamLoad, "%")} ({sw.ElapsedMilliseconds} ms)");
reader.Open();
Console.WriteLine($"Open (GPU+CPU): {sw.ElapsedMilliseconds} ms");
sw.Restart();
reader.OpenDimms();
Console.WriteLine($"OpenDimms: {sw.ElapsedMilliseconds} ms");
Console.WriteLine($"GPU: {reader.GpuDescription}");
Console.WriteLine($"CPU: {reader.CpuDescription}");
Console.WriteLine($"DIMM temperature sensors: {reader.DimmSensorCount}");

var proc = Process.GetCurrentProcess();
var cpuBefore = proc.TotalProcessorTime;
const int reads = 7;
for (int i = 0; i < reads; i++)
{
    sw.Restart();
    var r = reader.Read();
    Console.WriteLine($"Read {i + 1}: {sw.ElapsedMilliseconds,4} ms  GPU {Fmt(r.GpuTemp, "°C")} {Fmt(r.GpuLoad, "%")}  VRAM {Fmt(r.VramLoad, "%")} {Gb(r.VramUsedMB)}/{Gb(r.VramTotalMB)}  CPU {Fmt(r.CpuTemp, "°C")} {Fmt(r.CpuLoad, "%")}  RAM {Fmt(r.RamTemp, "°C")} {Fmt(r.RamLoad, "%")} {Gb(r.RamUsedMB)}/{Gb(r.RamTotalMB)}");
    if (r.RamLoad is null)
        throw new Exception("RAM load must always be available");
    if (i < reads - 1)
        Thread.Sleep(2000);
}
proc.Refresh();
var cpuForReads = (proc.TotalProcessorTime - cpuBefore).TotalMilliseconds;

// Extra nerdy monitoring: every value, and what reading them costs on top.
Console.WriteLine();
Console.WriteLine($"== {Extras.Title} ==");
reader.WantedExtras = Reading.Extra;
for (int i = 0; i < 5; i++)
{
    proc.Refresh();
    var cpu0 = proc.TotalProcessorTime;
    sw.Restart();
    var extra = reader.Read().Extra;
    long ms = sw.ElapsedMilliseconds;
    proc.Refresh();
    Console.WriteLine($"Read {i + 1}: {ms,4} ms ({(proc.TotalProcessorTime - cpu0).TotalMilliseconds:0} ms CPU)  " +
        string.Join("  ", Extras.All.Where(e => e.Read is not null).Select(e => $"{e.What} {(e.Read!(extra) is float v ? e.Value(v) : "--")}")));
    Thread.Sleep(2000);
}
Console.WriteLine($"CPU time for {reads} reads: {cpuForReads:0} ms");
return 0;

static int ForegroundPid()
{
    GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
    return (int)pid;
}

[System.Runtime.InteropServices.DllImport("user32.dll")]
static extern IntPtr GetForegroundWindow();

[System.Runtime.InteropServices.DllImport("user32.dll")]
static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

static string Fmt(float? v, string unit) => v is float f ? $"{f:0.0}{unit}" : "--";
static string Gb(double? mb) => mb is double m ? $"{m / 1024:0.0}" : "--";

static void Dump(IHardware hw, string indent)
{
    Console.WriteLine($"{indent}{hw.HardwareType}: {hw.Name}");
    hw.Update();
    foreach (var s in hw.Sensors.Where(s => s.SensorType == SensorType.Temperature))
        Console.WriteLine($"{indent}  {s.Name} = {(s.Value is float v ? v.ToString("0.0") : "null")}");
    foreach (var sub in hw.SubHardware)
        Dump(sub, indent + "  ");
}
