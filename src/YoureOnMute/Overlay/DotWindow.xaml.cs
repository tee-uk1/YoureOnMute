using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using YoureOnMute.Resources;

namespace YoureOnMute.Overlay;

public enum DotSize { Small, Medium, Large }

/// <summary>
/// The on-screen status dot: rose with a slashed mic when muted, sky blue with a plain mic when live,
/// with a small "Muted" / "Live" label underneath.
/// Always on top, never takes focus, click-through, and excluded from screen capture.
/// </summary>
public partial class DotWindow : Window
{
    private static readonly Brush MutedBrush = Frozen("#EE5E5E");
    private static readonly Brush LiveBrush = Frozen("#4F8FF7");

    /// <summary>Dot diameter for the current size, in DIPs (scaled by the monitor's DPI).</summary>
    private double _diameter = Diameter(DotSize.Medium);
    /// <summary>Gap from the right edge of the work area, in DIPs.</summary>
    private const double RightMargin = 12;
    /// <summary>Gap from the top: sits below a maximised window's caption buttons, which it would otherwise cover.</summary>
    private const double TopMargin = 44;

    private IntPtr _hwnd;
    /// <summary>Window size in DIPs: the dot plus the label under it.</summary>
    private double _windowWidth, _windowHeight;

    public DotWindow()
    {
        InitializeComponent();
        Layout();
        Opacity = _idleOpacity;
        SourceInitialized += OnSourceInitialized;
    }

    public DotSize Size { get; private set; } = DotSize.Medium;

    /// <summary>Default opacity while idle: see-through, so it doesn't hide what's behind it.</summary>
    public const double DefaultIdleOpacity = 0.6;

    /// <summary>After a state change the dot is fully solid for this long, then fades to the idle opacity.</summary>
    private static readonly TimeSpan SolidHold = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan FadeDuration = TimeSpan.FromMilliseconds(500);

    private double _idleOpacity = DefaultIdleOpacity;
    private bool? _shownMuted;

    /// <summary>Sets the idle opacity, from 0.1 (faint) to 1 (solid).</summary>
    public void SetIdleOpacity(double opacity)
    {
        _idleOpacity = Math.Clamp(opacity, 0.1, 1.0);
        BeginAnimation(OpacityProperty, null);
        Opacity = _idleOpacity;
    }

    public static double Diameter(DotSize size) => size switch
    {
        DotSize.Small => 48,
        DotSize.Large => 84,
        _ => 64,
    };

    public void SetSize(DotSize size)
    {
        Size = size;
        _diameter = Diameter(size);
        Layout();
        PlaceTopRight();
    }

    public void SetMuted(bool muted)
    {
        Disc.Fill = muted ? MutedBrush : LiveBrush;
        Slash.Visibility = muted ? Visibility.Visible : Visibility.Collapsed;
        StateLabel.Text = muted ? Strings.DotMuted : Strings.DotLive;

        if (_shownMuted != muted)
        {
            _shownMuted = muted;
            FlashSolid();
        }
    }

    /// <summary>Fully solid for about a second, then fades back to the idle opacity.</summary>
    private void FlashSolid()
    {
        var anim = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(SolidHold)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(_idleOpacity, KeyTime.FromTimeSpan(SolidHold + FadeDuration),
            new QuadraticEase { EasingMode = EasingMode.EaseInOut }));

        // When the animation stops, Opacity falls back to its local value: the idle opacity.
        Opacity = _idleOpacity;
        BeginAnimation(OpacityProperty, anim);
    }

    /// <summary>
    /// Sizes the dot and label for the current dot size. The window is measured with the longer
    /// label, so it doesn't change size (or shift) when the state flips.
    /// </summary>
    private void Layout()
    {
        DotView.Width = DotView.Height = _diameter;
        StateLabel.FontSize = Math.Max(12, Math.Round(_diameter * 0.25, 1));
        LabelBorder.CornerRadius = new CornerRadius(StateLabel.FontSize * 0.6);
        LabelBorder.Padding = new Thickness(StateLabel.FontSize * 0.55, 1, StateLabel.FontSize * 0.55, 3);

        string current = StateLabel.Text;
        StateLabel.Text = Strings.DotLive.Length >= Strings.DotMuted.Length ? Strings.DotLive : Strings.DotMuted;
        LabelBorder.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        var label = LabelBorder.DesiredSize;
        StateLabel.Text = current;

        _windowWidth = Math.Ceiling(Math.Max(_diameter, label.Width));
        _windowHeight = Math.Ceiling(_diameter + label.Height);
        Width = _windowWidth;
        Height = _windowHeight;
    }

    /// <summary>
    /// Default position: top-right of the primary monitor's work area.
    /// Placed in physical pixels with Win32, because WPF's Left/Top can be converted with another
    /// monitor's scaling when monitors use different DPIs (PerMonitorV2).
    /// </summary>
    public void PlaceTopRight()
    {
        if (_hwnd == IntPtr.Zero) return;

        var monitor = MonitorFromPoint(new POINT(), MONITOR_DEFAULTTOPRIMARY);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return;
        double scale = GetDpiForMonitor(monitor, 0, out uint dpiX, out _) == 0 ? dpiX / 96.0 : 1.0;

        int width = (int)Math.Round(_windowWidth * scale);
        int height = (int)Math.Round(_windowHeight * scale);
        int x = info.rcWork.Right - width - (int)Math.Round(RightMargin * scale);
        int y = info.rcWork.Top + (int)Math.Round(TopMargin * scale);

        // Twice: the first move can cross onto a monitor with a different DPI, and WPF then
        // resizes the window for that DPI; the second call pins the exact final rectangle.
        for (int i = 0; i < 2; i++)
        {
            SetWindowPos(_hwnd, HWND_TOPMOST, x, y, width, height, SWP_NOACTIVATE);
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = _hwnd = new WindowInteropHelper(this).Handle;

        // Tool window (no Alt+Tab), never activated, and click-through.
        long ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        ex |= WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_LAYERED;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(ex));

        // Invisible in screen shares, screenshots and recordings (Windows 10 2004+).
        SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);

        PlaceTopRight();
    }

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TRANSPARENT = 0x00000020, WS_EX_TOOLWINDOW = 0x00000080,
                       WS_EX_LAYERED = 0x00080000, WS_EX_NOACTIVATE = 0x08000000;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint MONITOR_DEFAULTTOPRIMARY = 1;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType, out uint dpiX, out uint dpiY);
}
