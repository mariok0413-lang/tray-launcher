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
                Headline.Text = "お使いのバージョンは最新です";
                VersionLine.Text = $"現在のバージョン: v{Updater.CurrentVersion.ToString(3)}";
                NotesText.Text = "";
            }
            else
            {
                SetUpdate(info);
            }
        }
        catch
        {
            Headline.Text = "確認できませんでした";
            VersionLine.Text = "ネットワーク接続を確認して、もう一度お試しください。";
        }
    }

    private void SetUpdate(UpdateInfo info)
    {
        _info = info;
        Headline.Text = "新しいバージョンがあります";
        VersionLine.Text = $"v{info.Version.ToString(3)} が利用できます（現在 v{Updater.CurrentVersion.ToString(3)}）";
        NotesText.Text = info.Notes;
        UpdateButton.IsVisible = true;
    }

    private async void OnUpdateClick(object? sender, RoutedEventArgs e)
    {
        if (_info is null || _busy) return;
        _busy = true;
        UpdateButton.IsEnabled = false;
        LaterButton.IsEnabled = false;
        Progress.IsVisible = true;
        StatusLine.Text = "ダウンロードしています…";
        try
        {
            var progress = new Progress<int>(p => Progress.Value = p);
            var path = await Updater.DownloadAsync(_info, progress);
            StatusLine.Text = "更新を適用しています…";
            Updater.InstallAndRestart(path);
            Close();
        }
        catch (Exception ex)
        {
            StatusLine.Text = $"更新に失敗しました: {ex.Message}";
            UpdateButton.IsEnabled = true;
            LaterButton.IsEnabled = true;
            _busy = false;
        }
    }
}
