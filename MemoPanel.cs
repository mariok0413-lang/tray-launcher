using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace TrayAccordion;

/// The メモ panel (stage 2 of the StowBoard port): memos grouped
/// into folders shown as chips, each memo a row whose first line
/// is the title; a click expands an inline title/body editor,
/// rows drag to reorder or onto a chip to change folder, and a
/// Ctrl+click on a URL in the body opens it in the browser — the
/// Mac version's rules (PanelView memo section) carried over.
/// The folder selection lives in settings.json
/// (SelectedMemoFolderId), like the Mac version's UserDefaults.
///
/// Built in code like the link panel, and colored from the same
/// palette values; RefreshPalette is called by MainWindow
/// whenever the OS theme variant changes.
public sealed class MemoPanel : UserControl
{
    /// The drag payload format carrying the dragged memo's id
    /// (the Mac version's "com.stowboard.memo" pasteboard type;
    /// a plain-text payload rides along, like there).
    public const string MemoDragFormat = "application/x-stowboard-memo";

    private readonly MemoStore _store;
    private readonly Settings _settings;
    private readonly Border _root;
    private readonly TextBlock _titleText;
    private readonly Button _folderAddButton;
    private readonly Button _addButton;
    private readonly StackPanel _chipRow = new()
    {
        Orientation = Orientation.Horizontal,
        Spacing = 6,
        Margin = new Thickness(8, 2, 8, 6),
    };
    private readonly ScrollViewer _chipScroller;
    private readonly Grid _renameRow;
    private readonly TextBox _renameBox;
    private readonly StackPanel _rows = new() { Spacing = 6, Margin = new Thickness(8) };

    private Guid? _expandedId;
    // Set only by the "+" button: the fresh row's title field
    // takes focus as soon as the row appears (the Mac version's
    // freshMemoId).
    private Guid? _freshId;
    private TextBox? _pendingFocusBox;

    // Inline folder rename state: while renaming, the rename row
    // replaces the chip row (the Mac version's renamingFolderId).
    private Guid? _renamingId;

    // Row drag state: a press records a candidate; moving past
    // the threshold starts the drag, a plain release toggles the
    // row's expansion instead.
    private MemoItem? _pressItem;
    private Point _pressPoint;
    private bool _dragging;

    // Chip drop state: the chip currently lit as a drop target,
    // and the spring-load timer that switches the selected folder
    // after a short hover (the Mac version's 0.6 s spring loading).
    private Border? _dropChip;
    private readonly List<(Guid? Id, Border Border, TextBlock Label)> _chips = new();
    private DispatcherTimer? _springTimer;
    private Guid? _springTarget;
    private bool _springArmed;

    private IBrush _panelBrush = new SolidColorBrush(Color.Parse("#FFFFFF"));
    private IBrush _columnBrush = new SolidColorBrush(Color.Parse("#FAFAF7"));
    private IBrush _selectedBrush = new SolidColorBrush(Color.Parse("#DCE9F7"));
    private IBrush _textBrush = new SolidColorBrush(Color.Parse("#26261F"));
    private IBrush _subTextBrush = new SolidColorBrush(Color.Parse("#8A8A82"));
    private IBrush _borderBrush = new SolidColorBrush(Color.Parse("#D8D8CE"));
    private IBrush _chipBrush = new SolidColorBrush(Colors.Black) { Opacity = 0.10 };
    private IBrush _chipSelectedBrush = new SolidColorBrush(Color.Parse("#2563EB"));
    private IBrush _chipSelectedTextBrush = Brushes.White;
    private IBrush _dropBrush = new SolidColorBrush(Color.Parse("#2563EB"));

    private static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));

    /// Raised while a modal interaction owned by this panel (the
    /// folder-delete confirmation, a chip context menu) is open,
    /// so the host can hold off its auto-hide.
    public event Action<bool>? InteractionLockChanged;

    // The lock is state-based, not a plain true/false event pair:
    // clicking "delete folder" in a chip's context menu opens the
    // confirmation dialog AND closes the menu, and the menu's
    // Closed event can fire after the dialog has already opened.
    // With plain pairs that late Closed would unlock the panel
    // while the dialog is still up, the panel would auto-hide and
    // the dialog would be left stranded (seen in a user's recording
    // on 2026-12-21). The lock now reflects "menu open OR dialog
    // open" and only releases when both are closed.
    private bool _menuOpen;
    private bool _confirmOpen;

    private void UpdateInteractionLock() =>
        InteractionLockChanged?.Invoke(_menuOpen || _confirmOpen);

    public MemoPanel(MemoStore store, Settings settings)
    {
        _store = store;
        _settings = settings;

        _titleText = new TextBlock
        {
            Text = Strings.Memos,
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _folderAddButton = new Button
        {
            Content = MakeFolderIcon(14),
            Padding = new Thickness(6, 2),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
        };
        ToolTip.SetTip(_folderAddButton, Strings.AddMemoFolder);
        _folderAddButton.Click += (_, _) => AddFolder();
        _addButton = new Button
        {
            Content = "+",
            FontSize = 14,
            Padding = new Thickness(8, 1),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
        };
        ToolTip.SetTip(_addButton, Strings.AddMemo);
        _addButton.Click += (_, _) => AddMemo();

        var headerButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        headerButtons.Children.Add(_folderAddButton);
        headerButtons.Children.Add(_addButton);
        var header = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(10, 8, 6, 4),
        };
        Grid.SetColumn(_titleText, 0);
        Grid.SetColumn(headerButtons, 1);
        header.Children.Add(_titleText);
        header.Children.Add(headerButtons);

        // The inline rename row (hidden unless a folder is being
        // renamed): a name field and the decide button, in place
        // of the chip row.
        _renameBox = new TextBox
        {
            Watermark = Strings.FolderNameHint,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _renameBox.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                CommitRename();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _renamingId = null;
                BuildChips();
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        var decideButton = new Button
        {
            Content = Strings.Decide,
            Padding = new Thickness(10, 3),
            FontSize = 11.5,
        };
        decideButton.Click += (_, _) => CommitRename();
        _renameRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(8, 2, 8, 6),
            IsVisible = false,
        };
        Grid.SetColumn(_renameBox, 0);
        Grid.SetColumn(decideButton, 1);
        decideButton.Margin = new Thickness(6, 0, 0, 0);
        _renameRow.Children.Add(_renameBox);
        _renameRow.Children.Add(decideButton);

        _chipScroller = new ScrollViewer
        {
            Content = _chipRow,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };

        var scroller = new ScrollViewer
        {
            Content = _rows,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        };
        var dock = new DockPanel();
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(_renameRow, Dock.Top);
        DockPanel.SetDock(_chipScroller, Dock.Top);
        dock.Children.Add(header);
        dock.Children.Add(_renameRow);
        dock.Children.Add(_chipScroller);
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
            _chipSelectedBrush = B("#2F4D6E");
            _chipSelectedTextBrush = B("#F0F0EA");
            _dropBrush = B("#6EA8FE");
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
            _chipSelectedBrush = B("#2563EB");
            _chipSelectedTextBrush = Brushes.White;
            _dropBrush = B("#2563EB");
        }
        _root.Background = _columnBrush;
        _titleText.Foreground = _subTextBrush;
        _addButton.Foreground = _textBrush;
        BuildAll();
    }

    // ---------- selection ----------

    private Guid? SelectedFolderId =>
        Guid.TryParse(_settings.SelectedMemoFolderId, out var id) ? id : null;

    private void SelectFolder(Guid? id, bool rebuildChips = true)
    {
        _settings.SelectedMemoFolderId = id?.ToString();
        _settings.Save();
        if (rebuildChips) BuildChips();
        else ApplyChipColors();
        BuildRows();
    }

    // ---------- chips ----------

    private void BuildAll()
    {
        BuildChips();
        BuildRows();
    }

    private void BuildChips()
    {
        _chips.Clear();
        _chipRow.Children.Clear();
        _dropChip = null;

        var renaming = _renamingId is not null &&
            _store.Folders.Any(f => f.Id == _renamingId);
        _renameRow.IsVisible = renaming;
        // The chip row exists only while at least one folder does
        // (and yields to the rename row while renaming).
        _chipScroller.IsVisible = !renaming && _store.Folders.Count > 0;
        if (renaming)
        {
            var folder = _store.Folders.First(f => f.Id == _renamingId);
            _renameBox.Text = folder.Name;
            Dispatcher.UIThread.Post(() =>
            {
                _renameBox.Focus();
                _renameBox.SelectAll();
            }, DispatcherPriority.Render);
            return;
        }
        if (_store.Folders.Count == 0) return;

        _chipRow.Children.Add(BuildChip(null, Strings.Unfiled, isFolder: false));
        foreach (var folder in _store.Folders)
            _chipRow.Children.Add(BuildChip(folder.Id, folder.Name, isFolder: true));
        ApplyChipColors();
    }

    private Control BuildChip(Guid? folderId, string name, bool isFolder)
    {
        var label = new TextBlock
        {
            Text = name,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 5,
            VerticalAlignment = VerticalAlignment.Center,
        };
        content.Children.Add(isFolder ? MakeFolderIcon(11) : MakeTrayIcon());
        content.Children.Add(label);

        var chip = new Border
        {
            Child = content,
            CornerRadius = new CornerRadius(999),
            Padding = new Thickness(10, 4),
            Background = _chipBrush,
        };
        _chips.Add((folderId, chip, label));

        chip.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                SelectFolder(folderId);
        };
        if (isFolder && folderId is Guid id)
        {
            var renameItem = new MenuItem { Header = Strings.RenameFolder };
            renameItem.Click += (_, _) =>
            {
                _renamingId = id;
                BuildChips();
            };
            var deleteItem = new MenuItem { Header = Strings.DeleteFolder };
            deleteItem.Click += (_, _) => _ = ConfirmDeleteFolder(id);
            var menu = new ContextMenu { Items = { renameItem, deleteItem } };
            menu.Opened += (_, _) => { _menuOpen = true; UpdateInteractionLock(); };
            menu.Closed += (_, _) => { _menuOpen = false; UpdateInteractionLock(); };
            chip.ContextMenu = menu;
        }

        // Chips are drop targets: dropping a memo files it under
        // the chip's folder (the 未整理 chip un-files it), and
        // hovering a chip for a moment switches to that folder
        // (spring loading).
        DragDrop.SetAllowDrop(chip, true);
        chip.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (!e.Data.Contains(MemoDragFormat)) return;
            e.Handled = true;
            e.DragEffects = DragDropEffects.Move;
            if (_dropChip != chip)
            {
                _dropChip = chip;
                ApplyChipColors();
            }
            if (SelectedFolderId != folderId) ArmSpringLoad(folderId);
            else DisarmSpringLoad();
        });
        chip.AddHandler(DragDrop.DragLeaveEvent, (_, _) =>
        {
            if (_dropChip == chip)
            {
                _dropChip = null;
                ApplyChipColors();
            }
            DisarmSpringLoad();
        });
        chip.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            if (!TryGetDraggedId(e, out var draggedId)) return;
            e.Handled = true;
            _dropChip = null;
            DisarmSpringLoad();
            _store.MoveMemoToFolder(draggedId, folderId);
            BuildAll();
        });
        return chip;
    }

    private void ApplyChipColors()
    {
        foreach (var (id, border, label) in _chips)
        {
            var highlighted = border == _dropChip || id == SelectedFolderId;
            border.Background = highlighted ? _chipSelectedBrush : _chipBrush;
            label.Foreground = highlighted ? _chipSelectedTextBrush : _textBrush;
        }
    }

    private void ArmSpringLoad(Guid? folderId)
    {
        if (_springArmed && _springTarget == folderId) return;
        _springArmed = true;
        _springTarget = folderId;
        if (_springTimer is null)
        {
            _springTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _springTimer.Tick += (_, _) =>
            {
                _springTimer?.Stop();
                _springArmed = false;
                // Switch folders without rebuilding the chips: the
                // drag is still in flight over them.
                SelectFolder(_springTarget, rebuildChips: false);
            };
        }
        _springTimer.Stop();
        _springTimer.Start();
    }

    private void DisarmSpringLoad()
    {
        _springTimer?.Stop();
        _springArmed = false;
    }

    // ---------- folder actions ----------

    private void AddFolder()
    {
        if (_renamingId is not null) CommitRename();
        var folder = _store.AddFolder();
        _renamingId = folder.Id;
        BuildChips();
    }

    private void CommitRename()
    {
        if (_renamingId is not Guid id) return;
        _renamingId = null;
        _store.RenameFolder(id, _renameBox.Text ?? "");
        BuildChips();
    }

    private async Task ConfirmDeleteFolder(Guid id)
    {
        var folder = _store.FolderById(id);
        if (folder is null) return;
        var count = _store.MemoCountInFolder(id);
        var message = count > 0
            ? Strings.DeleteFolderWithMemos(folder.Name, count)
            : Strings.DeleteFolderOnly(folder.Name);
        var owner = TopLevel.GetTopLevel(this) as Window;
        if (owner is null) return;
        _confirmOpen = true;
        UpdateInteractionLock();
        bool ok;
        try
        {
            ok = await ConfirmDialog.ShowAsync(owner,
                Strings.DeleteFolderTitle, message,
                Strings.DeleteConfirm, Strings.Cancel);
        }
        finally
        {
            _confirmOpen = false;
            UpdateInteractionLock();
        }
        if (!ok) return;
        _store.DeleteFolder(id);
        if (SelectedFolderId == id) SelectFolder(null, rebuildChips: false);
        if (_renamingId == id) _renamingId = null;
        if (_expandedId is Guid expanded &&
            _store.Items.All(m => m.Id != expanded))
            _expandedId = null;
        BuildAll();
    }

    // ---------- rows ----------

    private void BuildRows()
    {
        _rows.Children.Clear();
        _pendingFocusBox = null;
        var visible = _store.VisibleMemos(SelectedFolderId);
        if (visible.Count == 0)
        {
            _rows.Children.Add(new TextBlock
            {
                Text = Strings.NoMemos,
                FontSize = 11.5,
                Foreground = _subTextBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 10, 2, 0),
            });
        }
        foreach (var item in visible)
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

    private Control BuildRow(MemoItem item)
    {
        var expanded = _expandedId == item.Id;

        var chevron = new TextBlock
        {
            Text = "›",
            FontSize = 13,
            Foreground = _subTextBrush,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransform = expanded ? new RotateTransform(90) : null,
            RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
        };
        var titleLabel = new TextBlock
        {
            Text = item.Title,
            FontSize = 12.5,
            Foreground = _textBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };
        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(chevron, 0);
        Grid.SetColumn(titleLabel, 1);
        headerGrid.Children.Add(chevron);
        headerGrid.Children.Add(titleLabel);

        var header = new Border
        {
            Child = headerGrid,
            Padding = new Thickness(8, 7),
            Background = Brushes.Transparent,
        };
        header.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            _pressItem = item;
            _pressPoint = e.GetPosition(header);
            _dragging = false;
        };
        header.PointerMoved += async (_, e) =>
        {
            if (_pressItem != item || _dragging) return;
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            var pos = e.GetPosition(header);
            if (Math.Abs(pos.X - _pressPoint.X) < 6 && Math.Abs(pos.Y - _pressPoint.Y) < 6) return;
            _dragging = true;
            _freshId = null;
            var data = new DataObject();
            data.Set(MemoDragFormat, item.Id.ToString());
            data.Set(DataFormats.Text, item.Text);
            try
            {
                await DragDrop.DoDragDrop(e, data, DragDropEffects.Move);
            }
            catch { /* a cancelled drag is not an error */ }
            if (_pressItem == item) _pressItem = null;
            _dragging = false;
        };
        header.PointerReleased += (_, e) =>
        {
            if (_pressItem != item) return;
            _pressItem = null;
            if (_dragging) return;
            if (e.InitialPressMouseButton != MouseButton.Left) return;
            _freshId = null;
            _expandedId = _expandedId == item.Id ? null : item.Id;
            BuildRows();
        };

        var stack = new StackPanel();
        stack.Children.Add(header);
        if (expanded)
            stack.Children.Add(BuildEditor(item, titleLabel));

        var row = new Border
        {
            Child = stack,
            CornerRadius = new CornerRadius(8),
            Background = expanded ? _selectedBrush : _panelBrush,
            BorderBrush = _borderBrush,
            BorderThickness = new Thickness(1),
        };

        // Insertion indicators: thin bars hugging the row's top
        // and bottom edges while another memo is dragged over it.
        var topBar = new Border
        {
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            Background = _dropBrush,
            IsVisible = false,
        };
        var bottomBar = new Border
        {
            Height = 3,
            CornerRadius = new CornerRadius(1.5),
            Background = _dropBrush,
            IsVisible = false,
        };
        var wrapper = new StackPanel();
        wrapper.Children.Add(topBar);
        wrapper.Children.Add(row);
        wrapper.Children.Add(bottomBar);

        DragDrop.SetAllowDrop(row, true);
        row.AddHandler(DragDrop.DragOverEvent, (_, e) =>
        {
            if (!TryGetDraggedId(e, out var draggedId) || draggedId == item.Id)
            {
                topBar.IsVisible = false;
                bottomBar.IsVisible = false;
                return;
            }
            e.Handled = true;
            e.DragEffects = DragDropEffects.Move;
            var after = e.GetPosition(row).Y >= row.Bounds.Height / 2;
            topBar.IsVisible = !after;
            bottomBar.IsVisible = after;
        });
        row.AddHandler(DragDrop.DragLeaveEvent, (_, _) =>
        {
            topBar.IsVisible = false;
            bottomBar.IsVisible = false;
        });
        row.AddHandler(DragDrop.DropEvent, (_, e) =>
        {
            topBar.IsVisible = false;
            bottomBar.IsVisible = false;
            if (!TryGetDraggedId(e, out var draggedId) || draggedId == item.Id) return;
            e.Handled = true;
            var after = e.GetPosition(row).Y >= row.Bounds.Height / 2;
            if (after) _store.MoveMemoAfter(draggedId, item.Id);
            else _store.MoveMemoBefore(draggedId, item.Id);
            BuildRows();
        });
        return wrapper;
    }

    private Control BuildEditor(MemoItem item, TextBlock titleLabel)
    {
        var titleBox = new TextBox
        {
            Text = item.FirstLine,
            FontSize = 12,
            Margin = new Thickness(10, 2, 10, 4),
        };
        titleBox.TextChanged += (_, _) =>
        {
            item.SetTitle(titleBox.Text ?? "");
            _store.SaveMemos();
            titleLabel.Text = item.Title;
        };

        var bodyBox = new TextBox
        {
            Text = item.Body,
            FontSize = 12,
            Height = 120,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4, 0),
        };
        bodyBox.TextChanged += (_, _) =>
        {
            item.SetBody(bodyBox.Text ?? "");
            _store.SaveMemos();
            titleLabel.Text = item.Title;
        };
        // A plain click edits; Ctrl+click on a URL opens it in
        // the browser (the Mac version's Cmd+click in its text
        // view; Ctrl is the Windows counterpart).
        bodyBox.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left) return;
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            var url = UrlAtIndex(bodyBox.Text ?? "", bodyBox.CaretIndex);
            if (url is not null) LinkPanel.OpenInBrowser(url);
        };

        FieldChain.Attach(titleBox, bodyBox);
        if (_freshId == item.Id) _pendingFocusBox = titleBox;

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
            _store.DeleteMemo(item.Id);
            if (_expandedId == item.Id) _expandedId = null;
            if (_freshId == item.Id) _freshId = null;
            BuildRows();
        };
        var buttons = new DockPanel { Margin = new Thickness(8, 2, 8, 6) };
        DockPanel.SetDock(deleteButton, Dock.Right);
        buttons.Children.Add(deleteButton);

        var editor = new StackPanel();
        editor.Children.Add(titleBox);
        editor.Children.Add(new Border
        {
            Height = 1,
            Background = _borderBrush,
            Margin = new Thickness(8, 0),
        });
        editor.Children.Add(bodyBox);
        editor.Children.Add(buttons);
        return editor;
    }

    // ---------- actions ----------

    private void AddMemo()
    {
        var item = _store.AddMemo(SelectedFolderId);
        _expandedId = item.Id;
        _freshId = item.Id;
        BuildRows();
    }

    private static bool TryGetDraggedId(DragEventArgs e, out Guid id)
    {
        id = Guid.Empty;
        if (!e.Data.Contains(MemoDragFormat)) return false;
        return Guid.TryParse(e.Data.Get(MemoDragFormat) as string, out id);
    }

    // ---------- URL detection ----------

    private static readonly Regex UrlRegex = new(@"https?://\S+", RegexOptions.Compiled);

    /// The URL whose span covers the caret position, with
    /// trailing punctuation that cannot belong to it trimmed
    /// off; null when the caret is not on a URL. Stored text
    /// stays plain — links only act on Ctrl+click.
    public static string? UrlAtIndex(string text, int index)
    {
        foreach (Match match in UrlRegex.Matches(text))
        {
            if (index < match.Index || index > match.Index + match.Length) continue;
            var url = match.Value.TrimEnd(
                ')', ']', '}', '>', ',', '.', ';', ':', '!', '?',
                '、', '。', '）', '」', '』', '"', '\'');
            return url.Length > 0 ? url : null;
        }
        return null;
    }

    // ---------- icons (drawn shapes) ----------

    // The same folder glyph the main window draws for roots.
    private static Control MakeFolderIcon(double size)
    {
        return new Avalonia.Controls.Shapes.Path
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
    }

    // A small tray (inbox) glyph for the 未整理 chip.
    private Control MakeTrayIcon()
    {
        return new Avalonia.Controls.Shapes.Path
        {
            Data = StreamGeometry.Parse("M3 13 L6 5.5 L18 5.5 L21 13 L21 18 C21 19.1 20.1 20 19 20 L5 20 C3.9 20 3 19.1 3 18 Z M3 13 L9.5 13 C10.1 14.5 10.9 15.2 12 15.2 C13.1 15.2 13.9 14.5 14.5 13 L21 13"),
            Stroke = _subTextBrush,
            StrokeThickness = 1.6,
            StrokeLineCap = PenLineCap.Round,
            Stretch = Stretch.Uniform,
            Width = 12,
            Height = 12,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }
}
