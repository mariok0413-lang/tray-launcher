using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace TrayAccordion;

/// The レビュー panel: stars (required), the kind of comment and the
/// comment itself (both optional). Wording and order match the Mac
/// version (ReviewPanel.swift). Built in code and colored like the
/// link and memo panels.
public sealed class ReviewPanel : UserControl
{
    private readonly Settings _settings;
    private readonly Border _root;
    private readonly TextBlock _titleText;
    private readonly List<Button> _stars = new();
    private readonly List<Button> _kinds = new();
    private readonly TextBox _comment;
    private readonly TextBlock _hint, _count, _privacy, _required, _warning;
    private readonly Button _send;
    private readonly Border _thanks;
    private readonly ScrollViewer _scroller;
    private readonly List<TextBlock> _labels = new();

    private int _starCount;
    private string _kind = "";
    private bool _sending, _unrated, _failed, _dark;

    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));

    private IBrush TextColor => B(_dark ? "#F0F0EA" : "#26261F");
    private IBrush SubTextColor => B(_dark ? "#ABABA3" : "#6B6B64");
    private IBrush WarningColor => B(_dark ? "#FF9E6B" : "#B3380D");
    private IBrush SelectedColor => B(_dark ? "#2F4D6E" : "#DCE9F7");

    /// Raised after a review was accepted.
    public event Action? Sent;

    public ReviewPanel(Settings settings)
    {
        _settings = settings;
        _titleText = new TextBlock
        {
            Text = Strings.Review,
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(10, 10, 10, 4),
        };

        var thanksText = new TextBlock { Text = Strings.ReviewThanks, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        _labels.Add(thanksText);
        _thanks = new Border
        {
            Child = thanksText,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10),
            IsVisible = false,
        };

        var stars = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-6, 0, 0, 0) };
        for (var i = 1; i <= 5; i++)
        {
            var n = i;
            var star = new Button
            {
                Content = new TextBlock { FontSize = 24, FontFamily = new FontFamily("Segoe UI Symbol") },
                Padding = new Thickness(6, 0),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
            };
            AutomationProperties.SetName(star, Strings.StarName(n));
            star.Click += (_, _) => { _starCount = n; _unrated = false; Paint(); };
            _stars.Add(star);
            stars.Children.Add(star);
        }

        var kinds = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        for (var i = 0; i < Review.Kinds.Length; i++)
        {
            var kind = Review.Kinds[i];
            var button = new Button
            {
                Content = Strings.ReviewKinds[i],
                FontSize = 11.5,
                Padding = new Thickness(12, 4),
                CornerRadius = new CornerRadius(13),
            };
            button.Click += (_, _) => { _kind = _kind == kind ? "" : kind; Paint(); };
            _kinds.Add(button);
            kinds.Children.Add(button);
        }

        _comment = new TextBox
        {
            Height = 90,
            FontSize = 12,
            AcceptsReturn = true,
            NewLine = "\n",
            TextWrapping = TextWrapping.Wrap,
            CornerRadius = new CornerRadius(8),
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetName(_comment, Strings.ReviewComment);
        _comment.TextChanged += (_, _) => Paint();

        _hint = new TextBlock { Text = Strings.ReviewHint, FontSize = 11, TextWrapping = TextWrapping.Wrap };
        _count = new TextBlock { FontSize = 11 };
        var under = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        Grid.SetColumn(_count, 1);
        under.Children.Add(_hint);
        under.Children.Add(_count);
        _privacy = new TextBlock { Text = Strings.ReviewPrivacy, FontSize = 11, TextWrapping = TextWrapping.Wrap };

        _required = new TextBlock { Text = Strings.Required, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        _warning = new TextBlock
        {
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
        };
        _send = new Button { Content = Strings.Send, FontSize = 12, Padding = new Thickness(16, 5), CornerRadius = new CornerRadius(6) };
        _send.Classes.Add("accent");
        _send.Click += async (_, _) => await SendAsync();

        var body = new StackPanel { Spacing = 12, Margin = new Thickness(12, 4, 12, 12) };
        body.Children.Add(_thanks);
        body.Children.Add(Field(Strings.Rating, _required, stars));
        body.Children.Add(Field(Strings.ReviewKind, null, kinds));
        body.Children.Add(Field(Strings.ReviewComment, null, _comment, under, _privacy));
        // The warning sits beside the button, so it is on screen
        // whenever the button is.
        var action = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(_warning, 1);
        action.Children.Add(_send);
        action.Children.Add(_warning);
        body.Children.Add(action);

        var dock = new DockPanel();
        DockPanel.SetDock(_titleText, Dock.Top);
        dock.Children.Add(_titleText);
        _scroller = new ScrollViewer
        {
            Content = body,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        dock.Children.Add(_scroller);
        _root = new Border { Child = dock };
        Content = _root;
        RefreshPalette(false);
    }

    private Control Field(string title, Control? note, params Control[] content)
    {
        var label = new TextBlock { Text = title, FontSize = 12.5, FontWeight = FontWeight.SemiBold };
        _labels.Add(label);
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        head.Children.Add(label);
        if (note is not null) head.Children.Add(note);
        var stack = new StackPanel { Spacing = 5 };
        stack.Children.Add(head);
        foreach (var c in content) stack.Children.Add(c);
        return stack;
    }

    public void RefreshPalette(bool dark)
    {
        _dark = dark;
        _root.Background = B(dark ? "#2A2A2A" : "#FAFAF7");
        _titleText.Foreground = SubTextColor;
        foreach (var label in _labels) label.Foreground = TextColor;
        _thanks.Background = SelectedColor;
        _required.Foreground = _warning.Foreground = WarningColor;
        _hint.Foreground = _privacy.Foreground = SubTextColor;
        Paint();
    }

    /// The thank-you and the warnings end when the panel is left.
    public void ClearMessage()
    {
        _unrated = _failed = false;
        _thanks.IsVisible = false;
        Paint();
    }

    private void Paint()
    {
        var tooLong = Review.IsTooLong(_comment.Text);
        for (var i = 0; i < _stars.Count; i++)
        {
            var glyph = (TextBlock)_stars[i].Content!;
            glyph.Text = i < _starCount ? "★" : "☆";
            glyph.Foreground = i < _starCount ? B("#F08A00") : SubTextColor;
        }
        for (var i = 0; i < _kinds.Count; i++)
        {
            _kinds[i].Background = _kind == Review.Kinds[i]
                ? SelectedColor
                : new SolidColorBrush(_dark ? Colors.White : Colors.Black) { Opacity = 0.08 };
            _kinds[i].Foreground = TextColor;
        }
        _hint.Opacity = string.IsNullOrEmpty(_comment.Text) ? 1 : 0;
        _count.Text = Strings.ReviewCount(Review.Normalize(_comment.Text).Length, Review.MaxLength);
        _count.Foreground = tooLong ? WarningColor : SubTextColor;
        _send.IsEnabled = !tooLong && !_sending;
        _warning.Text = tooLong ? "⚠ " + Strings.ReviewTooLong(Review.MaxLength)
            : _unrated ? "⚠ " + Strings.ReviewUnrated
            : _failed ? "⚠ " + Strings.ReviewFailed
            : "";
        _warning.IsVisible = _warning.Text.Length > 0;
    }

    private async Task SendAsync()
    {
        if (_sending) return;
        _failed = false;
        _unrated = _starCount == 0;
        if (_unrated) { Paint(); return; }
        _sending = true;
        Paint();
        var months = _settings.FirstUse is { } first ? Review.MonthsBetween(first, DateTime.Now) : 0;
        var ok = await new Review(_starCount, _kind, _comment.Text ?? "", months).SendAsync();
        _sending = false;
        _failed = !ok;
        if (ok)
        {
            (_starCount, _kind, _comment.Text) = (0, "", "");
            _thanks.IsVisible = true;
            _scroller.Offset = default; // the thank-you is at the top
            Sent?.Invoke();
        }
        Paint();
    }
}
