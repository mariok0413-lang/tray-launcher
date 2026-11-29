using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace TrayAccordion;

public partial class UpdateWindow : Window
{
    private UpdateInfo? _info;
    private bool _busy;

    public UpdateWindow()
    {
        InitializeComponent();
        Title = Strings.UpdateTitle;
        Headline.Text = Strings.Checking;
        LaterButton.Content = Strings.Later;
        UpdateButton.Content = Strings.DownloadAndUpdate;
        LaterButton.Click += (_, _) => Close();
        UpdateButton.Click += OnUpdateClick;
    }

    // Manual check: the window is shown first in the "checking" state.
    public static void ShowManualCheck()
    {
        var window = new UpdateWindow();
        window.Show();
        _ = window.RunCheckAsync();
    }

    // Startup check: only surfaces the window when an update exists.
    public static async Task CheckOnStartupAsync()
    {
        try
        {
            var info = await Updater.CheckAsync();
            if (info is null) return;
            Dispatcher.UIThread.Post(() =>
            {
                var window = new UpdateWindow();
                window.SetUpdate(info);
                window.Show();
            });
        }
        catch { /* offline etc.: stay silent on the automatic check */ }
    }

    private async Task RunCheckAsync()
    {
        try
        {
            var info = await Updater.CheckAsync();
            if (info is null)
            {
                Headline.Text = Strings.UpToDate;
                VersionLine.Text = Strings.CurrentVersion(Updater.CurrentVersion.ToString(3));
                NotesText.Text = "";
            }
            else
            {
                SetUpdate(info);
            }
        }
        catch
        {
            Headline.Text = Strings.CheckFailed;
            VersionLine.Text = Strings.CheckFailedHint;
        }
    }

    private void SetUpdate(UpdateInfo info)
    {
        _info = info;
        Headline.Text = Strings.UpdateAvailable;
        VersionLine.Text = Strings.UpdateAvailableLine(info.Version.ToString(3), Updater.CurrentVersion.ToString(3));
        NotesText.Text = info.Notes;
        UpdateButton.IsVisible = true;
    }

    private async void OnUpdateClick(object? sender, RoutedEventArgs e)
    {
        if (_info is null || _busy) return;
        if (!Updater.CheckInstallLocationWritable())
        {
            StatusLine.Text = Strings.UpdateBlockedLocation;
            NotesText.Text = Strings.UpdateBlockedLocationDetail;
            return;
        }
        _busy = true;
        UpdateButton.IsEnabled = false;
        LaterButton.IsEnabled = false;
        Progress.IsVisible = true;
        StatusLine.Text = Strings.Downloading;
        try
        {
            var progress = new Progress<int>(p => Progress.Value = p);
            var path = await Updater.DownloadAsync(_info, progress);
            StatusLine.Text = Strings.Applying;
            Updater.InstallAndRestart(path);
            Close();
        }
        catch (Exception ex)
        {
            StatusLine.Text = Strings.UpdateFailed(ex.Message);
            UpdateButton.IsEnabled = true;
            LaterButton.IsEnabled = true;
            _busy = false;
        }
    }
}
