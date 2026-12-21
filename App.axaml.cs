using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Microsoft.Win32;

namespace TrayAccordion;

public partial class App : Application
{
    private MainWindow? _window;
    private NativeMenuItem? _startupItem;
    public Settings Settings { get; private set; } = new();

    public override void Initialize()
    {
        // Without this, macOS shows the app as "Avalonia Application"
        // in the menu bar and the Force Quit list.
        Name = Strings.AppName;
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Settings = Settings.Load();
            ApplyStartupRegistration();
            // Remove the previous executable an in-app update set
            // aside as "<exe>.old" (best effort, Windows only).
            if (OperatingSystem.IsWindows()) Updater.CleanupOldExecutable();

            _window = new MainWindow(this);

            var tray = new TrayIcon
            {
                ToolTipText = Strings.AppName,
                Icon = LoadIcon(),
            };
            tray.Clicked += (_, _) => ToggleWindow();

            var menu = new NativeMenu();
            var openItem = new NativeMenuItem(Strings.OpenClose);
            openItem.Click += (_, _) => ToggleWindow();
            menu.Items.Add(openItem);
            if (OperatingSystem.IsMacOS())
            {
                var updateItem = new NativeMenuItem(Strings.CheckForUpdates);
                updateItem.Click += (_, _) => UpdateWindow.ShowManualCheck();
                menu.Items.Add(updateItem);
            }
            if (OperatingSystem.IsWindows())
            {
                _startupItem = new NativeMenuItem(Strings.LaunchAtStartup)
                {
                    ToggleType = NativeMenuItemToggleType.CheckBox,
                    IsChecked = Settings.StartWithWindows,
                };
                _startupItem.Click += (_, _) =>
                {
                    Settings.StartWithWindows = _startupItem.IsChecked;
                    Settings.Save();
                    ApplyStartupRegistration();
                };
                menu.Items.Add(_startupItem);
            }
            menu.Items.Add(new NativeMenuItemSeparator());
            var exitItem = new NativeMenuItem(Strings.Quit);
            exitItem.Click += (_, _) => desktop.Shutdown();
            menu.Items.Add(exitItem);
            // macOS: TrayIcon.Clicked is not delivered to the app there
            // (verified on a real Mac with v0.6.3-v0.6.5: the status item
            // highlights on click but no event ever arrives), so macOS
            // opens this menu on icon click and toggles the panel from
            // the menu item, like v0.6.1 did. Windows toggles on icon
            // click and shows this menu on right-click.
            tray.Menu = menu;

            TrayIcon.SetIcons(this, new TrayIcons { tray });

            // Update cue (v0.6.14): when the version changed since
            // the last run, this launch is the restart right after
            // an in-app update — open the panel once so the user
            // can see the update landed (the footer shows the new
            // version number). A first-ever run only records the
            // version: that launch comes from the installer, whose
            // completion screen has its own launch button.
            var currentVersion = Updater.CurrentVersion.ToString(3);
            var justUpdated = UpdateCue.ShouldOpenPanel(Settings.LastRunVersion, currentVersion);
            if (Settings.LastRunVersion != currentVersion)
            {
                Settings.LastRunVersion = currentVersion;
                Settings.Save();
            }
            if (justUpdated) _window.ShowNearTray();

            // A few seconds after launch: if the app sits in a folder it
            // cannot write to (Downloads etc.), explain once that in-app
            // updates need the app to live somewhere writable. Otherwise
            // run the silent update check; its window only appears when a
            // newer release exists.
            _ = Task.Run(async () =>
            {
                await Task.Delay(3000);
                if (!Settings.LocationNoticeShown && !Updater.CheckInstallLocationWritable())
                {
                    Settings.LocationNoticeShown = true;
                    Settings.Save();
                    await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(
                        () => new NoticeWindow().Show());
                    return;
                }
                await UpdateWindow.CheckOnStartupAsync();
            });
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static WindowIcon? LoadIcon()
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri("avares://TrayAccordion/app.ico"));
            return new WindowIcon(stream);
        }
        catch { return null; }
    }

    public void ToggleWindow()
    {
        if (_window is null) return;
        _window.LastToggleUtc = DateTime.UtcNow;
        if (_window.IsVisible)
        {
            // While a modal dialog owned by the panel is open (the
            // memo-folder delete confirmation, the rename dialog),
            // hiding the window would hide the dialog with it and
            // strand the user; bring the panel forward instead.
            if (_window.IsInteractionBusy) { _window.Activate(); return; }
            _window.Hide();
        }
        else _window.ShowNearTray();
    }

    public void Quit()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    private void ApplyStartupRegistration()
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key is null) return;
            if (Settings.StartWithWindows)
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe)) key.SetValue("TrayAccordion", $"\"{exe}\"");
            }
            else
            {
                key.DeleteValue("TrayAccordion", throwOnMissingValue: false);
            }
        }
        catch { /* ignore */ }
    }
}
