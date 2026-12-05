import AppKit
import SwiftUI

struct PanelView: View {
    @ObservedObject var model: LauncherModel
    var onHide: () -> Void
    @State private var hoverTask: Task<Void, Never>?
    @State private var selectedURL: URL?
    /// Memo folder being renamed in place (chip row swaps to a text
    /// field while this is set).
    @State private var renamingFolderId: UUID?
    @State private var renamingText: String = ""
    @FocusState private var renameFieldFocused: Bool
    /// Memo row currently showing a drop insertion bar, and which
    /// edge (false = above / before, true = below / after).
    @State private var dropIndicatorMemoId: UUID?
    @State private var dropInsertAfter = false
    /// Folder chip currently highlighted as a drag-drop target
    /// (folder UUID string, or "unfiled").
    @State private var dropTargetChipKey: String?

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                content
                Rectangle()
                    .fill(Color.primary.opacity(0.08))
                    .frame(width: 1)
                selectorStrip()
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .trailing)

            Divider()

            tabBar()

            Divider()

            HStack {
                Button("フォルダを追加") { model.addRoot() }
                    .buttonStyle(.plain)
                Button("更新を確認") { Updater.checkManually() }
                    .buttonStyle(.plain)
                Text("v\(Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "?")")
                    .font(.caption2)
                    .foregroundStyle(.secondary)
                Spacer()
                Button("閉じる") { onHide() }
                    .buttonStyle(.plain)
                Button("終了") { NSApp.terminate(nil) }
                    .buttonStyle(.plain)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
        }
        .background(RoundedRectangle(cornerRadius: 12).fill(Color(nsColor: .windowBackgroundColor)))
        .overlay(RoundedRectangle(cornerRadius: 12).stroke(Color.primary.opacity(0.12), lineWidth: 1))
        .clipShape(RoundedRectangle(cornerRadius: 12))
        .padding(1)
        // NOTE: ファイルドロップの受け取りは AppKit 側（各行の DragView と DropTargetView）が担う。
        // ここで .onDrop を付けると NSHostingView がドラッグ先に割り込み、
        // ドロップしても何も起きなくなるため付けないこと。
    }

    // MARK: - Content switching （①パネル）

    @ViewBuilder
    private var content: some View {
        switch model.currentTab {
        case .files:
            switch model.filesPanel {
            case .folder:
                folderContent
            case .custom:
                customPanel()
            }
        case .memo:
            memoPanel()
        }
    }

    private var folderContent: some View {
        HStack(spacing: 0) {
            ForEach(displayColumns, id: \.self) { col in
                columnView(col)
                if col != 0 {
                    Rectangle()
                        .fill(Color.primary.opacity(0.08))
                        .frame(width: 1)
                }
            }
        }
        .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .trailing)
        .animation(.easeOut(duration: 0.3), value: model.focus)
        .animation(.easeOut(duration: 0.3), value: model.path)
    }

    // MARK: - Panel selector （④Panel Switcher, right edge)

    private func selectorStrip() -> some View {
        VStack(spacing: 6) {
            switch model.currentTab {
            case .files:
                selectorButton(systemName: "folder.fill", label: "フォルダ",
                               selected: model.filesPanel == .folder) {
                    model.selectFilesPanel(.folder)
                }
                selectorButton(systemName: "star.fill", label: "お気に入り",
                               selected: model.filesPanel == .custom) {
                    model.selectFilesPanel(.custom)
                }
            case .memo:
                selectorButton(systemName: "note.text", label: "メモ",
                               selected: true) {}
            }
            Spacer()
        }
        .padding(.vertical, 8)
        .frame(width: LauncherModel.selectorWidth)
    }

    private func selectorButton(systemName: String, label: String, selected: Bool,
                                action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Image(systemName: systemName)
                .font(.system(size: 13))
                .frame(width: 24, height: 24)
                .background(selected ? Color.blue.opacity(0.32) : Color.clear)
                .clipShape(RoundedRectangle(cornerRadius: 6))
                .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .help(label)
    }

    // MARK: - Bottom tabs （③タブ）

    private func tabBar() -> some View {
        HStack(spacing: 8) {
            tabButton(.files, title: "フォルダ", systemName: "folder")
            tabButton(.memo, title: "メモ", systemName: "note.text")
            Spacer()
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 6)
    }

    private func tabButton(_ tab: LauncherModel.PanelTab, title: String, systemName: String) -> some View {
        let selected = model.currentTab == tab
        return Button {
            model.selectTab(tab)
        } label: {
            HStack(spacing: 4) {
                Image(systemName: systemName)
                    .font(.caption)
                Text(title)
                    .font(.caption)
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 4)
            .background(selected ? Color.blue.opacity(0.32) : Color.primary.opacity(0.06))
            .clipShape(Capsule())
            .contentShape(Capsule())
        }
        .buttonStyle(.plain)
    }

    // MARK: - Memo panel

    private func memoPanel() -> some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack {
                Text("メモ")
                    .font(.caption)
                    .fontWeight(.semibold)
                    .foregroundStyle(.secondary)
                Spacer()
                // Adds a folder inside the current one and starts
                // renaming it right away.
                Button {
                    let folder = model.addMemoFolder()
                    renamingFolderId = folder.id
                    renamingText = folder.name
                } label: {
                    Image(systemName: "folder.badge.plus")
                        .font(.caption)
                        .padding(4)
                }
                .buttonStyle(.plain)
                .help("フォルダを追加")
                // The "+" button adds a memo and puts its editor into
                // typing mode (user's chosen interaction: focus fires
                // when this button is pressed).
                Button {
                    model.addMemo()
                } label: {
                    Image(systemName: "plus")
                        .font(.caption)
                        .fontWeight(.semibold)
                        .padding(4)
                }
                .buttonStyle(.plain)
                .help("メモを追加")
            }
            .padding(.horizontal, 10)
            .padding(.top, 8)
            .padding(.bottom, 4)
            if let renamingId = renamingFolderId {
                renameFolderRow(renamingId)
            } else {
                memoBreadcrumbRow()
                memoChipRows()
            }
            ScrollView {
                VStack(spacing: 6) {
                    if model.visibleMemos.isEmpty {
                        Text("このフォルダにメモはありません。「＋」で追加できます。")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .padding(.top, 12)
                    }
                    ForEach(model.visibleMemos) { memo in
                        memoRow(memo)
                    }
                }
                .padding(.horizontal, 8)
                .padding(.bottom, 8)
            }
        }
        .frame(width: LauncherModel.memoPanelWidth)
    }

    /// Breadcrumb path to the current folder: 未整理 ＞ A ＞ B.
    /// Tapping a segment jumps back up to that level.
    @ViewBuilder
    private func memoBreadcrumbRow() -> some View {
        if model.selectedMemoFolderId != nil {
            HStack(spacing: 4) {
                Button("未整理") { model.selectedMemoFolderId = nil }
                    .buttonStyle(.plain)
                ForEach(model.memoBreadcrumb) { folder in
                    Text("＞")
                        .foregroundStyle(.secondary)
                    Button(folder.name) { model.selectedMemoFolderId = folder.id }
                        .buttonStyle(.plain)
                        .lineLimit(1)
                }
                Spacer()
            }
            .font(.caption2)
            .padding(.horizontal, 10)
            .padding(.bottom, 4)
        }
    }

    /// Folder chips: one row for the level the user is in, plus a
    /// second row with the selected folder's children when it has
    /// any. Folders live here — not in the Panel Switcher, whose
    /// 30pt strip cannot show readable names (user's design).
    @ViewBuilder
    private func memoChipRows() -> some View {
        if model.isDraggingMemo {
            // During a memo drag, every folder becomes a drop target,
            // labelled with its full path, so the destination can be
            // picked at any hierarchy level without navigating first.
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 6) {
                    folderChip(name: "未整理", folderId: nil)
                    ForEach(model.allFoldersWithPaths, id: \.folder.id) { entry in
                        folderChip(name: entry.folder.name, folderId: entry.folder.id, label: entry.path)
                    }
                }
                .padding(.horizontal, 8)
            }
            .padding(.bottom, 4)
        } else {
            memoChipRowsNormal()
        }
    }

    @ViewBuilder
    private func memoChipRowsNormal() -> some View {
        let levelParentId = model.selectedMemoFolder?.parentId
        let levelFolders = model.childFolders(of: levelParentId)
        if model.selectedMemoFolderId != nil || !levelFolders.isEmpty {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 6) {
                    if levelParentId == nil {
                        folderChip(name: "未整理", folderId: nil)
                    }
                    ForEach(levelFolders) { folder in
                        folderChip(name: folder.name, folderId: folder.id)
                    }
                }
                .padding(.horizontal, 8)
            }
            .padding(.bottom, 4)
        }
        if let selected = model.selectedMemoFolder {
            let children = model.childFolders(of: selected.id)
            if !children.isEmpty {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        ForEach(children) { folder in
                            folderChip(name: folder.name, folderId: folder.id)
                        }
                    }
                    .padding(.horizontal, 8)
                }
                .padding(.bottom, 4)
            }
        }
    }

    private func folderChip(name: String, folderId: UUID?, label: String? = nil) -> some View {
        let isSelected = model.selectedMemoFolderId == folderId
        let chipKey = folderId?.uuidString ?? "unfiled"
        let isDropTarget = dropTargetChipKey == chipKey
        return Text(label ?? name)
            .font(.caption)
            .lineLimit(1)
            .padding(.horizontal, 10)
            .padding(.vertical, 4)
            .background(
                Capsule().fill(isDropTarget ? Color.accentColor.opacity(0.55)
                               : isSelected ? Color.accentColor
                               : Color.primary.opacity(0.08)))
            .foregroundStyle(isSelected || isDropTarget ? Color.white : Color.primary)
            .overlay {
                // AppKit interaction layer: click selects, right-click
                // opens the menu, and a dragged memo dropped here moves
                // into this folder.
                MemoChipDropView(
                    onClick: { model.selectedMemoFolderId = folderId },
                    menuItems: chipMenuItems(name: name, folderId: folderId),
                    onDropMemo: { draggedId in
                        model.moveMemoToFolder(draggedId, folderId: folderId)
                    },
                    onHoverChange: { hovering in
                        dropTargetChipKey = hovering ? chipKey : nil
                    },
                    onSpringLoad: {
                        model.selectedMemoFolderId = folderId
                    })
            }
    }

    /// The insertion bar shown at the exact edge a reorder drop
    /// will use (above or below a memo row).
    private func insertionBar() -> some View {
        Capsule()
            .fill(Color.accentColor)
            .frame(height: 3)
            .padding(.horizontal, 4)
    }

    private func chipMenuItems(name: String, folderId: UUID?) -> [(title: String, action: () -> Void)] {
        guard let folderId else { return [] }
        return [
            (title: "名前を変える", action: {
                renamingFolderId = folderId
                renamingText = name
            }),
            (title: "フォルダを消す", action: {
                model.deleteMemoFolder(folderId)
            }),
        ]
    }

    /// Inline rename field shown in place of the chip rows.
    private func renameFolderRow(_ folderId: UUID) -> some View {
        HStack(spacing: 6) {
            TextField("フォルダ名", text: $renamingText)
                .textFieldStyle(.roundedBorder)
                .focused($renameFieldFocused)
                .onSubmit { commitFolderRename(folderId) }
            Button("決定") { commitFolderRename(folderId) }
                .buttonStyle(.borderedProminent)
                .controlSize(.small)
        }
        .padding(.horizontal, 8)
        .padding(.bottom, 6)
        .onAppear { renameFieldFocused = true }
    }

    private func commitFolderRename(_ folderId: UUID) {
        model.renameMemoFolder(folderId, name: renamingText)
        renamingFolderId = nil
    }

    /// One memo in the list: the title row always shows; the body
    /// editor appears underneath while expanded (accordion style).
    private func memoRow(_ memo: MemoItem) -> some View {
        let expanded = model.expandedMemoID == memo.id
        return VStack(alignment: .leading, spacing: 0) {
            // The header strip is the memo's drag handle: an AppKit
            // view (MemoDragSourceView) handles click = expand and
            // press-and-move = drag, like the file rows do.
            HStack(spacing: 6) {
                Image(systemName: expanded ? "chevron.down" : "chevron.right")
                    .font(.caption2)
                    .foregroundStyle(.secondary)
                Text(memo.title)
                    .lineLimit(1)
                Spacer()
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 7)
            .contentShape(Rectangle())
            .overlay {
                MemoDragSourceView(
                    memoId: memo.id,
                    dragText: memo.text,
                    onToggle: { model.expandedMemoID = expanded ? nil : memo.id },
                    onDropReorder: { draggedId, after in
                        if after {
                            model.moveMemo(draggedID: draggedId, after: memo.id)
                        } else {
                            model.moveMemo(draggedID: draggedId, before: memo.id)
                        }
                    },
                    onDropIndicatorChange: { after in
                        if let after {
                            dropIndicatorMemoId = memo.id
                            dropInsertAfter = after
                        } else if dropIndicatorMemoId == memo.id {
                            dropIndicatorMemoId = nil
                        }
                    },
                    onDragStateChange: { dragging in
                        model.isDraggingMemo = dragging
                    })
            }
            .overlay(alignment: .top) {
                if dropIndicatorMemoId == memo.id && !dropInsertAfter {
                    insertionBar()
                }
            }
            if expanded {
                MemoEditor(text: model.memoBinding(memo.id))
                    .frame(height: 150)
                    .padding(.horizontal, 4)
                HStack {
                    Spacer()
                    Button(role: .destructive) {
                        model.deleteMemo(memo.id)
                    } label: {
                        Text("削除")
                            .font(.caption)
                    }
                    .buttonStyle(.plain)
                    .padding(.horizontal, 8)
                    .padding(.bottom, 6)
                }
            }
        }
        .background(Color.primary.opacity(0.05))
        .clipShape(RoundedRectangle(cornerRadius: 8))
        .overlay(alignment: .bottom) {
            if dropIndicatorMemoId == memo.id && dropInsertAfter {
                insertionBar()
            }
        }
        // NOTE: no SwiftUI drag & drop anywhere in this app (its
        // sessions were left unconcluded on the user's machine in
        // the v1.1.0 custom-column work). Memo dragging runs on the
        // AppKit pasteboard foundation in MemoDrag.swift, like the
        // file panels' DragSourceView / DropTargetView pair.
    }

    private var displayColumns: [Int] {
        Array((0..<model.numCols).reversed())
    }

    // MARK: - カスタム panel (in the フォルダ tab, via the selector)

    private func customPanel() -> some View {
        let items = model.customLauncherItems()
        return VStack(alignment: .leading, spacing: 0) {
            HStack {
                Text("お気に入り")
                    .font(.caption)
                    .fontWeight(.semibold)
                    .foregroundStyle(.secondary)
                Spacer()
                Button {
                    model.addCustomViaPanel()
                } label: {
                    Image(systemName: "plus")
                        .font(.caption)
                }
                .buttonStyle(.plain)
                .help("アプリやファイルを追加")
            }
            .padding(.horizontal, 10)
            .padding(.top, 8)
            .padding(.bottom, 4)

            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    if items.isEmpty {
                        Text("アプリやファイルを\nここにドロップすると\n追加されます")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .padding(10)
                    }
                    ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                        customRow(item, index: index, count: items.count)
                    }
                }
                .padding(.vertical, 4)
            }
        }
        .frame(width: LauncherModel.customPanelWidth)
    }

    private func customRow(_ item: LauncherItem, index: Int, count: Int) -> some View {
        HStack(spacing: 6) {
            Image(nsImage: model.icon(for: item, size: 20))
            Text(item.name)
                .lineLimit(1)
                .truncationMode(.middle)
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 4)
        .contentShape(Rectangle())
        .background(selectedURL == item.url ? Color.blue.opacity(0.32) : Color.clear)
        .clipShape(RoundedRectangle(cornerRadius: 6))
        // Finder方式は通常の列と同じ。ドロップの受け取りは行単位では行わず、
        // パネルの余白へのドロップ（ショートカット登録）を DropTargetView が担う。
        .overlay {
            DragSourceView(
                url: item.url,
                onSingleClick: { selectedURL = item.url },
                onDoubleClick: {
                    NSWorkspace.shared.open(item.url)
                    onHide()
                },
                menuItems: customMenuItems(for: item, index: index, count: count),
                onDragEnded: { _ in model.refresh() }
            )
        }
    }

    private func customMenuItems(for item: LauncherItem, index: Int, count: Int) -> [(title: String, action: () -> Void)] {
        var items: [(title: String, action: () -> Void)] = [
            (title: "場所を開く", action: { NSWorkspace.shared.open(item.url.deletingLastPathComponent()) })
        ]
        if index > 0 {
            items.append((title: "上へ", action: { model.moveCustomItem(item, up: true) }))
        }
        if index < count - 1 {
            items.append((title: "下へ", action: { model.moveCustomItem(item, up: false) }))
        }
        items.append((title: "お気に入りから外す", action: { model.removeCustomItem(item) }))
        return items
    }

    @ViewBuilder
    private func columnView(_ col: Int) -> some View {
        Group {
            if model.isWide(col) {
                wideColumn(col)
                    .frame(width: LauncherModel.wideWidth)
            } else {
                stripColumn(col)
                    .frame(width: LauncherModel.stripWidth)
            }
        }
        .onHover { hovering in
            if hovering {
                hoverTask?.cancel()
                hoverTask = Task {
                    try? await Task.sleep(for: .milliseconds(200))
                    if !Task.isCancelled {
                        await MainActor.run {
                            // While any mouse button is held, a drag (ours or
                            // another app's, e.g. Finder's passing over the
                            // panel) is in progress. Rearranging columns
                            // mid-drag makes the layout jump around under the
                            // cursor, so only refocus on a plain hover.
                            if NSEvent.pressedMouseButtons == 0 {
                                model.setFocus(col)
                            }
                        }
                    }
                }
            }
        }
    }

    private func wideColumn(_ col: Int) -> some View {
        let items = model.items(forColumn: col)
        return ScrollView {
            LazyVStack(alignment: .leading, spacing: 0) {
                if items.isEmpty {
                    Text("空です")
                        .foregroundStyle(.secondary)
                        .padding(10)
                }
                ForEach(items) { item in
                    row(item, col: col)
                }
            }
            .padding(.vertical, 4)
        }
    }

    private func row(_ item: LauncherItem, col: Int) -> some View {
        HStack(spacing: 6) {
            Image(nsImage: model.icon(for: item, size: 20))
            Text(item.name)
                .lineLimit(1)
                .truncationMode(.middle)
            Spacer(minLength: 0)
            if item.isDirectory {
                Image(systemName: "chevron.right")
                    .font(.caption2)
                    .foregroundStyle(.secondary)
            }
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 4)
        .contentShape(Rectangle())
        .background(rowBackground(item, col: col))
        .clipShape(RoundedRectangle(cornerRadius: 6))
        // Finder方式: クリック=選択、ダブルクリック=開く、押して動かす=ドラッグ。
        // 処理は AppKit の DragSourceView が担う（SwiftUI のドラッグ系は使わない）。
        .overlay {
            DragSourceView(
                url: item.url,
                onSingleClick: { selectedURL = item.url },
                onDoubleClick: { activate(item, col: col, fromStrip: false) },
                menuItems: menuItems(for: item, col: col),
                dropFolder: dropDestination(for: item, col: col),
                onDropMove: { urls in
                    if let dest = dropDestination(for: item, col: col) {
                        model.moveItems(urls, into: dest)
                        // Refresh on the receive side too: in testing, the
                        // destination folder's column kept showing its old
                        // listing (e.g. "空です") after a successful drop,
                        // so don't rely on moveItems' own refresh alone.
                        model.refresh()
                    }
                },
                onDragEnded: { _ in model.refresh() }
            )
        }
    }

    private func stripColumn(_ col: Int) -> some View {
        let items = model.items(forColumn: col)
        return ScrollView {
            LazyVStack(spacing: 4) {
                ForEach(items) { item in
                    tile(item, col: col)
                }
            }
            .padding(.vertical, 4)
            .frame(maxWidth: .infinity)
        }
    }

    private func tile(_ item: LauncherItem, col: Int) -> some View {
        Image(nsImage: model.icon(for: item, size: 32))
            .frame(width: 40, height: 40)
            .background(model.isOpenChild(item, inColumn: col) ? Color.blue.opacity(0.3) : Color.clear)
            .clipShape(RoundedRectangle(cornerRadius: 8))
            .contentShape(Rectangle())
            .help(item.name)
            .overlay {
                DragSourceView(
                    url: item.url,
                    onSingleClick: { activate(item, col: col, fromStrip: true) },
                    menuItems: menuItems(for: item, col: col),
                    dropFolder: dropDestination(for: item, col: col),
                    onDropMove: { urls in
                        if let dest = dropDestination(for: item, col: col) {
                            model.moveItems(urls, into: dest)
                            // Same receive-side refresh as the wide rows.
                            model.refresh()
                        }
                    },
                    onDragEnded: { _ in model.refresh() }
                )
            }
    }

    /// Dropping on a folder lands inside it; dropping on a file lands in the
    /// folder that contains it. (Column 0 lists roots, which are all folders.)
    private func dropDestination(for item: LauncherItem, col: Int) -> URL? {
        if item.isDirectory { return item.url }
        return col > 0 ? model.path[col - 1] : nil
    }

    private func rowBackground(_ item: LauncherItem, col: Int) -> Color {
        if selectedURL == item.url { return Color.blue.opacity(0.32) }
        if model.isOpenChild(item, inColumn: col) { return Color.blue.opacity(0.18) }
        return Color.clear
    }

    private func activate(_ item: LauncherItem, col: Int, fromStrip: Bool) {
        if item.isDirectory {
            if fromStrip {
                model.toggleFolder(item, inColumn: col)
            } else {
                model.openFolder(item, inColumn: col)
            }
        } else {
            NSWorkspace.shared.open(item.url)
            onHide()
        }
    }

    private func menuItems(for item: LauncherItem, col: Int) -> [(title: String, action: () -> Void)] {
        var items: [(title: String, action: () -> Void)] = [
            (title: "場所を開く", action: { NSWorkspace.shared.open(item.url.deletingLastPathComponent()) })
        ]
        if col == 0 {
            items.append((title: "このフォルダを一覧から外す", action: { model.removeRoot(item) }))
        }
        return items
    }
}
