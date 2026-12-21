using System.Threading;
using Avalonia;

namespace TrayAccordion;

internal static class Program
{
    private static Mutex? _singleInstanceMutex;

    [STAThread]
    public static void Main(string[] args)
    {
        // Single instance: launching the app again while it already
        // sits in the tray (the Start menu shortcut, the installer's
        // launch button) would run two processes over the same data
        // files, whose saves could interleave and lose memos/links.
        // The second instance exits quietly — with one exception:
        // right after an in-app update, the NEW process starts while
        // the OLD one is still quitting, so the new one waits a few
        // seconds for the old process to release the mutex before
        // giving up.
        if (!AcquireSingleInstance()) return;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static bool AcquireSingleInstance()
    {
        try
        {
            _singleInstanceMutex = new Mutex(
                initiallyOwned: true, "TrayAccordion.SingleInstance", out var createdNew);
            if (createdNew) return true;
            for (var i = 0; i < 10; i++)
            {
                try
                {
                    if (_singleInstanceMutex.WaitOne(TimeSpan.FromMilliseconds(500)))
                        return true;
                }
                catch (AbandonedMutexException)
                {
                    return true; // the previous instance died without releasing
                }
            }
            return false;
        }
        catch
        {
            return true; // never let the guard itself block startup
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();
}
