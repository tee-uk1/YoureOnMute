using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using H.NotifyIcon;
using YoureOnMute.Audio;
using YoureOnMute.Interop;
using YoureOnMute.Overlay;
using YoureOnMute.Resources;
using YoureOnMute.Settings;
using DrawingIcon = System.Drawing.Icon;

namespace YoureOnMute;

public partial class App : Application
{
    // Default hotkey: Win+Shift+Z. (Win+Shift+A, the old PowerToys shortcut, is often taken by other apps.)
    private const uint HotkeyModifiers = HotkeyManager.MOD_WIN | HotkeyManager.MOD_SHIFT;
    private const uint HotkeyKey = 0x5A; // VK_Z
    private const string HotkeyText = "Win+Shift+Z";

    private SingleInstance? _instance;
    private AppSettings _settings = new();
    private MicController? _mic;
    private HotkeyManager? _hotkey;
    private TaskbarIcon? _tray;
    private DotWindow? _dot;
    private MenuItem? _toggleItem;
    private byte[] _iconLiveBytes = [];
    private byte[] _iconMutedBytes = [];
    private bool? _shownMuted;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Already running? Then this launch (for example, a click on the pinned taskbar icon) just toggles mute.
        _instance = SingleInstance.TryClaim();
        if (_instance is null)
        {
            Shutdown();
            return;
        }

        _settings = SettingsStore.Load();

        _iconLiveBytes = ReadResource("Assets/Tray-Live.ico");
        _iconMutedBytes = ReadResource("Assets/Tray-Muted.ico");

        _mic = new MicController { AllMics = _settings.AllMics };
        // Raised on the UI thread for mute changes made anywhere and for mics being plugged in or removed.
        _mic.StateChanged += () => UpdateUi(_mic.IsMuted);

        _toggleItem = new MenuItem();
        _toggleItem.Click += (_, _) => Toggle();
        var sizeItem = new MenuItem { Header = Strings.MenuDotSize };
        foreach (var (size, label) in new[] { (DotSize.Small, Strings.DotSizeSmall), (DotSize.Medium, Strings.DotSizeMedium), (DotSize.Large, Strings.DotSizeLarge) })
        {
            var item = new MenuItem { Header = label, IsCheckable = true, IsChecked = size == _settings.DotSize, Tag = size };
            item.Click += (_, _) =>
            {
                _dot?.SetSize(size);
                _settings.DotSize = size;
                SettingsStore.Save(_settings);
                foreach (MenuItem other in sizeItem.Items) other.IsChecked = (DotSize)other.Tag == size;
            };
            sizeItem.Items.Add(item);
        }
        var opacityItem = new MenuItem { Header = Strings.MenuDotOpacity };
        foreach (var opacity in new[] { 0.75, 0.6, 0.45 })
        {
            var item = new MenuItem { Header = $"{opacity:P0}", IsCheckable = true, IsChecked = Math.Abs(opacity - _settings.DotIdleOpacity) < 0.001, Tag = opacity };
            item.Click += (_, _) =>
            {
                _dot?.SetIdleOpacity(opacity);
                _settings.DotIdleOpacity = opacity;
                SettingsStore.Save(_settings);
                foreach (MenuItem other in opacityItem.Items) other.IsChecked = (double)other.Tag == opacity;
            };
            opacityItem.Items.Add(item);
        }
        var quitItem = new MenuItem { Header = Strings.MenuQuit };
        quitItem.Click += (_, _) => Quit();

        _tray = new TaskbarIcon
        {
            Icon = CreateTrayIcon(muted: false),
            ToolTipText = Strings.AppName,
            NoLeftClickDelay = true,
            ContextMenu = new ContextMenu { Items = { _toggleItem, sizeItem, opacityItem, new Separator(), quitItem } },
        };
        _tray.TrayLeftMouseUp += (_, _) => Toggle();
        // false: don't put the process in Efficiency Mode, which could slow the hotkey response.
        _tray.ForceCreate(enablesEfficiencyMode: false);

        _dot = new DotWindow();
        _dot.SetSize(_settings.DotSize);
        _dot.SetIdleOpacity(_settings.DotIdleOpacity);
        _dot.Show();

        // Show the real OS state straight away (it may be muted from a previous run or another app).
        UpdateUi(_mic.IsMuted);

        _hotkey = new HotkeyManager();
        _hotkey.Pressed += Toggle;
        if (!_hotkey.Register(HotkeyModifiers, HotkeyKey))
        {
            MessageBox.Show(string.Format(Strings.HotkeyTaken, HotkeyText), Strings.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        // Later launches signal us to toggle.
        _instance.Listen(() => Dispatcher.BeginInvoke(Toggle));
    }

    private void Toggle()
    {
        if (_mic is null) return;
        // Mixed state (some mics live) counts as live, so the hotkey mutes them all.
        _mic.SetMuted(!_mic.IsMuted); // raises StateChanged, which updates the UI
    }

    private void UpdateUi(bool muted)
    {
        if (_tray is null || _toggleItem is null || _mic is null) return;

        if (!_mic.HasMic)
        {
            SetTrayIcon(muted: false);
            _dot?.Hide();
            _tray.ToolTipText = Strings.TooltipNoMic;
            _toggleItem.Header = Strings.MenuMute;
            _toggleItem.IsEnabled = false;
            return;
        }

        SetTrayIcon(muted);
        if (_dot is not null)
        {
            _dot.SetMuted(muted);
            if (!_dot.IsVisible) _dot.Show();
        }
        _tray.ToolTipText = string.Format(muted ? Strings.TooltipMuted : Strings.TooltipLive, HotkeyText);
        _toggleItem.Header = muted ? Strings.MenuUnmute : Strings.MenuMute;
        _toggleItem.IsEnabled = true;
    }

    private void Quit()
    {
        // Never leave a mic muted after a normal quit.
        _mic?.UnmuteWhatWeMuted();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkey?.Dispose();
        _dot?.Close();
        _tray?.Dispose();
        _mic?.Dispose();
        _instance?.Dispose();
        base.OnExit(e);
    }

    /// <summary>
    /// Swaps the tray icon only when the state changes. H.NotifyIcon disposes the previous Icon
    /// whenever a new one is set, so every swap gets a freshly created Icon (never a cached one).
    /// </summary>
    private void SetTrayIcon(bool muted)
    {
        if (_tray is null || _shownMuted == muted) return;
        _tray.Icon = CreateTrayIcon(muted);
        _shownMuted = muted;
    }

    /// <summary>Creates the .ico frame that matches the small-icon size for the current DPI.</summary>
    private DrawingIcon CreateTrayIcon(bool muted)
    {
        using var stream = new MemoryStream(muted ? _iconMutedBytes : _iconLiveBytes);
        int size = GetSystemMetrics(SM_CXSMICON);
        return new DrawingIcon(stream, size, size);
    }

    private static byte[] ReadResource(string path)
    {
        var info = GetResourceStream(new Uri($"pack://application:,,,/{path}"))
                   ?? throw new InvalidOperationException($"Missing resource {path}");
        using var stream = info.Stream;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private const int SM_CXSMICON = 49;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
}
