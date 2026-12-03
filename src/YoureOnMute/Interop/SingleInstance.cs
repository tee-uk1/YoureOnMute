using System.Threading;

namespace YoureOnMute.Interop;

/// <summary>
/// Keeps one copy of the app running. A second launch (for example, clicking the pinned taskbar
/// icon while the app is already running in the tray) signals the first copy to toggle mute, then exits.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    // "Local\": per Windows session, so each signed-in user has their own copy.
    private const string MutexName = @"Local\10xT.YoureOnMute.Instance";
    private const string ToggleEventName = @"Local\10xT.YoureOnMute.Toggle";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _toggleEvent;
    private RegisteredWaitHandle? _wait;

    private SingleInstance(Mutex mutex, EventWaitHandle toggleEvent)
    {
        _mutex = mutex;
        _toggleEvent = toggleEvent;
    }

    /// <summary>
    /// Returns the instance owner if this is the first copy. Otherwise signals the running copy to
    /// toggle and returns null: the caller should exit straight away.
    /// </summary>
    public static SingleInstance? TryClaim()
    {
        var toggleEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ToggleEventName);
        var mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            toggleEvent.Set();
            toggleEvent.Dispose();
            mutex.Dispose();
            return null;
        }
        return new SingleInstance(mutex, toggleEvent);
    }

    /// <summary>Calls <paramref name="onToggle"/> (on a thread-pool thread) each time another launch asks to toggle.</summary>
    public void Listen(Action onToggle)
    {
        _wait = ThreadPool.RegisterWaitForSingleObject(_toggleEvent, (_, _) => onToggle(), null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        _wait?.Unregister(null);
        _toggleEvent.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
