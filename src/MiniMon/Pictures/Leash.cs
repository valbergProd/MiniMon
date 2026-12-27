using System.Security.AccessControl;

namespace MiniMon;

/// <summary>
/// What keeps another process going: a name in Windows that is there for as long as this is held. It's gone when it's let go, and when
/// MiniMon ends, however that happens. So nothing goes on searching for a MiniMon that's closed, updated or uninstalled.
/// </summary>
internal sealed class Leash : IDisposable
{
    private readonly EventWaitHandle _held;

    public string Name { get; } = $@"Local\MiniMon.{Guid.NewGuid():N}";

    public Leash() => _held = new EventWaitHandle(false, EventResetMode.ManualReset, Name);

    public void Dispose()
    {
        if (!_held.SafeWaitHandle.IsClosed)
            _held.Set(); // who waits for it knows at once
        _held.Dispose();
    }

    /// <summary>Whether it's still held after so many milliseconds. It isn't kept open for longer than that: then it would never be gone.</summary>
    private static bool IsHeld(string name, int after)
    {
        try
        {
            if (!EventWaitHandleAcl.TryOpenExisting(name, EventWaitHandleRights.Synchronize, out var held))
                return false;
            using (held)
                return !held.WaitOne(after);
        }
        catch (UnauthorizedAccessException)
        {
            Thread.Sleep(after);
            return true; // it's there, but by a MiniMon with an administrator's rights
        }
    }

    /// <summary>In the other process, which ends when it's let go.</summary>
    /// <returns>False if that has happened already: then there's nothing to begin with.</returns>
    public static bool Follow(string name)
    {
        if (!IsHeld(name, 0))
            return false;
        new Thread(() =>
        {
            while (IsHeld(name, 250))
            {
            }
            Environment.Exit(3);
        }) { IsBackground = true, Name = "leash" }.Start();
        return true;
    }
}
