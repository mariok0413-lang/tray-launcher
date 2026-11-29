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

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Settings = Settings.Load();
            ApplyStartupRegistration();

            _window = new MainWindow(this);

            var tray = new TrayIcon
            {
                ToolTipText = "トレイランチャー",
                Icon = LoadIcon(),
            };
            tray.Clicked += (_, _) => ToggleWindow();

            var menu = new NativeMenu();
            var openItem = new NativeMenuItem("開く / 閉じる");
            openItem.Click += (_, _) => ToggleWindow();
            _startupItem = new NativeMenuItem("Windows起動時に自動で開く")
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
            var exitItem = new NativeMenuItem("終了");
            exitItem.Click += (_, _) => desktop.Shutdown();
            menu.Items.Add(openItem);
            if (OperatingSystem.IsWindows())
            {
                menu.Items.Add(_startupItem);
            }
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(exitItem);
            // macOS: attaching a menu makes every click on the status item
            // open the menu and swallows TrayIcon.Clicked, so the panel
            // could not be toggled by clicking the icon. On macOS the icon
            // click toggles the panel instead, and quitting lives in a
            // button inside the panel. Windows keeps the right-click menu.
            if (OperatingSystem.IsWindows())
            {
                tray.Menu = menu;
            }

            TrayIcon.SetIcons(this, new TrayIcons { tray });

            // Silent update check a few seconds after launch; the window
            // only appears when a newer release exists.
            _ = Task.Run(async () =>
            {
                await Task.Delay(3000);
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
        if (_window.IsVisible) _window.Hide();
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
