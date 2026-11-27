using System.Diagnostics;
using LibreHardwareMonitor.Hardware;
using MiniMon;

// Prints what MiniMon would select and show on this machine, plus every temperature
// sensor the library exposes, so sensor choices can be checked on real hardware.
// Exit code 0 = reader opened and produced readings without throwing.

Console.OutputEncoding = System.Text.Encoding.UTF8;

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
Console.WriteLine($"CPU time for {reads} reads: {(proc.TotalProcessorTime - cpuBefore).TotalMilliseconds:0} ms");
return 0;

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
