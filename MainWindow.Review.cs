using Avalonia.Controls;

namespace TrayAccordion;

/// The review panel's place in the window, and the one-time notice.
public partial class MainWindow
{
    private void InitReviewNotice()
    {
        ReviewNoticeOpenButton.Content = Strings.Review;
        ReviewNoticeCloseButton.Content = Strings.Close;
        ReviewNoticeOpenButton.Click += (_, _) => ShowReviewPanel();
        ReviewNoticeCloseButton.Click += (_, _) => FinishReviewNotice(Strings.ReviewNoticeClosed);
        // Hiding the window ends the thank-you and the "one time
        // only" line.
        PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty || IsVisible) return;
            _reviewPanel.ClearMessage();
            ReviewNoticeCard.IsVisible = false;
        };
        // The first-use day is decided once and kept.
        if (_settings.FirstUse is null)
        {
            _settings.FirstUse = DateTime.Today;
            _settings.Save();
        }
    }

    // Checked every time the panel opens.
    private void CheckReviewNotice()
    {
        if (_settings.ReviewNoticeDone || _settings.FirstUse is not { } first
            || !Review.IsNoticeDue(first, DateTime.Now)) return;
        ReviewNoticeTitle.Text = Strings.ReviewNoticeTitle;
        ReviewNoticeBody.Text = Strings.ReviewNoticeBody;
        ReviewNoticeTitle.IsVisible = ReviewNoticeButtons.IsVisible = true;
        ReviewNoticeCard.IsVisible = true;
    }

    /// Never shows the notice again; `line` replaces it when given.
    private void FinishReviewNotice(string? line)
    {
        if (!ReviewNoticeCard.IsVisible) return;
        _settings.ReviewNoticeDone = true;
        _settings.Save();
        ReviewNoticeTitle.IsVisible = ReviewNoticeButtons.IsVisible = false;
        ReviewNoticeBody.Text = line;
        ReviewNoticeCard.IsVisible = line is not null;
    }

    private void ShowReviewPanel()
    {
        _animTimer?.Stop();
        _showsReview = true;
        Scroller.IsVisible = _linkPanel.IsVisible = _memoPanel.IsVisible = false;
        AddFolderButton.IsVisible = ViewModeButton.IsVisible = false;
        _reviewPanel.IsVisible = true;
        if (_settings.ReviewNoticeDone) ReviewNoticeCard.IsVisible = false;
        UpdateSwitcherButtons();
        Height = PanelWindowHeight;
        Width = 318;
        RepositionToRightEdge();
    }

    private void LeaveReviewPanel()
    {
        if (_settings.ReviewNoticeDone) ReviewNoticeCard.IsVisible = false;
        if (!_showsReview) return;
        _showsReview = false;
        _reviewPanel.IsVisible = false;
        _reviewPanel.ClearMessage();
    }
}
