namespace TrayAccordion;

/// Decides whether this launch is the first one after an in-app
/// update replaced the app. The app records the version it last
/// ran with (Settings.LastRunVersion); when the current version
/// differs, the previous process must have been the old version
/// that downloaded this one — so the panel opens once to show
/// the update landed (the new version number is in the footer).
/// A first-ever run (nothing recorded yet) only records the
/// version and does not open the panel: that launch came from
/// the installer, whose completion screen has its own launch
/// button.
public static class UpdateCue
{
    public static bool ShouldOpenPanel(string? lastRunVersion, string currentVersion) =>
        lastRunVersion is not null && lastRunVersion != currentVersion;
}
