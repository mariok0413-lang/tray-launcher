using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace TrayLauncherSetup;

public partial class App : Application
{
    public override void Initialize()
    {
        Name = "Tray Launcher Setup";
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? Array.Empty<string>();
            var uninstall = args.Any(a =>
                string.Equals(a, "/uninstall", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase));
            desktop.MainWindow = new MainWindow(uninstall);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
