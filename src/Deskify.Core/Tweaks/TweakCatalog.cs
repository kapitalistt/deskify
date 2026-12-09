namespace Deskify.Core.Tweaks;

public static class TweakCatalog
{
    private static TweakSetting Toggle(string key, string title, string description = "") =>
        new(key, title, TweakSettingKind.Toggle, "false", description);

    public static readonly TweakDefinition TrayIconSpacing = new(
        "taskbar-notification-icon-spacing",
        "Tray icon spacing",
        "Tighter or wider spacing between tray icons, optionally in a grid of several rows.",
        "", "1.5", Windows11Only: true,
        [
            new("notificationIconWidth", "Tray icon width", TweakSettingKind.Number, "24",
                "Windows 11 default is 32. With a vertical taskbar this sets the icon height.") { Min = 8, Max = 64, Unit = NumberUnit.Pixels },
            new("notificationIconRows", "Tray icon rows", TweakSettingKind.Number, "1",
                "More than one row arranges tray icons in a grid.") { Min = 1, Max = 4 },
            new("gridArrangement", "Grid arrangement", TweakSettingKind.Choice, "rowFirstLeftToRight",
                "Order of icons when there is more than one row.")
            {
                Options =
                [
                    new("rowFirstLeftToRight", "Row first, left to right"),
                    new("columnFirstTopToBottom", "Column first, top to bottom"),
                    new("rowFirstBottomRowFirst", "Row first, bottom row first"),
                    new("columnFirstBottomToTop", "Column first, bottom to top"),
                    new("columnFirstBottomToTopRightToLeft", "Column first, bottom to top, right to left"),
                ],
            },
            new("overflowIconWidth", "Overflow icon width", TweakSettingKind.Number, "32",
                "Icons in the popup that opens from the arrow. Windows 11 default is 40.") { Min = 16, Max = 64, Unit = NumberUnit.Pixels },
            new("overflowIconsPerRow", "Overflow icons per row", TweakSettingKind.Number, "5",
                "Most icons in one row of that popup. Windows 11 default is 5.") { Min = 1, Max = 12 },
        ]);

    public static readonly TweakDefinition TraySystemIcons = new(
        "taskbar-tray-system-icon-tweaks",
        "Tray system icons",
        "Hide volume, network, battery, microphone, location and other system icons, the bell, or resize Show desktop.",
        "", "1.3.2", Windows11Only: false,
        [
            Toggle("hideVolumeIcon", "Hide volume icon"),
            Toggle("hideNetworkIcon", "Hide network icon"),
            Toggle("hideBatteryIcon", "Hide battery icon"),
            Toggle("grayscaleBatteryIcon", "Grayscale battery icon", "Show the battery icon in the text color instead of green or yellow."),
            Toggle("hideMicrophoneIcon", "Hide microphone icon"),
            Toggle("hideGeolocationIcon", "Hide location icon"),
            Toggle("hideStudioEffectsIcon", "Hide Studio Effects icon"),
            Toggle("hideRecallIcon", "Hide Recall icon"),
            Toggle("hideLanguageBar", "Hide language bar"),
            Toggle("hideLanguageSupplementaryIcons", "Hide language extra icons"),
            new("hideBellIcon", "Hide bell icon", TweakSettingKind.Choice, "never")
            {
                Options =
                [
                    new("never", "Never"),
                    new("whenInactive", "When there are no new notifications"),
                    new("whenInactiveAndNoDnd", "No new notifications and Do not disturb is off"),
                    new("always", "Always"),
                ],
            },
            new("showDesktopButtonWidth", "Show desktop button width", TweakSettingKind.Number, "12",
                "0 hides the button. With a vertical taskbar this sets its height.") { Min = 0, Max = 48, Unit = NumberUnit.Pixels },
        ]);

    public static readonly TweakDefinition TrayShowAll = new(
        "taskbar-notification-icons-show-all",
        "Show all tray icons",
        "Brings back the option to always show every tray icon, show new ones, or hide them all.",
        "", "1.1", Windows11Only: true,
        [
            new("mode", "Mode", TweakSettingKind.Choice, "showAll")
            {
                Options =
                [
                    new("showAll", "Show all icons"),
                    new("showNew", "Show new icons, leave existing ones"),
                    new("hideAll", "Hide all icons"),
                ],
            },
        ]);

    public static readonly TweakDefinition TrayAutoHide = new(
        "taskbar-tray-show-on-hover",
        "Tray auto-hide",
        "Fades the tray area out when you're not using it and back in when you point at it.",
        "", "1.0.1", Windows11Only: false,
        [
            new("hiddenOpacity", "Hidden opacity", TweakSettingKind.Number, "10",
                "How visible the tray stays while hidden. 0 is invisible.") { Min = 0, Max = 100, Unit = NumberUnit.Percent },
            new("hideDelay", "Hide delay", TweakSettingKind.Number, "500",
                "Wait after the pointer leaves before hiding.") { Min = 0, Max = 5000, Step = 50, Unit = NumberUnit.Milliseconds },
            new("fadeDuration", "Fade duration", TweakSettingKind.Number, "200",
                "Length of the fade. 0 switches instantly.") { Min = 0, Max = 2000, Step = 10, Unit = NumberUnit.Milliseconds },
        ]);

    public static readonly IReadOnlyList<TweakDefinition> Tray = [TrayIconSpacing, TraySystemIcons, TrayShowAll, TrayAutoHide];

    public static IReadOnlyList<TweakDefinition> All => Tray;

    public static TweakDefinition? Find(string id) => All.FirstOrDefault(t => t.Id == id);
}
