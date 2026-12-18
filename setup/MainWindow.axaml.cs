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
    private static readonly IBrush SegmentOff = new SolidColorBrush(Color.FromArgb(36, 34, 211, 238));
    private static readonly IBrush SegmentOn = new SolidColorBrush(Color.Parse("#22D3EE"));
    private static readonly BoxShadows SegmentGlow = BoxShadows.Parse("0 0 9 0 #8022D3EE");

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
        var brush = new SolidColorBrush(Color.FromArgb(13, 34, 211, 238));
        for (var x = 44; x < 880; x += 44)
        {
            GridCanvas.Children.Add(new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Point(x, 0), EndPoint = new Point(x, 560),
                Stroke = brush, StrokeThickness = 1,
            });
        }
        for (var y = 44; y < 560; y += 44)
        {
            GridCanvas.Children.Add(new Avalonia.Controls.Shapes.Line
            {
                StartPoint = new Point(0, y), EndPoint = new Point(880, y),
                Stroke = brush, StrokeThickness = 1,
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
                Background = SegmentOff,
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
        var lit = (int)Math.Round(fraction * _segments.Count);
        for (var i = 0; i < _segments.Count; i++)
        {
            _segments[i].Background = i < lit ? SegmentOn : SegmentOff;
            _segments[i].BoxShadow = i < lit ? SegmentGlow : default;
        }
        PercentText.Text = $"PROGRESS {fraction * 100:0}%";
    }

    private void AddLog(string line, bool error = false)
    {
        var tb = new TextBlock
        {
            FontFamily = new FontFamily("Consolas, Courier New, monospace"),
            FontSize = 12.5,
            Foreground = new SolidColorBrush(Color.Parse(error ? "#F87171" : "#9FD8EF")),
        };
        if (error)
        {
            tb.Text = line;
        }
        else
        {
            tb.Inlines!.Add(new Run("✓ ") { Foreground = new SolidColorBrush(Color.Parse("#34D399")) });
            tb.Inlines.Add(new Run(line));
        }
        LogPanel.Children.Add(tb);
        LogScroll.ScrollToEnd();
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
        var done = new TaskCompletionSource();
        var progress = new Progress<string?>(_ => done.TrySetResult());
        await Installer.UninstallAsync(progress);
        await done.Task;
        await Task.Delay(400);
        Close(); // the detached cmd removes the install folder incl. uninstall.exe
    }
}
