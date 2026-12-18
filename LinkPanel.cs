using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace TrayAccordion;

/// The リンク panel (stage 1 of the StowBoard port): a bookmark
/// list where every row always shows its name and URL (plus a tag
/// chip when a tag is set), a click selects the row and expands an
/// inline editor under it, and a double-click opens the link in
/// the default browser and closes the panel — the Mac version's
/// rules (PanelView.linkRow / linkEditor) carried over. No folders
/// in this panel (user's call) and no drag operations.
///
/// Built in code like the folder columns, and colored from the
/// same palette values as MainWindow; RefreshPalette is called by
/// MainWindow whenever the OS theme variant changes.
public sealed class LinkPanel : UserControl
{
    private readonly LinkStore _store;
    private readonly Border _root;
    private readonly TextBlock _titleText;
    private readonly Button _addButton;
    private readonly StackPanel _rows = new() { Spacing = 6, Margin = new Thickness(8) };

    private Guid? _selectedId;
    // Set only by the "+" button: the fresh row's name field takes
    // focus as soon as the row appears. Any manual row press ends
    // the mode, like the Mac version's freshLinkId.
    private Guid? _freshId;
    private TextBox? _pendingFocusBox;

    // Double-click detection for row headers (Avalonia has no
    // ClickCount on pointer events): two presses on the same row
    // within this window count as a double-click.
    private Guid? _lastPressId;
    private DateTime _lastPressUtc = DateTime.MinValue;
    private static readonly TimeSpan DoublePressWindow = TimeSpan.FromMilliseconds(450);

    private IBrush _panelBrush = new SolidColorBrush(Color.Parse("#FFFFFF"));
    private IBrush _columnBrush = new SolidColorBrush(Color.Parse("#FAFAF7"));
    private IBrush _selectedBrush = new SolidColorBrush(Color.Parse("#DCE9F7"));
    private IBrush _textBrush = new SolidColorBrush(Color.Parse("#26261F"));
    private IBrush _subTextBrush = new SolidColorBrush(Color.Parse("#8A8A82"));
    private IBrush _borderBrush = new SolidColorBrush(Color.Parse("#D8D8CE"));
    private IBrush _chipBrush = new SolidColorBrush(Colors.Black) { Opacity = 0.10 };

    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));

    /// Raised when a link was opened, so the host can hide the
    /// panel (the Mac version closes on open).
    public event Action? RequestHide;

    public LinkPanel(LinkStore store)
    {
        _store = store;

        _titleText = new TextBlock
        {
            Text = Strings.Links,
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _addButton = new Button
        {
            Content = "+",
            FontSize = 14,
            Padding = new Thickness(8, 1),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
        };
        ToolTip.SetTip(_addButton, Strings.AddLink);
        _addButton.Click += (_, _) => AddLink();

        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(10, 8, 6, 4),
        };
        Grid.SetColumn(_titleText, 0);
        Grid.SetColumn(_addButton, 1);
        header.Children.Add(_titleText);
        header.Children.Add(_addButton);

        var scroller = new ScrollViewer
        {
            Content = _rows,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(scroller);

        _root = new Border { Child = dock };
        Content = _root;
        RefreshPalette(false);
    }

    public void RefreshPalette(bool dark)
    {
        if (dark)
        {
            _panelBrush = B("#232323");
            _columnBrush = B("#2A2A2A");
            _selectedBrush = B("#2F4D6E");
            _textBrush = B("#F0F0EA");
            _subTextBrush = B("#9B9B93");
            _borderBrush = B("#45453F");
            _chipBrush = new SolidColorBrush(Colors.White) { Opacity = 0.14 };
        }
        else
        {
            _panelBrush = B("#FFFFFF");
            _columnBrush = B("#FAFAF7");
            _selectedBrush = B("#DCE9F7");
            _textBrush = B("#26261F");
            _subTextBrush = B("#8A8A82");
            _borderBrush = B("#D8D8CE");
            _chipBrush = new SolidColorBrush(Colors.Black) { Opacity = 0.10 };
        }
        _root.Background = _columnBrush;
        _titleText.Foreground = _subTextBrush;
        _addButton.Foreground = _textBrush;
        BuildRows();
    }

    // ---------- rows ----------

    private void BuildRows()
    {
        _rows.Children.Clear();
        _pendingFocusBox = null;
        if (_store.Items.Count == 0)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = Strings.NoLinks,
                FontSize = 11.5,
                Foreground = _subTextBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 10, 2, 0),
            });
        }
        foreach (var item in _store.Items)
            _rows.Children.Add(BuildRow(item));

        if (_pendingFocusBox is not null)
        {
            var box = _pendingFocusBox;
            _pendingFocusBox = null;
            _freshId = null;
            Dispatcher.UIThread.Post(() =>
            {
                box.Focus();
                box.SelectAll();
            }, DispatcherPriority.Render);
        }
    }

    private Control BuildRow(LinkItem item)
    {
        var selected = _selectedId == item.Id;

        var nameLabel = new TextBlock
        {
            Text = DisplayName(item),
            FontSize = 12.5,
            Foreground = _textBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var urlLabel = new TextBlock
        {
            Text = DisplayUrl(item),
            FontSize = 10.5,
            Foreground = _subTextBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var labels = new StackPanel { Spacing = 1, Margin = new Thickness(7, 0, 4, 0) };
        labels.Children.Add(nameLabel);
        labels.Children.Add(urlLabel);

        // The tag chip exists even while the tag is empty (hidden),
        // so typing in the editor can reveal it in place.
        var chipText = new TextBlock { Text = item.Tag, FontSize = 10, Foreground = _textBrush };
        var chip = new Border
        {
            Child = chipText,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 2),
            Background = _chipBrush,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = item.Tag.Length > 0,
        };

        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var icon = MakeLinkIcon();
        Grid.SetColumn(icon, 0);
        Grid.SetColumn(labels, 1);
        Grid.SetColumn(chip, 2);
        headerGrid.Children.Add(icon);
        headerGrid.Children.Add(labels);
        headerGrid.Children.Add(chip);

        var header = new Border
        {
            Child = headerGrid,
            Padding = new Thickness(8, 7),
            Background = Brushes.Transparent,
        };
        header.PointerPressed += (_, e) => OnRowPressed(item, e);

        var stack = new StackPanel();
        stack.Children.Add(header);
        if (selected)
            stack.Children.Add(BuildEditor(item, nameLabel, urlLabel, chip, chipText));

        return new Border
        {
            Child = stack,
            CornerRadius = new CornerRadius(8),
            Background = selected ? _selectedBrush : _panelBrush,
            BorderBrush = _borderBrush,
            BorderThickness = new Thickness(1),
        };
    }

    private Control BuildEditor(LinkItem item, TextBlock nameLabel, TextBlock urlLabel,
        Border chip, TextBlock chipText)
    {
        var nameBox = new TextBox { Text = item.Name, Watermark = Strings.LinkName, FontSize = 12 };
        var urlBox = new TextBox { Text = item.Url, Watermark = Strings.LinkUrl, FontSize = 12 };
        var tagBox = new TextBox { Text = item.Tag, Watermark = Strings.LinkTag, FontSize = 12 };

        // Every keystroke writes through to the store, the same
        // save-on-edit policy as the Mac version; the row header
        // and chip are updated in place so the editor keeps focus.
        nameBox.TextChanged += (_, _) =>
        {
            item.Name = nameBox.Text ?? "";
            _store.Save();
            nameLabel.Text = DisplayName(item);
        };
        urlBox.TextChanged += (_, _) =>
        {
            item.Url = urlBox.Text ?? "";
            _store.Save();
            urlLabel.Text = DisplayUrl(item);
        };
        tagBox.TextChanged += (_, _) =>
        {
            item.Tag = tagBox.Text ?? "";
            _store.Save();
            chipText.Text = item.Tag;
            chip.IsVisible = item.Tag.Length > 0;
        };

        FieldChain.Attach(nameBox, urlBox, tagBox);
        if (_freshId == item.Id) _pendingFocusBox = nameBox;

        var openButton = new Button
        {
            Content = Strings.OpenInBrowser,
            Padding = new Thickness(8, 3),
            FontSize = 11.5,
        };
        openButton.Click += (_, _) =>
        {
            OpenInBrowser(item.Url);
            RequestHide?.Invoke();
        };
        var deleteButton = new Button
        {
            Content = Strings.Delete,
            Padding = new Thickness(8, 3),
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.Parse("#C42B1C")),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
        };
        deleteButton.Click += (_, _) =>
        {
            _store.Items.Remove(item);
            _store.Save();
            if (_selectedId == item.Id) _selectedId = null;
            if (_freshId == item.Id) _freshId = null;
            BuildRows();
        };
        var buttons = new DockPanel();
        buttons.Children.Add(openButton);
        DockPanel.SetDock(deleteButton, Dock.Right);
        buttons.Children.Add(deleteButton);

        var editor = new StackPanel { Spacing = 6, Margin = new Thickness(8, 0, 8, 8) };
        editor.Children.Add(nameBox);
        editor.Children.Add(urlBox);
        editor.Children.Add(tagBox);
        editor.Children.Add(buttons);
        return editor;
    }

    // ---------- actions ----------

    private void AddLink()
    {
        var item = new LinkItem { Id = Guid.NewGuid(), Name = "", Url = "", Tag = "" };
        _store.Items.Insert(0, item);
        _store.Save();
        _selectedId = item.Id;
        _freshId = item.Id;
        BuildRows();
    }

    private void OnRowPressed(LinkItem item, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var now = DateTime.UtcNow;
        if (_lastPressId == item.Id && now - _lastPressUtc < DoublePressWindow)
        {
            _lastPressId = null;
            _lastPressUtc = DateTime.MinValue;
            OpenInBrowser(item.Url);
            RequestHide?.Invoke();
            return;
        }
        _lastPressId = item.Id;
        _lastPressUtc = now;
        _freshId = null;
        _selectedId = _selectedId == item.Id ? null : item.Id;
        BuildRows();
    }

    /// Opens a link in the default browser, the Mac version's
    /// rules: trim whitespace, prepend https:// when the string
    /// has no scheme, and ignore anything that still does not
    /// parse as an absolute URL.
    internal static void OpenInBrowser(string rawUrl)
    {
        var raw = rawUrl.Trim();
        if (raw.Length == 0) return;
        var candidate = raw.Contains("://") ? raw : "https://" + raw;
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri)) return;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    private static string DisplayName(LinkItem item) =>
        item.Name.Length > 0 ? item.Name : Strings.NoName;

    private static string DisplayUrl(LinkItem item) =>
        item.Url.Length > 0 ? item.Url : Strings.NoUrl;

    // Chain-link glyph (Feather "link" paths), stroked like the
    // Mac version's SF Symbol sits next to the name.
    private Control MakeLinkIcon()
    {
        var grid = new Grid
        {
            Width = 14,
            Height = 14,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var p1 = new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse("M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71"),
            Stroke = _subTextBrush,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            Stretch = Stretch.Uniform,
            Width = 14,
            Height = 14,
        };
        var p2 = new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse("M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71"),
            Stroke = _subTextBrush,
            StrokeThickness = 2,
            StrokeLineCap = PenLineCap.Round,
            Stretch = Stretch.Uniform,
            Width = 14,
            Height = 14,
        };
        grid.Children.Add(p1);
        grid.Children.Add(p2);
        return grid;
    }
}
