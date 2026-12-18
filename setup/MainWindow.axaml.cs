using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace TrayLauncherSetup;

public partial class MainWindow : Window
{
    private readonly List<Border> _segments = new();

    // Normal palette: HUD cyan accents (#22D3EE family) and emerald
    // (#34D399) for success marks. On an install error the whole window
    // switches to the error palette — cyan becomes red, green becomes
    // amber — via ApplyErrorTheme(). These are instance fields (not
    // static) so the swap only affects this window.
    private IBrush _segmentOff = new SolidColorBrush(Color.FromArgb(36, 34, 211, 238));
    private IBrush _segmentOn = new SolidColorBrush(Color.Parse("#22D3EE"));
    private BoxShadows _segmentGlow = BoxShadows.Parse("0 0 9 0 #8022D3EE");
    private readonly SolidColorBrush _gridBrush = new(Color.FromArgb(13, 34, 211, 238));
    private IBrush _checkBrush = new SolidColorBrush(Color.Parse("#34D399"));
    private IBrush _logTextBrush = new SolidColorBrush(Color.Parse("#9FD8EF"));
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#F87171"));
    private static readonly Color CheckColor = Color.Parse("#34D399");
    private static readonly Color LogTextColor = Color.Parse("#9FD8EF");
    private double _lastFraction;
    private bool _errorTheme;

    public MainWindow(bool uninstallMode)
    {
        InitializeComponent();
        TitleText.Text = Strings.SetupTitle;
        BuildGridLines();
        BuildSegments();
        LoadIcon();

        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        CloseButton.Click += (_, _) => Close();
        TitleBar.PointerPressed += TitleBar_PointerPressed;

        if (uninstallMode)
        {
            Page1.IsVisible = false;
            PageUninstall.IsVisible = true;
            UninstallHeadingText.Text = Strings.UninstallHeading;
            UninstallBodyText.Text = Strings.UninstallBody;
            UninstallButton.Content = Strings.Uninstall;
            CancelButton.Content = Strings.Cancel;
            StatusText.Text = Strings.Ready;
            UninstallButton.Click += UninstallButton_Click;
            CancelButton.Click += (_, _) => Close();
        }
        else
        {
            HeadingText.Text = Strings.InstallHeading;
            DescText.Text = Strings.Description;
            LocLabel.Text = Strings.InstallLocationLabel;
            PathText.Text = Paths.InstallDir;
            AutoStartCheck.Content = Strings.AutoStart;
            AutoStartCheck.IsChecked = true;
            StartMenuCheck.Content = Strings.StartMenu;
            StartMenuCheck.IsChecked = true;
            InstallButton.Content = Strings.Install;
            InstallingText.Text = Strings.Installing;
            CompleteText.Text = Strings.CompleteHeading;
            CompleteHintText.Text = Strings.CompleteHint;
            LaunchCheck.Content = Strings.LaunchNow;
            LaunchCheck.IsChecked = true;
            DoneButton.Content = Strings.Done;
            StatusText.Text = Strings.Ready;
            InstallButton.Click += InstallButton_Click;
            DoneButton.Click += DoneButton_Click;
        }
    }

    private void LoadIcon()
    {
        try
        {
            using (var png = AssetLoader.Open(new Uri("avares://TrayLauncherSetup/Assets/icon.png")))
                AppIcon.Source = new Bitmap(png);
            using (var ico = AssetLoader.Open(new Uri("avares://TrayLauncherSetup/app.ico")))
                Icon = new WindowIcon(ico);
        }
        catch { /* icon is decorative */ }
    }

    private void BuildGridLines()
    {
        for (var x = 44; x < 880; x += 44)
        {
            GridCanvas.Children.Add(new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Point(x, 0), EndPoint = new Point(x, 560),
                Stroke = _gridBrush, StrokeThickness = 1,
            });
        }
        for (var y = 44; y < 560; y += 44)
        {
            GridCanvas.Children.Add(new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Point(0, y), EndPoint = new Point(880, y),
                Stroke = _gridBrush, StrokeThickness = 1,
            });
        }
    }

    private void BuildSegments()
    {
        for (var i = 0; i < 24; i++)
        {
            var seg = new Border
            {
                Width = 27, Height = 16, CornerRadius = new CornerRadius(2),
                Background = _segmentOff,
            };
            _segments.Add(seg);
            SegmentsPanel.Children.Add(seg);
        }
    }

    private void TitleBar_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Don't drag when pressing the window buttons.
        var src = e.Source as Visual;
        while (src is not null)
        {
            if (src is Button) return;
            src = src.GetVisualParent();
        }
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            BeginMoveDrag(e);
    }

    private void SetProgress(double fraction)
    {
        _lastFraction = fraction;
        var lit = (int)Math.Round(fraction * _segments.Count);
        for (var i = 0; i < _segments.Count; i++)
        {
            _segments[i].Background = i < lit ? _segmentOn : _segmentOff;
            _segments[i].BoxShadow = i < lit ? _segmentGlow : default;
        }
        PercentText.Text = $"PROGRESS {fraction * 100:0}%";
    }

    private void AddLog(string line, bool error = false)
    {
        var tb = new TextBlock
        {
            FontFamily = new FontFamily("Consolas, Courier New, monospace"),
            FontSize = 12.5,
            Foreground = error ? ErrorBrush : _logTextBrush,
        };
        if (error)
        {
            tb.Text = line;
        }
        else
        {
            tb.Inlines!.Add(new Run("✓ ") { Foreground = _checkBrush });
            tb.Inlines.Add(new Run(line));
        }
        LogPanel.Children.Add(tb);
        LogScroll.ScrollToEnd();
    }

    // Switches the whole window from the normal HUD palette (cyan +
    // emerald) to the error palette: every cyan element becomes red
    // and every green element becomes amber, so a failure is visible
    // at a glance instead of only in the log text. Called the moment an
    // error is shown; until then the normal palette stays untouched.
    // Internal so the switch can be exercised headlessly.
    internal void ApplyErrorTheme()
    {
        if (_errorTheme) return;
        _errorTheme = true;

        var accent = new SolidColorBrush(Color.Parse("#F87171"));      // was cyan #22D3EE
        var accentLight = new SolidColorBrush(Color.Parse("#FCA5A5")); // was light cyan #67E8F9
        var amber = new SolidColorBrush(Color.Parse("#FBBF24"));       // was emerald #34D399

        // Window chrome and background grid.
        BracketTL.BorderBrush = accent;
        BracketTR.BorderBrush = accent;
        BracketBL.BorderBrush = accent;
        BracketBR.BorderBrush = accent;
        TitleRule.BorderBrush = new SolidColorBrush(Color.FromArgb(0x2E, 248, 113, 113));
        TitleText.Foreground = accentLight;
        MinButton.Foreground = accentLight;
        CloseButton.Foreground = accentLight;
        _gridBrush.Color = Color.FromArgb(13, 248, 113, 113);

        // Welcome page accents (behind the progress page right now,
        // recolored so nothing cyan survives the switch).
        Page1Divider.BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 248, 113, 113));
        WelcomeRingOuter.Stroke = accent;
        WelcomeRingDash.Stroke = accent;
        VersionText.Foreground = accentLight;
        LocLabel.Foreground = accentLight;
        PathBorder.Background = new SolidColorBrush(Color.FromArgb(0x12, 248, 113, 113));
        PathBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x4D, 248, 113, 113));
        InstallButton.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#EF4444"), 0),
                new GradientStop(Color.Parse("#B91C1C"), 1),
            },
        };

        // Progress page: segments, percent label, log frame.
        _segmentOn = accent;
        _segmentOff = new SolidColorBrush(Color.FromArgb(36, 248, 113, 113));
        _segmentGlow = BoxShadows.Parse("0 0 9 0 #80F87171");
        SetProgress(_lastFraction); // repaint lit segments in red
        PercentText.Foreground = accentLight;
        LogBorder.BorderBrush = new SolidColorBrush(Color.FromArgb(0x33, 248, 113, 113));

        // Log lines already on screen: green checks become amber and
        // the pale-cyan body text becomes soft red. Lines added later
        // pick the new colors up through _checkBrush / _logTextBrush.
        _checkBrush = amber;
        _logTextBrush = new SolidColorBrush(Color.Parse("#FECACA"));
        foreach (var child in LogPanel.Children)
        {
            if (child is not TextBlock tb) continue;
            if (tb.Foreground is SolidColorBrush body && body.Color == LogTextColor)
                tb.Foreground = _logTextBrush;
            if (tb.Inlines is null) continue;
            foreach (var inline in tb.Inlines)
            {
                if (inline is Run run && run.Foreground is SolidColorBrush runBrush
                    && runBrush.Color == CheckColor)
                    run.Foreground = amber;
            }
        }

        // Status line: the dot was the green element, the text cyan.
        StatusDot.Foreground = amber;
        StatusText.Foreground = accentLight;
    }

    private async void InstallButton_Click(object? sender, RoutedEventArgs e)
    {
        InstallButton.IsEnabled = false;
        Page1.IsVisible = false;
        Page2.IsVisible = true;
        StatusText.Text = Strings.InstallingStatus;

        var progress = new Progress<(double Fraction, string? Log)>(async update =>
        {
            SetProgress(update.Fraction);
            if (update.Log is not null) AddLog(update.Log);
            await Task.Delay(200); // let each step be readable
        });

        try
        {
            await Installer.InstallAsync(
                AutoStartCheck.IsChecked == true,
                StartMenuCheck.IsChecked == true,
                progress);
            await Dispatcher.UIThread.InvokeAsync(() => { });
            Page2.IsVisible = false;
            Page3.IsVisible = true;
            StatusText.Text = Strings.CompleteStatus;
        }
        catch (Exception ex)
        {
            ApplyErrorTheme();
            AddLog($"{Strings.Failed}: {ex.Message}", error: true);
            StatusText.Text = "ERROR";
        }
    }

    private void DoneButton_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (LaunchCheck.IsChecked == true && File.Exists(Paths.AppExe))
            {
                Process.Start(new ProcessStartInfo(Paths.AppExe) { UseShellExecute = true });
            }
        }
        catch { /* launching is best-effort */ }
        Close();
    }

    private async void UninstallButton_Click(object? sender, RoutedEventArgs e)
    {
        UninstallButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        StatusText.Text = Strings.UninstallingStatus;
        try
        {
            var done = new TaskCompletionSource();
            var progress = new Progress<string?>(_ => done.TrySetResult());
            await Installer.UninstallAsync(progress);
            await done.Task;
            await Task.Delay(400);
            Close(); // the detached cmd removes the install folder incl. uninstall.exe
        }
        catch (Exception)
        {
            // Same error palette as the install side; let the user
            // close the window instead of crashing.
            ApplyErrorTheme();
            StatusText.Text = "ERROR";
            CancelButton.IsEnabled = true;
        }
    }
}
