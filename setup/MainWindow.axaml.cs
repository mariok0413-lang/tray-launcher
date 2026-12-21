using System.Diagnostics;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace TrayLauncherSetup;

public partial class MainWindow : Window
{
    // Clean light palette. Motion follows modern macOS / iOS UI:
    // long, soft ease-out curves (quintic) so everything drifts in
    // and settles instead of snapping — pages fade and float up,
    // the progress bar glides, log lines rise in, and the
    // completion check springs with a gentle overshoot and settle.
    // The only color event is an install error: ApplyErrorTheme()
    // turns the progress bar, the heading and the status line red
    // so a failure is visible at a glance.
    private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.Parse("#FF3B30"));
    private static readonly IBrush CheckBrush = new SolidColorBrush(Color.Parse("#34C759"));
    private static readonly IBrush LogTextBrush = new SolidColorBrush(Color.Parse("#1D1D1F"));
    private bool _errorTheme;

    public MainWindow(bool uninstallMode)
    {
        InitializeComponent();
        TitleText.Text = Strings.SetupTitle;
        LoadIcon();

        CloseButton.Click += (_, _) => Close();
        MinButton.Click += (_, _) => WindowState = WindowState.Minimized;
        TitleBar.PointerPressed += TitleBar_PointerPressed;
        Opened += (_, _) => FadeSlideIn(uninstallMode ? PageUninstall : Page1);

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
            VersionText.Text = $"{Strings.VersionLabel} {Paths.DisplayVersion}";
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

    // Fade in while floating up, on a long soft quintic ease-out —
    // the drift-and-settle feel of current macOS / iOS UI. Used for
    // page switches and for each log line (smaller offset, shorter
    // time).
    private static void FadeSlideIn(Control control, double offset = 16, int durationMs = 460)
    {
        control.RenderTransform = new TranslateTransform(0, offset);
        var anim = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(durationMs),
            Easing = new QuinticEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0),
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, 0.0),
                        new Setter(TranslateTransform.YProperty, offset),
                    },
                },
                new KeyFrame
                {
                    Cue = new Cue(1),
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, 1.0),
                        new Setter(TranslateTransform.YProperty, 0.0),
                    },
                },
            },
        };
        _ = anim.RunAsync(control);
    }

    // The completion check mark: springs in like a modern iOS
    // confirmation — grows from small, overshoots a little past
    // full size, dips slightly under, then settles at exactly 1.0.
    private static void PopIn(Control control)
    {
        control.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);
        control.RenderTransform = new ScaleTransform(0.4, 0.4);
        var anim = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(620),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0),
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, 0.0),
                        new Setter(ScaleTransform.ScaleXProperty, 0.4),
                        new Setter(ScaleTransform.ScaleYProperty, 0.4),
                    },
                },
                new KeyFrame
                {
                    Cue = new Cue(0.5),
                    
                    Setters =
                    {
                        new Setter(Visual.OpacityProperty, 1.0),
                        new Setter(ScaleTransform.ScaleXProperty, 1.06),
                        new Setter(ScaleTransform.ScaleYProperty, 1.06),
                    },
                },
                new KeyFrame
                {
                    Cue = new Cue(0.75),

                    Setters =
                    {
                        new Setter(ScaleTransform.ScaleXProperty, 0.98),
                        new Setter(ScaleTransform.ScaleYProperty, 0.98),
                    },
                },
                new KeyFrame
                {
                    Cue = new Cue(1),

                    Setters =
                    {
                        new Setter(ScaleTransform.ScaleXProperty, 1.0),
                        new Setter(ScaleTransform.ScaleYProperty, 1.0),
                    },
                },
            },
        };
        _ = anim.RunAsync(control);
    }

    private void SetProgress(double fraction)
    {
        var target = fraction * 100;
        PercentText.Text = $"{target:0}%";
        // Glide to the new value instead of jumping, on the same
        // long soft curve as the page transitions.
        var anim = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(520),
            Easing = new QuinticEaseOut(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0),
                    Setters = { new Setter(RangeBase.ValueProperty, InstallProgress.Value) },
                },
                new KeyFrame
                {
                    Cue = new Cue(1),
                    Setters = { new Setter(RangeBase.ValueProperty, target) },
                },
            },
        };
        _ = anim.RunAsync(InstallProgress);
    }

    private void AddLog(string line, bool error = false)
    {
        var tb = new TextBlock
        {
            FontSize = 12.5,
            Foreground = error ? ErrorBrush : LogTextBrush,
        };
        if (error)
        {
            tb.Text = line;
        }
        else
        {
            tb.Inlines!.Add(new Run("✓ ") { Foreground = CheckBrush });
            tb.Inlines.Add(new Run(line));
        }
        LogPanel.Children.Add(tb);
        LogScroll.ScrollToEnd();
        FadeSlideIn(tb, offset: 7, durationMs: 340);
    }

    // On an install error the progress page turns red: the bar, the
    // percent label, the heading and the status line. Called the
    // moment an error is shown; until then the normal palette stays.
    internal void ApplyErrorTheme()
    {
        if (_errorTheme) return;
        _errorTheme = true;

        InstallProgress.Foreground = ErrorBrush;
        PercentText.Foreground = ErrorBrush;
        InstallingText.Foreground = ErrorBrush;
        StatusText.Foreground = ErrorBrush;
    }

    private async void InstallButton_Click(object? sender, RoutedEventArgs e)
    {
        InstallButton.IsEnabled = false;
        Page1.IsVisible = false;
        Page2.IsVisible = true;
        FadeSlideIn(Page2);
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
            PopIn(CheckCircle);
            StatusText.Text = Strings.CompleteStatus;
        }
        catch (Exception ex)
        {
            ApplyErrorTheme();
            AddLog($"{Strings.Failed}: {ex.Message}", error: true);
            StatusText.Text = Strings.ErrorStatus;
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
            // Same red error indication as the install side; let the
            // user close the window instead of crashing.
            ApplyErrorTheme();
            StatusText.Text = Strings.ErrorStatus;
            CancelButton.IsEnabled = true;
        }
    }
}
