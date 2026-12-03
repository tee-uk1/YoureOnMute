using System.Windows.Threading;
using NAudio.CoreAudioApi;

namespace YoureOnMute.Audio;

/// <summary>
/// Mutes and unmutes the Windows capture endpoints and reports mute changes made anywhere:
/// by us, another app, the Windows sound settings or a headset button.
///
/// <para>With <see cref="AllMics"/> on (the default) it controls every active mic. The combined state is
/// "muted" only when every one of them is muted: if any mic is live, we say live, so the dot never claims
/// you're safe while one mic can still be heard.</para>
///
/// <para>Mics plugged in, unplugged, enabled, disabled or made default are picked up live. With All mics on,
/// a newly connected mic takes the current state (muted stays muted).</para>
///
/// Create and use this on the UI thread. <see cref="StateChanged"/> is always raised on the UI thread.
/// </summary>
public sealed class MicController : IDisposable
{
    private readonly MMDeviceEnumerator _enumerator = new();
    private readonly MMDeviceNotificationClient _notifications;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _refreshTimer;

    /// <summary>Every active capture device, by endpoint ID, each with its own mute-change subscription.</summary>
    private readonly Dictionary<string, (MMDevice Device, AudioEndpointVolumeNotificationDelegate Handler)> _mics = [];
    /// <summary>Endpoints this app muted, so Quit can unmute exactly those.</summary>
    private readonly HashSet<string> _mutedByUs = [];

    private string? _defaultId;
    private bool _allMics = true;
    /// <summary>The combined state as last reported; a new mic is muted to match when this is true.</summary>
    private bool _lastMuted;

    /// <summary>Raised on the UI thread whenever the combined mute state or the set of mics may have changed.</summary>
    public event Action? StateChanged;

    public MicController()
    {
        // Device notifications arrive in bursts (a USB headset adds several endpoints), so coalesce them.
        _refreshTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, OnRefreshTimer, _dispatcher);
        _refreshTimer.Stop();

        // Marshalled to this (UI) thread by NAudio.
        _notifications = _enumerator.CreateNotificationClient(useSynchronizationContext: true);
        _notifications.DeviceAdded += (_, _) => ScheduleRefresh();
        _notifications.DeviceRemoved += (_, _) => ScheduleRefresh();
        _notifications.DeviceStateChanged += (_, _) => ScheduleRefresh();
        _notifications.DefaultDeviceChanged += (_, e) => { if (e.Flow == DataFlow.Capture) ScheduleRefresh(); };

        Refresh(applyToNewMics: false);
        _lastMuted = IsMuted;
    }

    /// <summary>True: control every active mic. False: only the Windows default mic.</summary>
    public bool AllMics
    {
        get => _allMics;
        set
        {
            if (_allMics == value) return;
            _allMics = value;
            RaiseStateChanged();
        }
    }

    public bool HasMic => Targets().Any();

    /// <summary>The number of active mics (for diagnostics and the settings page).</summary>
    public int MicCount => _mics.Count;

    /// <summary>True only when every mic we control is muted (false when there is no mic).</summary>
    public bool IsMuted
    {
        get
        {
            bool any = false;
            foreach (var device in Targets())
            {
                any = true;
                if (!TryGetMute(device, out bool muted) || !muted) return false;
            }
            return any;
        }
    }

    /// <summary>Mutes or unmutes every mic we control. Returns false if there is no mic.</summary>
    public bool SetMuted(bool muted)
    {
        bool any = false;
        foreach (var device in Targets().ToList())
        {
            any = true;
            SetDeviceMuted(device, muted);
        }
        if (!muted) _mutedByUs.Clear();
        RaiseStateChanged();
        return any;
    }

    /// <summary>Unmutes the mics this app muted and that are still muted. Used on Quit.</summary>
    public void UnmuteWhatWeMuted()
    {
        foreach (var id in _mutedByUs.ToList())
        {
            if (_mics.TryGetValue(id, out var mic) && TryGetMute(mic.Device, out bool muted) && muted)
            {
                SetDeviceMuted(mic.Device, false);
            }
        }
        _mutedByUs.Clear();
    }

    private IEnumerable<MMDevice> Targets()
    {
        if (_allMics) return _mics.Values.Select(m => m.Device);
        return _defaultId is not null && _mics.TryGetValue(_defaultId, out var mic) ? [mic.Device] : [];
    }

    private void SetDeviceMuted(MMDevice device, bool muted)
    {
        try
        {
            bool wasMuted = device.AudioEndpointVolume.Mute;
            device.AudioEndpointVolume.Mute = muted;
            if (muted && !wasMuted) _mutedByUs.Add(device.ID);
            if (!muted) _mutedByUs.Remove(device.ID);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            // The device went away mid-call; the device notification will refresh the list.
            ScheduleRefresh();
        }
    }

    private static bool TryGetMute(MMDevice device, out bool muted)
    {
        try
        {
            muted = device.AudioEndpointVolume.Mute;
            return true;
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            muted = false;
            return false;
        }
    }

    private void ScheduleRefresh()
    {
        _refreshTimer.Stop();
        _refreshTimer.Start();
    }

    private void OnRefreshTimer(object? sender, EventArgs e)
    {
        _refreshTimer.Stop();
        Refresh(applyToNewMics: true);
        RaiseStateChanged();
    }

    /// <summary>Re-reads the active capture devices and the default mic, subscribing to new ones.</summary>
    private void Refresh(bool applyToNewMics)
    {
        var seen = new HashSet<string>();
        foreach (var device in _enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            string id = device.ID;
            seen.Add(id);
            if (_mics.ContainsKey(id))
            {
                device.Dispose();
                continue;
            }

            var mic = device;
            AudioEndpointVolumeNotificationDelegate handler = data => OnVolumeNotification(id, data.Muted);
            mic.AudioEndpointVolume.OnVolumeNotification += handler;
            _mics[id] = (mic, handler);

            // Rule: with All mics on, a newly connected mic takes the current state (muted stays muted).
            if (applyToNewMics && _allMics && _lastMuted)
            {
                SetDeviceMuted(mic, true);
            }
        }

        foreach (var id in _mics.Keys.Where(id => !seen.Contains(id)).ToList())
        {
            Remove(id);
        }

        _defaultId = _enumerator.TryGetDefaultAudioEndpoint(DataFlow.Capture, Role.Console, out var def) && def is not null
            ? DisposeAndGetId(def)
            : null;
    }

    private static string DisposeAndGetId(MMDevice device)
    {
        string id = device.ID;
        device.Dispose();
        return id;
    }

    /// <summary>Called on a Windows audio worker thread: hop to the UI thread and do nothing else here.</summary>
    private void OnVolumeNotification(string id, bool muted)
    {
        _dispatcher.BeginInvoke(() =>
        {
            // Unmuted from somewhere else: it's no longer ours to unmute on Quit.
            if (!muted) _mutedByUs.Remove(id);
            RaiseStateChanged();
        });
    }

    private void RaiseStateChanged()
    {
        _lastMuted = IsMuted;
        StateChanged?.Invoke();
    }

    private void Remove(string id)
    {
        if (!_mics.Remove(id, out var mic)) return;
        try { mic.Device.AudioEndpointVolume.OnVolumeNotification -= mic.Handler; } catch { /* device already gone */ }
        mic.Device.Dispose();
        _mutedByUs.Remove(id);
    }

    public void Dispose()
    {
        _refreshTimer.Stop();
        _notifications.Dispose();
        foreach (var id in _mics.Keys.ToList()) Remove(id);
        _enumerator.Dispose();
    }
}
