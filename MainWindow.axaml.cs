using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace TrayAccordion;

public partial class MainWindow : Window
{
    private readonly Settings _settings;
    private bool _pickerOpen;
    private bool _menuOpen;
    // A modal interaction owned by a ported panel (the memo
    // panel's folder-delete confirmation or a chip context menu)
    // is open; the auto-hide must not fire while it is up.
    private bool _dialogOpen;

    // Panel hosting (StowBoard port, PORTING-DESIGN §4.0): the
    // window switches its content between the folder columns and
    // the ported panels. Stage 1 adds the link panel, stage 2 the
    // memo panel; the switcher is the provisional footer button
    // row until stage 5.
    private readonly LinkStore _linkStore;
    private readonly LinkPanel _linkPanel;
    private readonly MemoStore _memoStore;
    private readonly MemoPanel _memoPanel;
    private readonly ReviewPanel _reviewPanel;
    // The review panel is a one-off visit: it is never stored as
    // ActivePanel, so the next launch opens the panel used before it.
    private bool _showsReview;
    private bool FolderShown => _settings.ActivePanel == "folder" && !_showsReview;
    // 430 (the folder view's long-standing height) + the switcher
    // strip, so the content area keeps its previous size.
    private const double PanelWindowHeight = 466;

    // Set by App.ToggleWindow so the delayed auto-hide on Deactivated
    // does not fight with tray-icon toggling.
    public DateTime LastToggleUtc { get; set; } = DateTime.MinValue;

    // True while an interaction that must not lose the window is in
    // flight: a context menu, the folder picker, or a modal dialog
    // (the memo-folder delete confirmation, the rename dialog).
    // App.ToggleWindow checks this before hiding.
    public bool IsInteractionBusy => _pickerOpen || _menuOpen || _dialogOpen;

    // Panel pinning (v0.6.34): while pinned, the panel stays open
    // when the user clicks elsewhere, and opening an item does not
    // hide it either. Explicit closes still work: the tray icon
    // toggle, Escape, and unpinning. Session-only state; the panel
    // starts unpinned on every launch.
    private bool _pinned;

    // When the panel was last shown via ShowNearTray. The auto-hide on
    // Deactivated ignores the moments right after showing: on macOS the
    // app is a menu-bar agent (LSUIElement), so showing the panel does
    // not make the app active and a stray Deactivated could otherwise
    // hide the panel again almost immediately.
    private DateTime _lastShownUtc = DateTime.MinValue;

    // Column-view state (Finder-style): _path[0] is the selected root
    // folder; each following element is the folder opened from the
    // previous column. Column 0 lists the roots; column k (k >= 1)
    // shows the contents of _path[k - 1].
    private readonly List<string> _path = new();
    private ScrollViewer? _hscroll;

    // Tree view mode (trial, v0.6.25): instead of columns, one
    // list shows the whole hierarchy under the selected root,
    // expanded and indented, so every level is visible at once.
    // The enumeration is cached per root and invalidated whenever
    // the folder contents change (watcher, paste, rename, delete).
    private sealed record TreeRow(string Path, bool IsDir, int Depth);
    private List<TreeRow> _treeRows = new();
    private string? _treeRoot;
    private bool _treeTruncated;
    private string? _treeSelected;
    private int _treeLoadSerial;
    private StackPanel? _treeRowsPanel;
    private DispatcherTimer? _hoverTimer;
    private Action? _hoverAction;
    private int _focus;
    private readonly List<double> _colWidths = new();
    private DispatcherTimer? _animTimer;
    private List<(int idx, Border border, double from, double to)> _animCols = new();
    private double _animWinFrom, _animWinTo;
    private DateTime _animStart;

    // Palette follows the OS appearance (light / dark). Fields are
    // refreshed by ApplyPalette() whenever the theme variant changes.
    private IBrush PanelBrush = new SolidColorBrush(Color.Parse("#FFFFFF"));
    private IBrush ColumnBrush = new SolidColorBrush(Color.Parse("#FAFAF7"));
    private IBrush SelectedBrush = new SolidColorBrush(Color.Parse("#DCE9F7"));
    private IBrush OpenTileBrush = new SolidColorBrush(Color.Parse("#B9D6F2"));
    private IBrush TextBrush = new SolidColorBrush(Color.Parse("#26261F"));
    private IBrush SubTextBrush = new SolidColorBrush(Color.Parse("#8A8A82"));
    private IBrush BorderBrush = new SolidColorBrush(Color.Parse("#D8D8CE"));

    private bool IsDark => ActualThemeVariant == ThemeVariant.Dark;

    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));

    private void ApplyPalette()
    {
        if (IsDark)
        {
            PanelBrush = B("#232323");
            ColumnBrush = B("#2A2A2A");
            SelectedBrush = B("#2F4D6E");
            OpenTileBrush = B("#3A6390");
            TextBrush = B("#F0F0EA");
            SubTextBrush = B("#9B9B93");
            BorderBrush = B("#45453F");
            OuterBorder.Background = B("#1E1E1E");
            OuterBorder.BorderBrush = B("#454545");
            FooterBorder.BorderBrush = B("#3A3A36");
            SwitcherBorder.BorderBrush = B("#3A3A36");
        }
        else
        {
            PanelBrush = B("#FFFFFF");
            ColumnBrush = B("#FAFAF7");
            SelectedBrush = B("#DCE9F7");
            OpenTileBrush = B("#B9D6F2");
            TextBrush = B("#26261F");
            SubTextBrush = B("#8A8A82");
            BorderBrush = B("#D8D8CE");
            OuterBorder.Background = B("#F7F7F5");
            OuterBorder.BorderBrush = B("#D8D8D2");
            FooterBorder.BorderBrush = B("#E2E2DC");
            SwitcherBorder.BorderBrush = B("#E2E2DC");
        }
        FooterLabel.Foreground = SubTextBrush;
        ReviewNoticeCard.Background = SelectedBrush;
        ReviewNoticeTitle.Foreground = TextBrush;
        ReviewNoticeBody.Foreground = TextBrush;
    }

    public MainWindow() : this(null) { }

    public MainWindow(App? app)
    {
        _settings = app?.Settings ?? Settings.Load();
        InitializeComponent();
        Title = Strings.AppName;
        AddFolderButton.Content = Strings.AddFolder;
        UpdateCheckButton.Content = Strings.CheckForUpdates;
        QuitButton.Content = Strings.Quit;
        // The footer carries the version too (v0.6.14): until now
        // the only place to check the running version was the
        // update window, which made it hard to tell whether an
        // update had actually landed.
        FooterLabel.Text = $"{Strings.AppName} v{Updater.CurrentVersion.ToString(3)}";

        _linkStore = LinkStore.Load();
        _linkPanel = new LinkPanel(_linkStore);
        _linkPanel.RequestHide += HideAfterOpen;
        _linkPanel.IsVisible = false;
        ContentPanel.Children.Add(_linkPanel);
        _memoStore = MemoStore.Load();
        _memoPanel = new MemoPanel(_memoStore, _settings);
        _memoPanel.InteractionLockChanged += locked =>
        {
            _dialogOpen = locked;
            if (!locked) FlushFsDirty();
        };
        _memoPanel.IsVisible = false;
        ContentPanel.Children.Add(_memoPanel);
        _reviewPanel = new ReviewPanel(_settings) { IsVisible = false };
        _reviewPanel.Sent += () => FinishReviewNotice(null);
        ContentPanel.Children.Add(_reviewPanel);
        InitReviewNotice();
        FolderPanelButton.Content = Strings.Folders;
        LinkPanelButton.Content = Strings.Links;
        MemoPanelButton.Content = Strings.Memos;
        FolderPanelButton.Click += (_, _) => ShowPanel("folder");
        LinkPanelButton.Click += (_, _) => ShowPanel("link");
        MemoPanelButton.Click += (_, _) => ShowPanel("memo");
        ToolTip.SetTip(ReviewPanelButton, Strings.Review);
        Avalonia.Automation.AutomationProperties.SetName(ReviewPanelButton, Strings.Review);
        ReviewPanelButton.Click += (_, _) => ShowReviewPanel();
        ViewModeButton.Click += (_, _) =>
        {
            _settings.FolderViewMode = _settings.FolderViewMode == "tree" ? "columns" : "tree";
            _settings.Save();
            while (_path.Count > 1) _path.RemoveAt(_path.Count - 1);
            _focus = _path.Count > 0 ? 1 : 0;
            _treeRoot = null;
            _treeSelected = null;
            UpdateSwitcherButtons();
            BuildColumns();
        };

        ApplyPalette();
        _linkPanel.RefreshPalette(IsDark);
        _memoPanel.RefreshPalette(IsDark);
        _reviewPanel.RefreshPalette(IsDark);
        BuildColumns();
        UpdateSwitcherButtons();
        if (_settings.ActivePanel is "link" or "memo") ShowPanel(_settings.ActivePanel);
        if (Application.Current is not null)
        {
            Application.Current.ActualThemeVariantChanged += (_, _) =>
            {
                ApplyPalette();
                _linkPanel.RefreshPalette(IsDark);
                _memoPanel.RefreshPalette(IsDark);
                _reviewPanel.RefreshPalette(IsDark);
                if (FolderShown) BuildColumns();
                UpdateSwitcherButtons();
            };
        }
        AddFolderButton.Click += OnAddFolderClick;
        UpdateCheckButton.Click += (_, _) => UpdateWindow.ShowManualCheck();
        PinButton.Click += (_, _) =>
        {
            _pinned = !_pinned;
            UpdatePinButton();
        };
        UpdatePinButton();
        QuitButton.IsVisible = OperatingSystem.IsMacOS();
        QuitButton.Click += (_, _) =>
        {
            if (Application.Current is App app) app.Quit();
        };
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
        Deactivated += (_, _) =>
        {
            if (_pickerOpen || _menuOpen || _dialogOpen || _pinned || !IsVisible) return;
            // Delay the auto-hide slightly: a tray-icon click deactivates
            // the window before the click event toggles it, and hiding
            // immediately would make the toggle reopen the panel at once.
            var t = DateTime.UtcNow;
            DispatcherTimer.RunOnce(() =>
            {
                if (IsVisible && !IsActive && LastToggleUtc <= t && !_pickerOpen && !_menuOpen && !_dialogOpen && !_pinned
                    && DateTime.UtcNow - _lastShownUtc > TimeSpan.FromMilliseconds(800))
                    Hide();
            }, TimeSpan.FromMilliseconds(250));
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Hide();
        };
    }

    // ---------- window placement ----------

    // Hide after opening an item, unless the panel is pinned open.
    private void HideAfterOpen()
    {
        if (!_pinned) Hide();
    }

    private void UpdatePinButton()
    {
        PinButton.Content = _pinned ? Strings.Pinned : Strings.Pin;
        PinButton.Background = _pinned ? SelectedBrush : Brushes.Transparent;
        PinButton.Foreground = TextBrush;
    }

    public void ShowNearTray()
    {
        _lastShownUtc = DateTime.UtcNow;
        CheckReviewNotice();
        Show();
        Activate();
        RepositionToRightEdge();
    }

    private void RepositionToRightEdge()
    {
        Dispatcher.UIThread.Post(() =>
        {
            var screen = Screens.Primary;
            if (screen is null) return;
            var area = screen.WorkingArea;
            var scaling = screen.Scaling;
            var w = (int)(Bounds.Width * scaling);
            var h = (int)(Bounds.Height * scaling);
            // Windows: bottom-right above the taskbar. macOS: top-right below the menu bar.
            var y = OperatingSystem.IsMacOS()
                ? area.Y + 8
                : area.Y + area.Height - h - 12;
            Position = new PixelPoint(area.X + area.Width - w - 12, y);
        }, DispatcherPriority.Render);
    }

    private void AnimateWidths(List<(int idx, Border border, double from, double to)> cols, double winFrom, double winTo)
    {
        _animTimer?.Stop();
        _animCols = cols;
        _animWinFrom = winFrom;
        _animWinTo = winTo;
        _animStart = DateTime.UtcNow;
        if (_animTimer is null)
        {
            _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _animTimer.Tick += AnimTick;
        }
        _animTimer.Start();
    }

    private void AnimTick(object? sender, EventArgs e)
    {
        var t = (DateTime.UtcNow - _animStart).TotalMilliseconds / 320.0;
        if (t >= 1) t = 1;
        var eased = 1 - Math.Pow(1 - t, 5);
        foreach (var (idx, border, from, to) in _animCols)
        {
            border.Width = from + (to - from) * eased;
            if (idx < _colWidths.Count) _colWidths[idx] = border.Width;
        }
        Width = _animWinFrom + (_animWinTo - _animWinFrom) * eased;
        PositionAtRightEdge(Width);
        if (t >= 1) _animTimer?.Stop();
    }

    private void PositionAtRightEdge(double widthDip)
    {
        var screen = Screens.Primary;
        if (screen is null) return;
        var area = screen.WorkingArea;
        var scaling = screen.Scaling;
        var w = (int)(widthDip * scaling);
        var h = (int)(Height * scaling);
        var y = OperatingSystem.IsMacOS()
            ? area.Y + 8
            : area.Y + area.Height - h - 12;
        Position = new PixelPoint(area.X + area.Width - w - 12, y);
    }

    // ---------- panels ----------

    // Switches the visible panel and remembers the choice in
    // settings.json (ActivePanel, the Mac version's raw values).
    // The folder view keeps its variable-width column layout; the
    // ported panels are a fixed 300px wide like the Mac version.
    private void ShowPanel(string panel)
    {
        if (panel != "link" && panel != "memo") panel = "folder";
        LeaveReviewPanel();
        _settings.ActivePanel = panel;
        _settings.Save();
        var folder = panel == "folder";
        Scroller.IsVisible = folder;
        _linkPanel.IsVisible = panel == "link";
        _memoPanel.IsVisible = panel == "memo";
        AddFolderButton.IsVisible = folder;
        ViewModeButton.IsVisible = folder;
        UpdateSwitcherButtons();
        if (folder)
        {
            BuildColumns();
        }
        else
        {
            Height = PanelWindowHeight;
            Width = 318;
            RepositionToRightEdge();
        }
    }

    private void UpdateSwitcherButtons()
    {
        var active = _showsReview ? "review" : _settings.ActivePanel;
        FolderPanelButton.Background = active == "folder" ? SelectedBrush : Brushes.Transparent;
        LinkPanelButton.Background = active == "link" ? SelectedBrush : Brushes.Transparent;
        MemoPanelButton.Background = active == "memo" ? SelectedBrush : Brushes.Transparent;
        ReviewPanelButton.Background = active == "review" ? SelectedBrush : Brushes.Transparent;
        ReviewPanelIcon.Stroke = TextBrush;
        FolderPanelButton.Foreground = TextBrush;
        LinkPanelButton.Foreground = TextBrush;
        MemoPanelButton.Foreground = TextBrush;
        ViewModeButton.Foreground = TextBrush;
        ViewModeButton.Background = Brushes.Transparent;
        ViewModeButton.Content = _settings.FolderViewMode == "tree"
            ? Strings.ColumnView : Strings.TreeView;
    }

    // ---------- columns ----------

    private void BuildColumns()
    {
        if (_settings.FolderViewMode == "tree") { BuildTreeView(); return; }
        var numCols = 1 + _path.Count;
        _focus = Math.Clamp(_focus, 0, numCols - 1);
        var winStart = Math.Min(_focus, Math.Max(0, numCols - 2));
        bool IsWide(int c) => c == winStart || c == winStart + 1;
        var firstBuild = _colWidths.Count == 0;

        RootPanel.Children.Clear();

        var columns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
        var animCols = new List<(int idx, Border border, double from, double to)>();
        // Mirrored layout: deepest column on the left, roots on the right
        // (the panel hugs the right edge of the screen).
        for (var c = numCols - 1; c >= 0; c--)
        {
            Control col = c == 0
                ? MakeRootColumn(IsWide(0))
                : MakeContentColumn(c, _path[c - 1], c < _path.Count ? _path[c] : null, IsWide(c));
            if (col is Border border)
            {
                var target = IsWide(c) ? 210.0 : 54.0;
                var from = firstBuild || c >= _colWidths.Count ? target : _colWidths[c];
                border.Width = from;
                animCols.Add((c, border, from, target));
                if (!IsWide(c))
                {
                    var idx = c;
                    border.PointerEntered += (_, _) => ArmHover(() =>
                    {
                        if (_focus != idx) { _focus = idx; BuildColumns(); }
                    });
                    border.PointerExited += (_, _) => DisarmHover();
                }
            }
            columns.Children.Add(col);
        }
        while (_colWidths.Count < numCols) _colWidths.Add(54);
        if (_colWidths.Count > numCols) _colWidths.RemoveRange(numCols, _colWidths.Count - numCols);
        for (var c = 0; c < numCols; c++) _colWidths[c] = IsWide(c) ? 210.0 : 54.0;

        _hscroll = new ScrollViewer
        {
            Content = columns,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Height = 384,
        };
        RootPanel.Children.Add(_hscroll);

        var wideCount = Math.Min(2, numCols);
        var winTarget = Math.Max(Strings.IsJapanese ? 300 : 330, Math.Min(28 + (numCols - wideCount) * 58 + wideCount * 214, 1180));
        Height = PanelWindowHeight;
        if (firstBuild)
        {
            Width = winTarget;
            RepositionToRightEdge();
        }
        else
        {
            AnimateWidths(animCols, Width, winTarget);
        }
        Dispatcher.UIThread.Post(() =>
        {
            if (_hscroll is not null) _hscroll.Offset = new Vector(double.MaxValue, 0);
        }, DispatcherPriority.Background);
        RefreshWatchers();
    }

    // ---------- tree view (trial) ----------

    // The tree view shows the root list on the left and one wide
    // list on the right: everything under the selected root,
    // folders and files at every level, indented by depth and
    // joined by guide lines. (v0.6.31 shipped with the sides the
    // other way round; the owner tried it and asked to swap them
    // in v0.6.32.) There is no expanding
    // or collapsing; the panel size stays fixed and the list
    // scrolls. Enumeration runs off the UI thread with caps so a
    // whole drive cannot freeze or flood the panel.
    private void BuildTreeView()
    {
        _colWidths.Clear();
        RootPanel.Children.Clear();

        var columns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };

        var rowsPanel = new StackPanel { Spacing = 0 };
        _treeRowsPanel = rowsPanel;
        var root = _path.Count > 0 ? _path[0] : null;
        if (root is null)
        {
            rowsPanel.Children.Add(new TextBlock
            {
                Text = Strings.TreeHint,
                FontSize = 11.5,
                Foreground = SubTextBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8, 6),
            });
        }
        else if (!string.Equals(_treeRoot, root, StringComparison.OrdinalIgnoreCase))
        {
            rowsPanel.Children.Add(new TextBlock
            {
                Text = Strings.Loading,
                FontSize = 11.5,
                Foreground = SubTextBrush,
                Margin = new Thickness(8, 6),
            });
            _ = LoadTreeAsync(root, rowsPanel);
        }
        else
        {
            FillTreeRows(rowsPanel);
        }

        var vscroll = new ScrollViewer
        {
            Content = rowsPanel,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Height = 380,
        };
        columns.Children.Add(MakeRootColumn(true));
        columns.Children.Add(new Border
        {
            Child = vscroll,
            Width = 330,
            Background = ColumnBrush,
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(1, 0, 0, 0),
        });

        _hscroll = new ScrollViewer
        {
            Content = columns,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Height = 384,
        };
        RootPanel.Children.Add(_hscroll);

        Height = PanelWindowHeight;
        Width = 575;
        RepositionToRightEdge();
        RefreshWatchers();
    }

    private async Task LoadTreeAsync(string root, StackPanel rowsPanel)
    {
        var serial = ++_treeLoadSerial;
        var (rows, truncated) = await Task.Run(() => EnumerateTree(root));
        // Discard the result if a newer load started, the mode
        // changed, or another root was selected meanwhile.
        if (serial != _treeLoadSerial) return;
        if (_settings.FolderViewMode != "tree") return;
        if (_path.Count == 0 || !string.Equals(_path[0], root, StringComparison.OrdinalIgnoreCase)) return;
        _treeRoot = root;
        _treeRows = rows;
        _treeTruncated = truncated;
        _treeSelected = null;
        rowsPanel.Children.Clear();
        FillTreeRows(rowsPanel);
    }

    private static (List<TreeRow> Rows, bool Truncated) EnumerateTree(string root)
    {
        var rows = new List<TreeRow>();
        var truncated = false;
        const int maxRows = 1000;
        const int maxDepth = 8;

        void Walk(string dir, int depth)
        {
            if (rows.Count >= maxRows) { truncated = true; return; }
            List<string> dirs = new(), files = new();
            try
            {
                dirs = Directory.GetDirectories(dir)
                    .Where(p => !IsHidden(p)).OrderBy(p => p).ToList();
                files = Directory.GetFiles(dir)
                    .Where(p => !IsHidden(p)).OrderBy(p => p).ToList();
            }
            catch { return; }
            foreach (var d in dirs)
            {
                if (rows.Count >= maxRows) { truncated = true; return; }
                rows.Add(new TreeRow(d, true, depth));
                // Never descend into junctions / symlinks: they can
                // point back to an ancestor and loop forever.
                var reparse = false;
                try { reparse = File.GetAttributes(d).HasFlag(FileAttributes.ReparsePoint); }
                catch { /* treat as a leaf */ }
                if (!reparse && depth < maxDepth) Walk(d, depth + 1);
            }
            foreach (var f in files)
            {
                if (rows.Count >= maxRows) { truncated = true; return; }
                rows.Add(new TreeRow(f, false, depth));
            }
        }

        Walk(root, 0);
        return (rows, truncated);
    }

    private void FillTreeRows(StackPanel rowsPanel)
    {
        if (_treeRows.Count == 0)
        {
            rowsPanel.Children.Add(new TextBlock
            {
                Text = Strings.EmptyFolder,
                FontSize = 11.5,
                Foreground = SubTextBrush,
                Margin = new Thickness(8, 6),
            });
            return;
        }
        // Guide lines (added at the user's request): a vertical
        // line runs through each parent folder's icon centre, and
        // every child row gets an elbow tick into that line, so the
        // hierarchy reads as one connected tree. A level's line
        // stops after the parent's last child. CX(d) is the x of
        // the line belonging to a depth-d folder's children, i.e.
        // through that folder's icon centre.
        const double rowH = 26;
        double CX(int d) => 16 + d * 14.0;
        bool LevelContinues(int from, int depth)
        {
            for (var j = from + 1; j < _treeRows.Count; j++)
            {
                if (_treeRows[j].Depth < depth) return false;
                if (_treeRows[j].Depth == depth) return true;
            }
            return false;
        }

        for (var i = 0; i < _treeRows.Count; i++)
        {
            var row = _treeRows[i];
            var path = row.Path;
            var isDir = row.IsDir;
            var name = isDir ? DisplayName(path) : Path.GetFileName(path);
            var icon = isDir ? MakeFolderIcon(16) : MakeFileIcon(path, 16);
            var selected = _treeSelected is not null &&
                string.Equals(_treeSelected, path, StringComparison.OrdinalIgnoreCase);
            Control ctrl;
            if (isDir)
            {
                // No chevron in tree mode (nothing descends): the
                // row is made with isFolder: false and told apart
                // by its icon. A click selects; a double-click
                // opens the folder's location.
                ctrl = MakeRow(icon, name, false, selected, () =>
                {
                    _treeSelected = path;
                    if (_treeRowsPanel is not null)
                    {
                        _treeRowsPanel.Children.Clear();
                        FillTreeRows(_treeRowsPanel);
                    }
                }, MakeItemMenu(path, true));
                ctrl.DoubleTapped += (_, _) => { OpenPath(path); HideAfterOpen(); };
            }
            else
            {
                ctrl = MakeRow(icon, name, false, selected, () =>
                {
                    OpenPath(path);
                    HideAfterOpen();
                }, MakeItemMenu(path, false));
            }
            if (ctrl is Button btn)
            {
                btn.Margin = new Thickness(2 + row.Depth * 14, 0, 2, 0);
                btn.Height = rowH;
            }

            var canvas = new Canvas { IsHitTestVisible = false };
            void VLine(double x, double y1, double y2) => canvas.Children.Add(
                new Avalonia.Controls.Shapes.Line
                {
                    StartPoint = new Point(x, y1),
                    EndPoint = new Point(x, y2),
                    Stroke = SubTextBrush,
                    StrokeThickness = 1,
                    Opacity = 0.5,
                });
            void HLine(double x1, double x2, double y) => canvas.Children.Add(
                new Avalonia.Controls.Shapes.Line
                {
                    StartPoint = new Point(x1, y),
                    EndPoint = new Point(x2, y),
                    Stroke = SubTextBrush,
                    StrokeThickness = 1,
                    Opacity = 0.5,
                });
            // Ancestor lines passing through this row: the line
            // of a depth-a folder runs through a deeper row only
            // while that row's depth-(a+1) ancestor still has a
            // sibling below. (The parent's own line is the elbow
            // below, not part of this loop.)
            for (var a = 0; a < row.Depth - 1; a++)
                if (LevelContinues(i, a + 1)) VLine(CX(a), 0, rowH);
            if (row.Depth > 0)
            {
                // Elbow into the parent's line: full height when a
                // sibling follows below, otherwise down to the
                // middle only, then a tick to the icon.
                VLine(CX(row.Depth - 1), 0,
                    LevelContinues(i, row.Depth) ? rowH : rowH / 2);
                HLine(CX(row.Depth - 1), 8 + row.Depth * 14.0, rowH / 2);
            }
            // A folder with visible children starts its own line
            // at its icon and drops it to the row's bottom edge;
            // the children's rows continue it from there.
            var hasChildren = isDir && i + 1 < _treeRows.Count &&
                _treeRows[i + 1].Depth == row.Depth + 1;
            if (hasChildren) VLine(CX(row.Depth), rowH / 2, rowH);

            var wrap = new Grid { Height = rowH };
            wrap.Children.Add(canvas);
            wrap.Children.Add(ctrl);
            rowsPanel.Children.Add(wrap);
        }
        if (_treeTruncated)
        {
            rowsPanel.Children.Add(new TextBlock
            {
                Text = Strings.TreeTruncated(1000),
                FontSize = 11,
                Foreground = SubTextBrush,
                Margin = new Thickness(8, 6),
            });
        }
    }

    // ---------- folder watching ----------

    private readonly List<FileSystemWatcher> _watchers = new();
    private DispatcherTimer? _watchTimer;
    private bool _fsDirty;

    // Watch the folders whose contents are on screen, so changes
    // made outside the app (for example a cut file pasted into
    // Explorer) show up in the panel right away instead of lingering
    // until the next manual refresh (reported as "lag" by a user).
    private void RefreshWatchers()
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
        foreach (var dir in _path.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                var watcher = new FileSystemWatcher(dir)
                {
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                    IncludeSubdirectories = false,
                };
                watcher.Created += OnFsChanged;
                watcher.Deleted += OnFsChanged;
                watcher.Renamed += OnFsChanged;
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch { /* ignore */ }
        }
    }

    // OnFsChanged defers rebuilds while a menu or dialog is open
    // (it sets _fsDirty instead of rebuilding under the user's
    // hands). When the interaction ends, apply the deferred
    // rebuild so changes made in Explorer meanwhile show up
    // without waiting for yet another change.
    private void FlushFsDirty()
    {
        if (!_fsDirty || _menuOpen || _dialogOpen || _pickerOpen) return;
        _fsDirty = false;
        if (IsVisible && FolderShown)
        {
            _treeRoot = null;
            BuildColumns();
        }
    }

    private void OnFsChanged(object sender, FileSystemEventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_menuOpen || _dialogOpen || _pickerOpen || !IsVisible)
            {
                _fsDirty = true;
                return;
            }
            if (_watchTimer is null)
            {
                _watchTimer = new DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(400)
                };
                _watchTimer.Tick += (_, _) =>
                {
                    _watchTimer.Stop();
                    if (_menuOpen || _dialogOpen || _pickerOpen)
                    {
                        _fsDirty = true;
                        return;
                    }
                    _fsDirty = false;
                    if (IsVisible && FolderShown)
                    {
                        _treeRoot = null;
                        BuildColumns();
                    }
                };
            }
            _watchTimer.Stop();
            _watchTimer.Start();
        });
    }

    // Drives are shown in the root list from the start, like
    // Desktop and Documents (a user asked for this: not something
    // to add by hand, but always there). They are computed live and
    // never saved into the user's root list; a drive the user added
    // by hand is not shown twice.
    private List<string> AutoDrives()
    {
        var result = new List<string>();
        if (!OperatingSystem.IsWindows()) return result;
        try
        {
            foreach (var drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady) continue;
                var root = drive.Name;
                var alreadyListed = _settings.Roots.Any(r =>
                    string.Equals(r.TrimEnd('\\', '/'), root.TrimEnd('\\', '/'),
                        StringComparison.OrdinalIgnoreCase));
                if (!alreadyListed) result.Add(root);
            }
        }
        catch { /* ignore */ }
        return result;
    }

    private ContextMenu MakeAutoDriveMenu(string root)
    {
        var openItem = new MenuItem { Header = OpenLocationLabel() };
        openItem.Click += (_, _) => OpenPath(root);
        var menu = new ContextMenu { Items = { openItem } };
        menu.Opened += (_, _) => _menuOpen = true;
        menu.Closed += (_, _) => { _menuOpen = false; FlushFsDirty(); };
        return menu;
    }

    private Control MakeRootColumn(bool focused)
    {
        if (!focused)
        {
            // Shrunken: icon-only strip. Names appear on hover.
            var icons = new WrapPanel { Orientation = Orientation.Horizontal, Width = 50 };
            foreach (var root in _settings.Roots)
            {
                if (!Directory.Exists(root)) continue;
                var r = root;
                var isOpen = _path.Count > 0 &&
                    string.Equals(_path[0], r, StringComparison.OrdinalIgnoreCase);
                icons.Children.Add(MakeIconTile(MakeFolderIcon(30), DisplayName(r), () =>
                {
                    _path.Clear();
                    if (!isOpen) { _path.Add(r); _focus = 1; }
                    else _focus = 0;
                    BuildColumns();
                }, MakeRootMenu(r), isOpen));
            }
            foreach (var drive in AutoDrives())
            {
                var r = drive;
                var isOpen = _path.Count > 0 &&
                    string.Equals(_path[0], r, StringComparison.OrdinalIgnoreCase);
                icons.Children.Add(MakeIconTile(MakeFolderIcon(30), DriveLabel(r), () =>
                {
                    _path.Clear();
                    if (!isOpen) { _path.Add(r); _focus = 1; }
                    else _focus = 0;
                    BuildColumns();
                }, MakeAutoDriveMenu(r), isOpen));
            }
            return WrapColumn(icons, 54);
        }

        var rows = new StackPanel { Spacing = 1 };
        foreach (var root in _settings.Roots)
        {
            if (!Directory.Exists(root)) continue;
            var r = root;
            var isSelected = _path.Count > 0 &&
                string.Equals(_path[0], r, StringComparison.OrdinalIgnoreCase);
            rows.Children.Add(MakeRow(MakeFolderIcon(16), DisplayName(r), true, isSelected, () =>
            {
                if (isSelected) { _path.Clear(); _focus = 0; }
                else { _path.Clear(); _path.Add(r); _focus = 1; }
                BuildColumns();
            }, MakeRootMenu(r)));
        }
        foreach (var drive in AutoDrives())
        {
            var r = drive;
            var isSelected = _path.Count > 0 &&
                string.Equals(_path[0], r, StringComparison.OrdinalIgnoreCase);
            rows.Children.Add(MakeRow(MakeFolderIcon(16), DriveLabel(r), true, isSelected, () =>
            {
                if (isSelected) { _path.Clear(); _focus = 0; }
                else { _path.Clear(); _path.Add(r); _focus = 1; }
                BuildColumns();
            }, MakeAutoDriveMenu(r)));
        }
        if (rows.Children.Count == 0)
        {
            rows.Children.Add(new TextBlock
            {
                Text = Strings.NoFolders,
                FontSize = 11.5,
                Foreground = SubTextBrush,
                Margin = new Thickness(8, 6),
            });
        }
        return WrapColumn(rows, 210);
    }

    private Control MakeContentColumn(int level, string folderPath, string? selectedChild, bool focused)
    {
        List<string> dirs = new(), files = new();
        try
        {
            dirs = Directory.GetDirectories(folderPath)
                .Where(p => !IsHidden(p)).OrderBy(p => p).ToList();
            files = Directory.GetFiles(folderPath)
                .Where(p => !IsHidden(p)).OrderBy(p => p).ToList();
        }
        catch { /* unreadable folder: show empty */ }

        void OpenOnly(string dir)
        {
            while (_path.Count > level) _path.RemoveAt(_path.Count - 1);
            _path.Add(dir);
            _focus = level + 1;
            BuildColumns();
        }

        void Descend(string dir)
        {
            var isOpen = selectedChild is not null &&
                string.Equals(selectedChild, dir, StringComparison.OrdinalIgnoreCase);
            if (isOpen)
            {
                while (_path.Count > level) _path.RemoveAt(_path.Count - 1);
                _focus = level;
                BuildColumns();
            }
            else OpenOnly(dir);
        }

        if (!focused)
        {
            // Shrunken: icon-only strip. Names appear on hover.
            var icons = new WrapPanel { Orientation = Orientation.Horizontal, Width = 50 };
            foreach (var d in dirs.Take(300))
            {
                var dir = d;
                var isOpen = selectedChild is not null &&
                    string.Equals(selectedChild, dir, StringComparison.OrdinalIgnoreCase);
                icons.Children.Add(MakeIconTile(MakeFolderIcon(30), DisplayName(dir), () => Descend(dir), MakeItemMenu(dir, true), isOpen));
            }
            foreach (var f in files.Take(300))
            {
                var file = f;
                icons.Children.Add(MakeIconTile(MakeFileIcon(file, 30), Path.GetFileName(file), () =>
                {
                    OpenPath(file);
                    HideAfterOpen();
                }, MakeItemMenu(file, false)));
            }
            if (dirs.Count == 0 && files.Count == 0)
            {
                icons.Children.Add(new TextBlock
                {
                    Text = Strings.Empty,
                    FontSize = 11,
                    Foreground = SubTextBrush,
                    Margin = new Thickness(6, 8),
                });
            }
            return WrapColumn(icons, 54);
        }

        var rows = new StackPanel { Spacing = 1 };
        foreach (var d in dirs.Take(300))
        {
            var dir = d;
            var isSelected = selectedChild is not null &&
                string.Equals(dir, selectedChild, StringComparison.OrdinalIgnoreCase);
            rows.Children.Add(MakeRow(MakeFolderIcon(16), DisplayName(dir), true, isSelected,
                () => Descend(dir), MakeItemMenu(dir, true)));
        }
        foreach (var f in files.Take(300))
        {
            var file = f;
            rows.Children.Add(MakeRow(MakeFileIcon(file, 16), Path.GetFileName(file), false, false, () =>
            {
                OpenPath(file);
                HideAfterOpen();
            }, MakeItemMenu(file, false)));
        }
        if (dirs.Count == 0 && files.Count == 0)
        {
            rows.Children.Add(new TextBlock
            {
                Text = Strings.EmptyFolder,
                FontSize = 11.5,
                Foreground = SubTextBrush,
                Margin = new Thickness(8, 6),
            });
        }
        return WrapColumn(rows, 210);
    }

    private Control WrapColumn(Control content, double width)
    {
        var vscroll = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            Height = 380,
        };
        return new Border
        {
            Child = vscroll,
            Width = width,
            Background = ColumnBrush,
            BorderBrush = BorderBrush,
            BorderThickness = new Thickness(0, 0, 1, 0),
        };
    }

    private void ArmHover(Action action)
    {
        _hoverAction = action;
        if (_hoverTimer is null)
        {
            _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _hoverTimer.Tick += (_, _) =>
            {
                _hoverTimer?.Stop();
                _hoverAction?.Invoke();
            };
        }
        _hoverTimer.Stop();
        _hoverTimer.Start();
    }

    private void DisarmHover()
    {
        _hoverTimer?.Stop();
        _hoverAction = null;
    }

    private Control MakeIconTile(Control icon, string name, Action onClick, ContextMenu? menu, bool selected = false)
    {
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var btn = new Button
        {
            Content = icon,
            Width = 48,
            Height = 46,
            Padding = new Thickness(4),
            Background = selected
                ? OpenTileBrush
                : Brushes.Transparent,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(btn, name);
        btn.Click += (_, _) => onClick();
        if (menu is not null) btn.ContextMenu = menu;
        return btn;
    }

    private Control MakeRow(Control icon, string name, bool isFolder, bool isSelected,
        Action onClick, ContextMenu? menu)
    {
        var title = new TextBlock
        {
            Text = name,
            FontSize = 12,
            Foreground = TextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(icon, 0);
        Grid.SetColumn(title, 1);
        title.Margin = new Thickness(6, 0, 4, 0);
        grid.Children.Add(icon);
        grid.Children.Add(title);
        if (isFolder)
        {
            var chevron = new TextBlock
            {
                Text = "›",
                FontSize = 13,
                Foreground = SubTextBrush,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(chevron, 2);
            grid.Children.Add(chevron);
        }
        var btn = new Button
        {
            Content = grid,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Background = isSelected ? SelectedBrush : Brushes.Transparent,
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(6, 3),
            BorderThickness = new Thickness(0),
            Margin = new Thickness(2, 0),
        };
        ToolTip.SetTip(btn, name);
        btn.Click += (_, _) => onClick();
        if (menu is not null) btn.ContextMenu = menu;
        return btn;
    }

    private static string OpenLocationLabel() => Strings.OpenLocation;

    private ContextMenu MakeItemMenu(string path, bool isFolder)
    {
        // Explorer-style item menu (a user asked for the standard
        // actions): open / open with / run as administrator, cut /
        // copy / paste, rename, delete (to the recycle bin), copy
        // path, properties, and the original open-location item.
        var menu = new ContextMenu();
        var openItem = new MenuItem { Header = Strings.Open };
        openItem.Click += (_, _) => OpenPath(path);
        menu.Items.Add(openItem);
        if (OperatingSystem.IsWindows())
        {
            if (!isFolder)
            {
                var openWithItem = new MenuItem { Header = Strings.OpenWith };
                openWithItem.Click += (_, _) => OpenWithDialog(path);
                menu.Items.Add(openWithItem);
                if (IsExecutableFile(path))
                {
                    var runAsItem = new MenuItem { Header = Strings.RunAsAdmin };
                    runAsItem.Click += (_, _) => RunAsAdmin(path);
                    menu.Items.Add(runAsItem);
                }
            }
        }
        menu.Items.Add(new Separator());
        var cutItem = new MenuItem { Header = Strings.Cut };
        cutItem.Click += async (_, _) => await SetClipboardFilesAsync(path, move: true);
        var copyItem = new MenuItem { Header = Strings.Copy };
        copyItem.Click += async (_, _) => await SetClipboardFilesAsync(path, move: false);
        var pasteItem = new MenuItem { Header = Strings.Paste, IsEnabled = false };
        pasteItem.Click += async (_, _) =>
            await PasteFilesAsync(isFolder ? path : Path.GetDirectoryName(path) ?? path);
        menu.Items.Add(cutItem);
        menu.Items.Add(copyItem);
        menu.Items.Add(pasteItem);
        menu.Items.Add(new Separator());
        var renameItem = new MenuItem { Header = Strings.Rename };
        renameItem.Click += (_, _) => ShowRenameDialog(path, isFolder);
        var deleteItem = new MenuItem { Header = Strings.Delete };
        deleteItem.Click += (_, _) => DeleteItem(path, isFolder);
        menu.Items.Add(renameItem);
        menu.Items.Add(deleteItem);
        menu.Items.Add(new Separator());
        var copyPathItem = new MenuItem { Header = Strings.CopyPath };
        copyPathItem.Click += async (_, _) =>
        {
            try { await Clipboard!.SetTextAsync(path); } catch { /* ignore */ }
        };
        menu.Items.Add(copyPathItem);
        if (OperatingSystem.IsWindows())
        {
            var propsItem = new MenuItem { Header = Strings.Properties };
            propsItem.Click += (_, _) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(path)
                    { UseShellExecute = true, Verb = "properties" });
                }
                catch { /* ignore */ }
            };
            menu.Items.Add(propsItem);
        }
        var locationItem = new MenuItem { Header = OpenLocationLabel() };
        locationItem.Click += (_, _) =>
            OpenPath(isFolder ? path : Path.GetDirectoryName(path) ?? path);
        menu.Items.Add(locationItem);
        menu.Opened += async (_, _) =>
        {
            _menuOpen = true;
            pasteItem.IsEnabled = await ClipboardHasFilesAsync();
        };
        menu.Closed += (_, _) => { _menuOpen = false; FlushFsDirty(); };
        return menu;
    }

    private static bool IsExecutableFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".exe" or ".msi" or ".bat" or ".cmd" or ".com" or ".scr" or ".ps1";
    }

    private void RunAsAdmin(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path)
            { UseShellExecute = true, Verb = "runas" });
        }
        catch { /* the UAC prompt was cancelled */ }
    }

    // ---------- clipboard file operations ----------

    private async Task SetClipboardFilesAsync(string path, bool move)
    {
        try
        {
            // On Windows, write CF_HDROP directly: the Avalonia
            // clipboard data did not show up in Explorer, so pasting
            // there was impossible (reported by a user).
            if (OperatingSystem.IsWindows())
            {
                SetFileClipboardWin32(new[] { path }, move);
                return;
            }
            var data = new DataObject();
            data.Set(DataFormats.FileNames, new[] { path });
            // Preferred DropEffect: 2 = move (cut), 1 = copy.
            data.Set("Preferred DropEffect", BitConverter.GetBytes(move ? 2 : 1));
            await Clipboard!.SetDataObjectAsync(data);
        }
        catch { /* ignore */ }
    }

    private async Task<bool> ClipboardHasFilesAsync()
    {
        try
        {
            if (OperatingSystem.IsWindows())
                return IsClipboardFormatAvailable(CfHDrop);
            var files = await Clipboard!.GetDataAsync(DataFormats.FileNames);
            return files is System.Collections.IEnumerable list && list.Cast<object>().Any();
        }
        catch { return false; }
    }

    private async Task PasteFilesAsync(string destDir)
    {
        try
        {
            List<string> sources;
            bool move;
            if (OperatingSystem.IsWindows())
            {
                if (!TryGetFileClipboardWin32(out sources, out move)) return;
            }
            else
            {
                var files = await Clipboard!.GetDataAsync(DataFormats.FileNames);
                if (files is not System.Collections.IEnumerable list) return;
                var effect = await Clipboard.GetDataAsync("Preferred DropEffect");
                move = effect is byte[] bytes && bytes.Length >= 4 &&
                       BitConverter.ToInt32(bytes, 0) == 2;
                sources = list.Cast<object>().OfType<string>().ToList();
            }
            // The file work runs off the UI thread so a big paste
            // cannot freeze the panel.
            await Task.Run(() =>
            {
                foreach (var src in sources)
                {
                    // One bad file (locked, vanished, permission)
                    // must not stop the rest of the paste.
                    try
                    {
                        var name = Path.GetFileName(src.TrimEnd('\\', '/'));
                        if (name.Length == 0) continue;
                        var dest = UniqueDestination(destDir, name);
                        if (string.Equals(src.TrimEnd('\\'), dest.TrimEnd('\\'),
                                StringComparison.OrdinalIgnoreCase)) continue;
                        var isDir = Directory.Exists(src);
                        if (!isDir && !File.Exists(src)) continue;
                        if (move)
                        {
                            MovePath(src, dest, isDir);
                            SyncRootPath(src, null);
                        }
                        else if (isDir) CopyDirectory(src, dest);
                        else File.Copy(src, dest);
                    }
                    catch { /* skip this file, keep pasting the rest */ }
                }
            });
            _treeRoot = null;
            BuildColumns();
        }
        catch { /* ignore */ }
    }

    private static string UniqueDestination(string dir, string name)
    {
        var dest = Path.Combine(dir, name);
        if (!File.Exists(dest) && !Directory.Exists(dest)) return dest;
        var ext = Path.GetExtension(name);
        var stem = ext.Length == 0 ? name : name[..^ext.Length];
        dest = Path.Combine(dir, $"{stem} - コピー{ext}");
        for (var i = 2; File.Exists(dest) || Directory.Exists(dest); i++)
            dest = Path.Combine(dir, $"{stem} - コピー ({i}){ext}");
        return dest;
    }

    private static void MovePath(string src, string dest, bool isDir)
    {
        try
        {
            if (isDir) Directory.Move(src, dest);
            else File.Move(src, dest);
        }
        catch (IOException)
        {
            // Cross-volume move: copy, then remove the original.
            if (isDir)
            {
                CopyDirectory(src, dest);
                Directory.Delete(src, true);
            }
            else
            {
                File.Copy(src, dest);
                File.Delete(src);
            }
        }
    }

    private static void CopyDirectory(string src, string dest) =>
        CopyDirectory(src, dest, 0);

    private static void CopyDirectory(string src, string dest, int depth)
    {
        // Depth cap: a junction inside the copied folder can point
        // back at an ancestor and would otherwise recurse forever
        // (the tree enumeration already refuses to descend into
        // junctions; the copy path needs its own guard).
        if (depth > 32) return;
        Directory.CreateDirectory(dest);
        foreach (var file in Directory.GetFiles(src))
            File.Copy(file, Path.Combine(dest, Path.GetFileName(file)));
        foreach (var sub in Directory.GetDirectories(src))
            CopyDirectory(sub, Path.Combine(dest, Path.GetFileName(sub)), depth + 1);
    }

    // ---------- Win32 clipboard (CF_HDROP) ----------

    private const uint CfHDrop = 15;
    private const uint GmemMoveable = 0x0002;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool OpenClipboard(IntPtr hwndNewOwner);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EmptyClipboard();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetClipboardData(uint format, IntPtr data);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetClipboardData(uint format);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string format);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern IntPtr GlobalLock(IntPtr mem);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(IntPtr mem);

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint DragQueryFile(IntPtr hDrop, uint iFile,
        System.Text.StringBuilder? file, uint cch);

    private void SetFileClipboardWin32(string[] paths, bool move)
    {
        var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (!OpenClipboard(hwnd)) return;
        try
        {
            EmptyClipboard();
            // DROPFILES header (20 bytes) + double-null-terminated
            // wide-char path list.
            var listText = string.Join("\0", paths) + "\0\0";
            var listBytes = System.Text.Encoding.Unicode.GetBytes(listText);
            var mem = GlobalAlloc(GmemMoveable, (UIntPtr)(20 + listBytes.Length));
            if (mem != IntPtr.Zero)
            {
                var ptr = GlobalLock(mem);
                if (ptr != IntPtr.Zero)
                {
                    System.Runtime.InteropServices.Marshal.WriteInt32(ptr, 0, 20); // pFiles
                    System.Runtime.InteropServices.Marshal.WriteInt32(ptr, 16, 1); // fWide
                    System.Runtime.InteropServices.Marshal.Copy(listBytes, 0, ptr + 20, listBytes.Length);
                    GlobalUnlock(mem);
                    SetClipboardData(CfHDrop, mem);
                }
            }
            var effectFormat = RegisterClipboardFormat("Preferred DropEffect");
            if (effectFormat != 0)
            {
                var emem = GlobalAlloc(GmemMoveable, (UIntPtr)4);
                if (emem != IntPtr.Zero)
                {
                    var eptr = GlobalLock(emem);
                    if (eptr != IntPtr.Zero)
                    {
                        System.Runtime.InteropServices.Marshal.WriteInt32(eptr, 0, move ? 2 : 1);
                        GlobalUnlock(emem);
                        SetClipboardData(effectFormat, emem);
                    }
                }
            }
        }
        finally { CloseClipboard(); }
    }

    private bool TryGetFileClipboardWin32(out List<string> paths, out bool move)
    {
        paths = new List<string>();
        move = false;
        var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (!OpenClipboard(hwnd)) return false;
        try
        {
            var hDrop = GetClipboardData(CfHDrop);
            if (hDrop == IntPtr.Zero) return false;
            var count = DragQueryFile(hDrop, 0xFFFFFFFF, null, 0);
            for (uint i = 0; i < count; i++)
            {
                var len = DragQueryFile(hDrop, i, null, 0);
                var sb = new System.Text.StringBuilder((int)len + 1);
                DragQueryFile(hDrop, i, sb, len + 1);
                paths.Add(sb.ToString());
            }
            var effectFormat = RegisterClipboardFormat("Preferred DropEffect");
            if (effectFormat != 0)
            {
                var emem = GetClipboardData(effectFormat);
                if (emem != IntPtr.Zero)
                {
                    var eptr = GlobalLock(emem);
                    if (eptr != IntPtr.Zero)
                    {
                        move = System.Runtime.InteropServices.Marshal.ReadInt32(eptr, 0) == 2;
                        GlobalUnlock(emem);
                    }
                }
            }
            return paths.Count > 0;
        }
        finally { CloseClipboard(); }
    }

    // ---------- rename ----------

    private async void ShowRenameDialog(string path, bool isFolder)
    {
        var current = path.TrimEnd('\\', '/');
        var name = Path.GetFileName(current);
        var dir = Path.GetDirectoryName(current);
        if (dir == null || name.Length == 0) return;
        var box = new TextBox { Text = name, MinWidth = 280 };
        box.AttachedToVisualTree += (_, _) =>
        {
            box.Focus();
            if (!isFolder)
            {
                var dot = name.LastIndexOf('.');
                box.SelectionStart = 0;
                box.SelectionEnd = dot > 0 ? dot : name.Length;
            }
            else box.SelectAll();
        };
        var error = new TextBlock
        {
            Foreground = Brushes.Red, FontSize = 11, IsVisible = false,
            TextWrapping = TextWrapping.Wrap, MaxWidth = 320
        };
        var okButton = new Button { Content = Strings.Ok, MinWidth = 76 };
        var cancelButton = new Button { Content = Strings.Cancel, MinWidth = 76 };
        var dialog = new Window
        {
            Title = Strings.Rename,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Content = new StackPanel
            {
                Margin = new Thickness(14), Spacing = 10,
                Children =
                {
                    new TextBlock { Text = Strings.RenamePrompt },
                    box, error,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal, Spacing = 8,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Children = { cancelButton, okButton }
                    }
                }
            }
        };
        void TryConfirm()
        {
            var newName = box.Text?.Trim() ?? "";
            if (newName.Length == 0 ||
                newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                error.Text = Strings.RenameInvalid;
                error.IsVisible = true;
                return;
            }
            if (string.Equals(newName, name, StringComparison.Ordinal))
            {
                dialog.Close(false);
                return;
            }
            var dest = Path.Combine(dir, newName);
            if (File.Exists(dest) || Directory.Exists(dest))
            {
                error.Text = Strings.RenameExists;
                error.IsVisible = true;
                return;
            }
            try
            {
                if (isFolder) Directory.Move(current, dest);
                else File.Move(current, dest);
                SyncRootPath(current, dest);
                dialog.Close(true);
            }
            catch
            {
                error.Text = Strings.RenameFailed;
                error.IsVisible = true;
            }
        }
        cancelButton.Click += (_, _) => dialog.Close(false);
        okButton.Click += (_, _) => TryConfirm();
        // Enter confirms, Escape cancels (a user reported that
        // Enter did nothing in this dialog).
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { TryConfirm(); e.Handled = true; }
        };
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { dialog.Close(false); e.Handled = true; }
        };
        _dialogOpen = true;
        try
        {
            if (await dialog.ShowDialog<bool>(this)) { _treeRoot = null; BuildColumns(); }
        }
        catch { /* async void: a failed dialog must not take the app down */ }
        finally { _dialogOpen = false; FlushFsDirty(); }
    }

    // ---------- delete (recycle bin on Windows) ----------

    [System.Runtime.InteropServices.StructLayout(
        System.Runtime.InteropServices.LayoutKind.Sequential,
        CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr Hwnd;
        public uint Func;
        public string? From;
        public string? To;
        public ushort Flags;
        public int AnyOperationsAborted;
        public IntPtr NameMappings;
        public string? ProgressTitle;
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll",
        CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SHFileOperation(ref ShFileOpStruct op);

    private void DeleteItem(string path, bool isFolder)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var op = new ShFileOpStruct
                {
                    Hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero,
                    Func = 0x0003, // FO_DELETE
                    From = path + "\0\0",
                    Flags = 0x0040 // FOF_ALLOWUNDO: to the recycle bin
                };
                if (SHFileOperation(ref op) != 0 || op.AnyOperationsAborted != 0)
                    return;
            }
            else if (isFolder) Directory.Delete(path, true);
            else File.Delete(path);
            SyncRootPath(path, null);
            _treeRoot = null;
            BuildColumns();
        }
        catch { /* ignore */ }
    }

    /// <summary>Keeps the saved root list in step when a root folder
    /// itself was renamed (newPath set) or removed (newPath null).</summary>
    private void SyncRootPath(string oldPath, string? newPath)
    {
        static string Key(string p) => p.TrimEnd('\\', '/');
        var idx = _settings.Roots.FindIndex(r =>
            string.Equals(Key(r), Key(oldPath), StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return;
        if (newPath == null) _settings.Roots.RemoveAt(idx);
        else _settings.Roots[idx] = newPath;
        _settings.Save();
    }

    // ---------- open with (Windows shell dialog) ----------

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential,
        CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private struct OpenAsInfo
    {
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)]
        public string? FileName;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)]
        public string? ClassName;
        public int Flags;
    }

    private const int OaifExec = 0x00000004; // open the file with the chosen app

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int SHOpenWithDialog(IntPtr hwndParent, ref OpenAsInfo info);

    private void OpenWithDialog(string path)
    {
        try
        {
            var info = new OpenAsInfo { FileName = path, ClassName = null, Flags = OaifExec };
            var hwnd = TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            SHOpenWithDialog(hwnd, ref info);
        }
        catch { /* ignore */ }
    }

    private ContextMenu MakeRootMenu(string root)
    {
        var openItem = new MenuItem { Header = OpenLocationLabel() };
        openItem.Click += (_, _) => OpenPath(root);
        var removeItem = new MenuItem { Header = Strings.RemoveFromList };
        removeItem.Click += (_, _) =>
        {
            _settings.Roots.Remove(root);
            _settings.Save();
            if (_path.Count > 0 && string.Equals(_path[0], root, StringComparison.OrdinalIgnoreCase))
                _path.Clear();
            BuildColumns();
        };
        var menu = new ContextMenu { Items = { openItem, removeItem } };
        menu.Opened += (_, _) => _menuOpen = true;
        menu.Closed += (_, _) => { _menuOpen = false; FlushFsDirty(); };
        return menu;
    }

    private static string DisplayName(string path)
    {
        var name = new DirectoryInfo(path).Name;
        return string.IsNullOrEmpty(name) ? path : name;
    }

    private static bool IsHidden(string path)
    {
        try
        {
            var attr = File.GetAttributes(path);
            return attr.HasFlag(FileAttributes.Hidden) || attr.HasFlag(FileAttributes.System);
        }
        catch { return true; }
    }

    private static void OpenPath(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch { /* ignore */ }
    }

    // ---------- icons (drawn shapes) ----------

    private static Control MakeFolderIcon(double size)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse("M3 5.5 C3 4.7 3.7 4 4.5 4 L9 4 L11 6.5 L19.5 6.5 C20.3 6.5 21 7.2 21 8 L21 18.5 C21 19.3 20.3 20 19.5 20 L4.5 20 C3.7 20 3 19.3 3 18.5 Z"),
            Fill = new SolidColorBrush(Color.Parse("#F5B921")),
            Stroke = new SolidColorBrush(Color.Parse("#D99A06")),
            StrokeThickness = 0.8,
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center,
        };
        return path;
    }

    private static Control MakeFileIcon(string filePath, double size)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var color = ext switch
        {
            ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".svg" => "#43A047",
            ".mp3" or ".wav" or ".flac" or ".m4a" => "#8E24AA",
            ".mp4" or ".mov" or ".mkv" or ".avi" or ".webm" => "#E53935",
            ".zip" or ".7z" or ".rar" or ".tar" or ".gz" => "#6D4C41",
            ".pdf" => "#D32F2F",
            ".doc" or ".docx" or ".txt" or ".md" => "#1E88E5",
            ".xls" or ".xlsx" or ".csv" => "#2E7D32",
            ".exe" or ".msi" => "#546E7A",
            _ => "#90A4AE",
        };
        var grid = new Grid { Width = size, Height = size };
        var page = new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse("M7 3 L15 3 L19 7 L19 21 L7 21 Z M15 3 L15 7 L19 7"),
            Fill = new SolidColorBrush(Color.Parse(color)),
            Stroke = Brushes.White,
            StrokeThickness = 0.6,
            Stretch = Stretch.Uniform,
        };
        grid.Children.Add(page);
        // On Windows, swap in the shell image (thumbnail for images
        // and videos, the real app icon for executables) once it has
        // loaded, like Explorer does (requested by a user).
        if (OperatingSystem.IsWindows())
            _ = SwapInShellImageAsync(filePath, size, grid);
        return grid;
    }

    // ---------- shell thumbnails / icons (Windows) ----------

    private static readonly Dictionary<string, Avalonia.Media.Imaging.Bitmap?> ShellImageCache = new();

    // Cap concurrent shell image loads: asking the shell for many
    // thumbnails at once (a folder full of screenshots) made the
    // panel feel laggy after a rebuild.
    private static readonly SemaphoreSlim ShellImageGate = new(3, 3);

    private static async Task SwapInShellImageAsync(string path, double size, Grid host)
    {
        var px = size <= 20 ? 32 : 64;
        string key;
        try { key = $"{path}|{px}|{File.GetLastWriteTimeUtc(path).Ticks}"; }
        catch { return; }
        Avalonia.Media.Imaging.Bitmap? bmp;
        lock (ShellImageCache)
        {
            if (ShellImageCache.TryGetValue(key, out bmp))
            {
                if (bmp != null) ReplaceIcon(host, bmp, size);
                return;
            }
        }
        await ShellImageGate.WaitAsync();
        try { bmp = await Task.Run(() => GetShellBitmap(path, px)); }
        finally { ShellImageGate.Release(); }
        lock (ShellImageCache) ShellImageCache[key] = bmp;
        if (bmp != null) ReplaceIcon(host, bmp, size);
    }

    private static void ReplaceIcon(Grid host, Avalonia.Media.Imaging.Bitmap bmp, double size)
    {
        Dispatcher.UIThread.Post(() =>
        {
            host.Children.Clear();
            host.Children.Add(new Image
            {
                Source = bmp, Width = size, Height = size,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center
            });
        });
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [System.Runtime.InteropServices.InterfaceType(
        System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        void GetImage(ShellImageSize size, int flags, out IntPtr phbm);
    }

    [System.Runtime.InteropServices.StructLayout(
        System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct ShellImageSize
    {
        public int Cx;
        public int Cy;
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll",
        CharSet = System.Runtime.InteropServices.CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr pbc,
        ref Guid riid,
        [System.Runtime.InteropServices.MarshalAs(
            System.Runtime.InteropServices.UnmanagedType.Interface)]
        out IShellItemImageFactory factory);

    [System.Runtime.InteropServices.StructLayout(
        System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr hdc, IntPtr hbmp, uint start, uint lines,
        byte[] bits, ref BitmapHeader info, uint usage);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern IntPtr GetDC(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

    [System.Runtime.InteropServices.DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr obj);

    private static Avalonia.Media.Imaging.Bitmap? GetShellBitmap(string path, int px)
    {
        IntPtr hbm = IntPtr.Zero;
        IShellItemImageFactory? factory = null;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory);
            // flags 0: thumbnail when the shell has one, icon otherwise.
            factory.GetImage(new ShellImageSize { Cx = px, Cy = px }, 0, out hbm);
            if (hbm == IntPtr.Zero) return null;
            var info = new BitmapHeader { Size = 40, Width = 0, Height = 0 };
            var hdc = GetDC(IntPtr.Zero);
            try
            {
                // First call with no bits reads back the dimensions.
                if (GetDIBits(hdc, hbm, 0, 0, null!, ref info, 0) == 0) return null;
                var w = info.Width;
                var h = Math.Abs(info.Height);
                if (w <= 0 || h <= 0 || info.BitCount != 32) return null;
                info.Height = -h; // top-down rows
                var bits = new byte[w * h * 4];
                if (GetDIBits(hdc, hbm, 0, (uint)h, bits, ref info, 0) == 0) return null;
                var wb = new Avalonia.Media.Imaging.WriteableBitmap(
                    new PixelSize(w, h), new Vector(96, 96),
                    Avalonia.Platform.PixelFormat.Bgra8888,
                    Avalonia.Platform.AlphaFormat.Premul);
                using (var fb = wb.Lock())
                    System.Runtime.InteropServices.Marshal.Copy(bits, 0, fb.Address, bits.Length);
                return wb;
            }
            finally { ReleaseDC(IntPtr.Zero, hdc); }
        }
        catch { return null; }
        finally
        {
            if (hbm != IntPtr.Zero) DeleteObject(hbm);
            if (factory != null)
                System.Runtime.InteropServices.Marshal.ReleaseComObject(factory);
        }
    }

    // ---------- add folder ----------

    // Dropping folders anywhere on the window adds them to the root list.
    // While another panel is showing, drops are ignored: the Mac
    // version's drop behavior is per-panel, and silently adding a
    // root behind another panel would be a surprise. Memo drags
    // inside the memo panel are that panel's own business and are
    // left completely alone here.
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (e.Data.Contains(MemoPanel.MemoDragFormat)) return;
        e.DragEffects = FolderShown && e.Data.Contains(DataFormats.Files)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.Data.Contains(MemoPanel.MemoDragFormat)) { e.Handled = true; return; }
        if (!FolderShown) { e.Handled = true; return; }
        var files = e.Data.GetFiles();
        if (files is null) return;
        var added = false;
        foreach (var item in files)
        {
            var path = item.Path.LocalPath;
            if (Directory.Exists(path) && !_settings.Roots.Contains(path))
            {
                _settings.Roots.Add(path);
                added = true;
            }
        }
        if (added)
        {
            _settings.Save();
            BuildColumns();
        }
        e.Handled = true;
    }

    // The add button opens a small menu: pick a folder as before, or
    // add a whole drive (C:\, D:\, ...) as a root. A drive root cannot
    // be chosen in the folder picker itself, which is why the drives
    // are listed here directly (user request via a friend, 2026-12-19).
    private void OnAddFolderClick(object? sender, RoutedEventArgs e)
    {
        // Drives are always in the list now, so the add button only
        // picks folders (the drive section of this menu went away).
        _ = PickFolderAsync();
    }

    private static string DriveLabel(string path)
    {
        try
        {
            var label = new DriveInfo(path).VolumeLabel;
            return string.IsNullOrEmpty(label) ? path : $"{path} ({label})";
        }
        catch { return path; }
    }

    private async Task PickFolderAsync()
    {
        _pickerOpen = true;
        try
        {
            var picked = await StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions { AllowMultiple = false, Title = Strings.PickerTitle });
            var folder = picked.FirstOrDefault();
            if (folder is not null)
            {
                var path = folder.Path.LocalPath;
                if (!_settings.Roots.Contains(path))
                {
                    _settings.Roots.Add(path);
                    _settings.Save();
                    BuildColumns();
                }
            }
        }
        finally
        {
            _pickerOpen = false;
            FlushFsDirty();
            Activate();
        }
    }
}
