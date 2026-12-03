using YoureOnMute.Overlay;

namespace YoureOnMute.Settings;

/// <summary>
/// Everything the user can change, saved as JSON. Every property has its default here, so a missing
/// or older file just fills in the defaults. More settings join as their features are built.
/// </summary>
public sealed class AppSettings
{
    /// <summary>True: the hotkey controls every active mic. False: only the Windows default mic.</summary>
    public bool AllMics { get; set; } = true;

    public DotSize DotSize { get; set; } = DotSize.Medium;

    /// <summary>The dot's opacity while idle (it's fully solid for a moment after each state change).</summary>
    public double DotIdleOpacity { get; set; } = DotWindow.DefaultIdleOpacity;
}
