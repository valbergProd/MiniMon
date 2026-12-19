using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MiniMon;

/// <summary>
/// Counts frames per process the way PresentMon does: a real-time ETW session receives an event each
/// time a program presents a frame, with the presenting process's ID. Direct3D 9 to 12 games are
/// counted from their DXGI / D3D9 "present" events; programs that present some other way (Vulkan or
/// OpenGL without DXGI) from the graphics kernel's present events. No program is hooked or injected.
///
/// Needs administrator rights (or the Performance Log Users group), like CPU temperatures. The
/// session only runs while something shows FPS; <see cref="Dispose"/> stops it, and a session left
/// behind by a crash is replaced the next time one starts.
/// </summary>
internal sealed class FpsMeter : IDisposable
{
    private const string SessionName = "MiniMon FPS";

    private static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
    private static readonly Guid D3d9Provider = new("783ACA0A-790E-4D7F-8451-AA850511C6B9");
    private static readonly Guid KernelProvider = new("802EC45A-1E99-4B83-9920-87C98277BA9D"); // DxgKrnl

    private const ushort DxgiPresentStart = 42, DxgiPresentMultiplaneOverlayStart = 55, D3d9PresentStart = 1;
    // DxgKrnl Present_Info: one per frame a program hands to the graphics kernel, whatever its API.
    private const ushort KernelPresent = 184;

    private const double Window = 1.0;     // seconds of frames an FPS value is averaged over
    private const double StaleAfter = 2.5; // no frame for this long (allowing for ETW's delivery delay): not presenting

    /// <summary>Frame times of one process, from its API (DXGI / D3D9) and from the kernel.</summary>
    private sealed class Frames
    {
        public readonly Queue<long> Api = new();
        public readonly Queue<long> Kernel = new();
        public int? Parent;
        public long LastKernel;
    }

    private const double LowOver = 30;   // seconds of frames the 1% low is found in
    private const int SlowestEveryMs = 100;

    /// <summary>The app last asked about, whose frames are looked at one by one.</summary>
    private Frames? _watched;
    private bool _watchedApi;
    private readonly Queue<long> _recent = new();
    private readonly List<(long Time, float Milliseconds)> _slowest = new(); // of each tenth of a second, until they're taken
    private long _lastFrame, _part;
    private float _partSlowest;

    private readonly object _lock = new();
    private readonly Dictionary<int, Frames> _frames = new();
    private readonly EventRecordCallback _callback; // kept alive while ETW calls it
    private readonly IntPtr _properties;
    private ulong _session;
    private ulong _trace = InvalidTrace;
    private Thread? _thread;
    private bool _disposed;
    private readonly byte[] _guidBytes = new byte[16];
    private readonly long _windowTicks = (long)(Window * Stopwatch.Frequency);
    private readonly long _sameFrameTicks = Stopwatch.Frequency / 2000; // 0.5 ms

    /// <summary>For the probe: called for every event received, with its provider and ID.</summary>
    public Action<Guid, ushort, int>? Diagnostic { get; set; }

    private FpsMeter()
    {
        _callback = OnEvent;
        _properties = Marshal.AllocHGlobal(PropertiesSize);
    }

    /// <summary>Starts the session, or returns null with the reason (usually: not running as administrator).</summary>
    public static FpsMeter? TryStart(out string? error)
    {
        var meter = new FpsMeter();
        error = meter.Start();
        if (error is null)
            return meter;
        meter.Dispose();
        return null;
    }

    private string? Start()
    {
        // A session left running by a MiniMon that crashed would block the name.
        ControlTrace(0, SessionName, InitProperties(), ControlStop);

        int status = StartTrace(out _session, SessionName, InitProperties());
        if (status != 0)
            return status == ErrorAccessDenied ? "needs administrator rights" : $"couldn't start the frame counter (error {status})";

        // Each provider is filtered down to the one event per frame in the kernel, so the thousands of
        // other graphics events a second (vsyncs, scheduling) never reach MiniMon.
        status = Enable(DxgiProvider, 0x2, DxgiPresentStart, DxgiPresentMultiplaneOverlayStart); // DXGI "Events"
        Enable(D3d9Provider, 0x2, D3d9PresentStart);       // not registered on every PC: optional
        Enable(KernelProvider, 0x8000000, KernelPresent);  // DxgKrnl "Present"
        if (status != 0)
            return $"couldn't enable present events (error {status})";

        var logFile = Marshal.AllocHGlobal(LogFileSize);
        var name = Marshal.StringToHGlobalUni(SessionName);
        try
        {
            Zero(logFile, LogFileSize);
            Marshal.WriteIntPtr(logFile, LogFileLoggerName, name);
            Marshal.WriteInt32(logFile, LogFileProcessTraceMode, ProcessTraceModeRealTime | ProcessTraceModeEventRecord);
            Marshal.WriteIntPtr(logFile, LogFileEventRecordCallback, Marshal.GetFunctionPointerForDelegate(_callback));
            _trace = OpenTrace(logFile);
        }
        finally
        {
            Marshal.FreeHGlobal(name);
            Marshal.FreeHGlobal(logFile);
        }
        if (_trace == InvalidTrace)
            return $"couldn't open the frame counter (error {Marshal.GetLastWin32Error()})";

        _thread = new Thread(() => ProcessTrace(new[] { _trace }, 1, IntPtr.Zero, IntPtr.Zero))
        {
            IsBackground = true,
            Name = "MiniMon FPS",
            Priority = ThreadPriority.BelowNormal,
        };
        _thread.Start();
        return null;
    }

    private static void Zero(IntPtr memory, int size) => Marshal.Copy(new byte[size], 0, memory, size);

    /// <summary>Enables a provider's events with these keywords, passing only the given event IDs.</summary>
    private int Enable(Guid provider, ulong keywords, params ushort[] ids)
    {
        // EVENT_FILTER_EVENT_ID: FilterIn, Reserved, Count, then the IDs.
        int filterSize = 4 + 2 * ids.Length;
        var filter = Marshal.AllocHGlobal(filterSize);
        // EVENT_FILTER_DESCRIPTOR (16 bytes) and ENABLE_TRACE_PARAMETERS (48 bytes, x64).
        var descriptor = Marshal.AllocHGlobal(16);
        var parameters = Marshal.AllocHGlobal(48);
        try
        {
            Marshal.WriteByte(filter, 0, 1);
            Marshal.WriteByte(filter, 1, 0);
            Marshal.WriteInt16(filter, 2, (short)ids.Length);
            for (int i = 0; i < ids.Length; i++)
                Marshal.WriteInt16(filter, 4 + 2 * i, (short)ids[i]);

            Marshal.WriteInt64(descriptor, 0, filter.ToInt64());
            Marshal.WriteInt32(descriptor, 8, filterSize);
            Marshal.WriteInt32(descriptor, 12, EventFilterTypeEventId);

            Zero(parameters, 48);
            Marshal.WriteInt32(parameters, 0, EnableTraceParametersVersion2);
            Marshal.WriteIntPtr(parameters, 32, descriptor);
            Marshal.WriteInt32(parameters, 40, 1);

            return EnableTraceEx2(_session, ref provider, EnableControlEnable, TraceLevelInformation, keywords, 0, 0, parameters);
        }
        finally
        {
            Marshal.FreeHGlobal(parameters);
            Marshal.FreeHGlobal(descriptor);
            Marshal.FreeHGlobal(filter);
        }
    }

    private IntPtr InitProperties()
    {
        Zero(_properties, PropertiesSize);
        Marshal.WriteInt32(_properties, 0, PropertiesSize);                     // Wnode.BufferSize
        Marshal.WriteInt32(_properties, 40, 1);                                 // Wnode.ClientContext: QPC time stamps
        Marshal.WriteInt32(_properties, 44, WnodeFlagTracedGuid);               // Wnode.Flags
        Marshal.WriteInt32(_properties, 48, 4);                                 // BufferSize, KB: small, so frames arrive soon
        Marshal.WriteInt32(_properties, 52, 4);                                 // MinimumBuffers
        Marshal.WriteInt32(_properties, 56, 16);                                // MaximumBuffers
        Marshal.WriteInt32(_properties, 64, RealTimeMode | NoPerProcessorBuffering); // LogFileMode: one buffer, so events arrive in order
        Marshal.WriteInt32(_properties, 68, 1);                                 // FlushTimer: at most a second's delay
        Marshal.WriteInt32(_properties, 116, PropertiesHeaderSize);             // LoggerNameOffset
        return _properties;
    }

    private void OnEvent(IntPtr record)
    {
        // EVENT_RECORD.EventHeader: ProcessId at 12, TimeStamp at 16, ProviderId at 24, EventDescriptor.Id at 40.
        int pid = Marshal.ReadInt32(record, 12);
        long time = Marshal.ReadInt64(record, 16);
        Marshal.Copy(record + 24, _guidBytes, 0, 16); // only ever called on the trace thread
        var provider = new Guid(_guidBytes);
        ushort id = (ushort)Marshal.ReadInt16(record, 40);
        Diagnostic?.Invoke(provider, id, pid);

        bool api;
        if (provider == DxgiProvider)
            api = true;
        else if (provider == D3d9Provider)
            api = true;
        else if (provider == KernelProvider)
            api = false;
        else
            return;

        bool counted = api
            ? (provider == DxgiProvider ? id is DxgiPresentStart or DxgiPresentMultiplaneOverlayStart : id == D3d9PresentStart)
            : id == KernelPresent;
        if (!counted || pid <= 4)
            return;

        lock (_lock)
        {
            if (!_frames.TryGetValue(pid, out var frames))
                _frames[pid] = frames = new Frames();
            var queue = api ? frames.Api : frames.Kernel;
            // An app built from several surfaces (Explorer, most desktop apps) presents each of them
            // to the kernel for one frame, all within a fraction of a millisecond: that's one frame.
            if (!api && frames.LastKernel != 0 && time - frames.LastKernel < _sameFrameTicks)
                return;
            if (!api)
                frames.LastKernel = time;
            queue.Enqueue(time);
            if (frames == _watched && api == _watchedApi)
                Watch(time);
            while (queue.Count > 0 && queue.Peek() < time - _windowTicks)
                queue.Dequeue();
        }
    }

    /// <summary>
    /// Frames per second the process presented over the last second it presented in, or null if it
    /// isn't presenting frames. API counts win over kernel ones.
    /// </summary>
    public float? FpsOf(int pid)
    {
        long now = Stopwatch.GetTimestamp();
        long stale = (long)(StaleAfter * Stopwatch.Frequency);
        lock (_lock)
            return _frames.TryGetValue(pid, out var frames) ? Rate(frames, now, stale) : null;
    }

    /// <summary>
    /// The FPS of the app that owns a window: its own frames, or, for apps that draw in a helper
    /// process (Chrome, Electron apps), the busiest presenting process it started.
    /// </summary>
    public float? FpsOfApp(int pid)
    {
        long now = Stopwatch.GetTimestamp();
        long stale = (long)(StaleAfter * Stopwatch.Frequency);
        lock (_lock)
        {
            // Forget processes that stopped presenting, so the table stays small.
            foreach (var key in _frames.Where(f => Latest(f.Value) < now - stale).Select(f => f.Key).ToList())
                _frames.Remove(key);

            if (_frames.TryGetValue(pid, out var own) && Rate(own, now, stale) is float fps)
            {
                Watch(own, now, stale);
                return fps;
            }
            float? best = null;
            Frames? busiest = null;
            foreach (var (helper, frames) in _frames)
            {
                frames.Parent ??= ParentOf(helper);
                if (frames.Parent == pid && Rate(frames, now, stale) is float rate && rate > (best ?? 0))
                    (best, busiest) = (rate, frames);
            }
            Watch(busiest, now, stale);
            return best;
        }
    }

    private void Watch(Frames? frames, long now, long stale)
    {
        bool api = frames is not null && Rate(frames.Api, now, stale) is not null;
        if (frames == _watched && api == _watchedApi)
            return;
        (_watched, _watchedApi, _lastFrame, _part, _partSlowest) = (frames, api, 0, 0, 0);
        _recent.Clear();
        _slowest.Clear();
    }

    private void Watch(long time)
    {
        _recent.Enqueue(time);
        while (_recent.Peek() < time - (long)(LowOver * Stopwatch.Frequency))
            _recent.Dequeue();
        if (_lastFrame != 0 && time > _lastFrame)
        {
            float milliseconds = (time - _lastFrame) * 1000f / Stopwatch.Frequency;
            long part = time / (Stopwatch.Frequency * SlowestEveryMs / 1000);
            if (part != _part)
            {
                if (_partSlowest > 0 && _slowest.Count < 600)
                    _slowest.Add((_lastFrame, _partSlowest));
                (_part, _partSlowest) = (part, 0);
            }
            _partSlowest = Math.Max(_partSlowest, milliseconds);
        }
        _lastFrame = time;
    }

    /// <summary>The FPS of the slowest 1% of the last half minute's frames, of the app last asked about; null until there are enough.</summary>
    public float? LowFps()
    {
        long[] times;
        lock (_lock)
            times = _recent.ToArray();
        if (times.Length < 200)
            return null;
        var frames = new float[times.Length - 1];
        for (int i = 0; i < frames.Length; i++)
            frames[i] = (times[i + 1] - times[i]) * 1000f / Stopwatch.Frequency;
        Array.Sort(frames);
        int slowest = Math.Max(1, frames.Length / 100);
        float average = frames.AsSpan(frames.Length - slowest).ToArray().Average();
        return average > 0 ? 1000 / average : null;
    }

    /// <summary>The slowest frame of every tenth of a second since the last time, by Environment.TickCount64.</summary>
    public List<(long Time, float Milliseconds)> TakeSlowest()
    {
        long now = Environment.TickCount64, ticks = Stopwatch.GetTimestamp();
        lock (_lock)
        {
            var taken = _slowest.Select(s => (now - (ticks - s.Time) * 1000 / Stopwatch.Frequency, s.Milliseconds)).ToList();
            _slowest.Clear();
            return taken;
        }
    }

    /// <summary>For the probe: the API and kernel counts separately.</summary>
    public (float? Api, float? Kernel) RatesOf(int pid)
    {
        long now = Stopwatch.GetTimestamp();
        long stale = (long)(StaleAfter * Stopwatch.Frequency);
        lock (_lock)
            return _frames.TryGetValue(pid, out var f) ? (Rate(f.Api, now, stale), Rate(f.Kernel, now, stale)) : (null, null);
    }

    private static long Latest(Frames f) => Math.Max(f.Api.Count > 0 ? f.Api.Last() : 0, f.Kernel.Count > 0 ? f.Kernel.Last() : 0);

    private static float? Rate(Frames f, long now, long stale) => Rate(f.Api, now, stale) ?? Rate(f.Kernel, now, stale);

    /// <summary>Frames in the second up to the last one (the queue holds just that second).</summary>
    private static float? Rate(Queue<long> times, long now, long stale) =>
        times.Count > 0 && times.Last() >= now - stale ? (float)(times.Count / Window) : null;

    /// <summary>The process that started <paramref name="pid"/>, or 0 if unknown.</summary>
    private static int ParentOf(int pid)
    {
        var process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (process == IntPtr.Zero)
            return 0;
        try
        {
            // PROCESS_BASIC_INFORMATION (x64, 48 bytes): InheritedFromUniqueProcessId at 40.
            var info = new long[6];
            return NtQueryInformationProcess(process, 0, info, 48, out _) == 0 ? (int)info[5] : 0;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_session != 0)
        {
            ControlTrace(_session, null, InitProperties(), ControlStop);
            _session = 0;
        }
        if (_trace != InvalidTrace)
        {
            CloseTrace(_trace); // ends ProcessTrace on the reading thread
            _trace = InvalidTrace;
        }
        _thread?.Join(2000);
        Marshal.FreeHGlobal(_properties);
    }

    // ---- ETW ------------------------------------------------------------------------------

    // EVENT_TRACE_PROPERTIES (x64) is 120 bytes; the session name is copied in after it.
    private const int PropertiesHeaderSize = 120;
    private const int PropertiesSize = PropertiesHeaderSize + 2 * 256;

    // EVENT_TRACE_LOGFILEW (x64): 448 bytes.
    private const int LogFileSize = 448;
    private const int LogFileLoggerName = 8;
    private const int LogFileProcessTraceMode = 28;
    private const int LogFileEventRecordCallback = 424;

    private const int WnodeFlagTracedGuid = 0x00020000;
    private const int RealTimeMode = 0x00000100;
    private const int NoPerProcessorBuffering = 0x10000000;
    private const int ProcessTraceModeRealTime = 0x00000100;
    private const int ProcessTraceModeEventRecord = 0x10000000;
    private const uint ControlStop = 1;
    private const uint EnableControlEnable = 1;
    private const byte TraceLevelInformation = 4;
    private const int ErrorAccessDenied = 5;
    private const ulong InvalidTrace = ulong.MaxValue;
    private const int EventFilterTypeEventId = unchecked((int)0x80000200);
    private const int EnableTraceParametersVersion2 = 2;

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void EventRecordCallback(IntPtr eventRecord);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "StartTraceW")]
    private static extern int StartTrace(out ulong session, string name, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "ControlTraceW")]
    private static extern int ControlTrace(ulong session, string? name, IntPtr properties, uint control);

    [DllImport("advapi32.dll")]
    private static extern int EnableTraceEx2(ulong session, ref Guid provider, uint control, byte level, ulong matchAny, ulong matchAll, uint timeout, IntPtr parameters);

    [DllImport("advapi32.dll", EntryPoint = "OpenTraceW", SetLastError = true)]
    private static extern ulong OpenTrace(IntPtr logFile);

    [DllImport("advapi32.dll")]
    private static extern int ProcessTrace(ulong[] handles, uint count, IntPtr start, IntPtr end);

    [DllImport("advapi32.dll")]
    private static extern int CloseTrace(ulong trace);

    private const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int infoClass, long[] info, int length, out int returnLength);
}
