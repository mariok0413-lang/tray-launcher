import AppKit
import SwiftUI

struct PanelView: View {
    @ObservedObject var model: LauncherModel
    @ObservedObject var reviews: ReviewDesk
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
    /// Folder whose deletion is waiting for the user's confirmation
    /// (the dialog names how many memos will go with it).
    @State private var folderPendingDeletion: MemoFolder?
    /// Search panel state: the query text and the field's focus.
    @State private var searchQuery: String = ""
    @FocusState private var searchFieldFocused: Bool
    /// Memo title field (v1.10.0): the memo just added with "+", whose
    /// title field takes the keyboard focus before the body editor.
    @State private var freshMemoId: UUID?
    /// Clears the model's search-jump highlight once its fade has
    /// finished (see the onChange below).
    @State private var highlightClearTask: Task<Void, Never>?
    /// リンク panel state: the selected row (the one showing its
    /// inline editor) and the link just added with "+" whose name
    /// field takes the focus (via PanelTextField's focusOnAppear).
    @State private var selectedLinkId: UUID?
    @State private var freshLinkId: UUID?

    var body: some View {
        VStack(spacing: 0) {
            ReviewNotice(desk: reviews) { model.selectPanel(.review) }
            HStack(spacing: 0) {
                content
                Rectangle()
                    .fill(Color.primary.opacity(0.08))
                    .frame(width: 1)
                selectorStrip()
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .trailing)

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
        // A search result for a file was tapped: apply the model's
        // pending selection to the local row selection.
        .onChange(of: model.pendingSelectionURL) { _, newValue in
            if let newValue {
                selectedURL = newValue
                model.pendingSelectionURL = nil
            }
        }
        .onChange(of: model.activePanel) { _, _ in reviews.clearMessage() }
        // A search jump lit a row: once the fade (1.3 s) is over,
        // clear the model's highlight so a later re-render or panel
        // switch cannot flash the same row again. A newer jump
        // replaces the fire date, which restarts this countdown.
        .onChange(of: model.highlightFireDate) { _, fireDate in
            highlightClearTask?.cancel()
            guard let fireDate else { return }
            highlightClearTask = Task {
                try? await Task.sleep(for: .milliseconds(1600))
                if !Task.isCancelled {
                    await MainActor.run {
                        if model.highlightFireDate == fireDate {
                            model.clearHighlight()
                        }
                    }
                }
            }
        }
        // NOTE: ファイルドロップの受け取りは AppKit 側（各行の DragView と DropTargetView）が担う。
        // ここで .onDrop を付けると NSHostingView がドラッグ先に割り込み、
        // ドロップしても何も起きなくなるため付けないこと。
    }

    // MARK: - Panel registry

    /// Every panel the Panel Switcher can show, in switcher order.
    /// Adding a panel here adds its switcher button, its content
    /// view, and — when it has a searchProvider — its coverage in
    /// the search panel, all in one step (user's design,
    /// 2026-12-06).
    private var panelDefinitions: [PanelDefinition] {
        [
            PanelDefinition(
                panel: .folder, systemImage: "folder.fill", label: "フォルダ",
                sourceImage: "folder",
                makeContent: { AnyView(self.folderContent) },
                searchProvider: { self.model.folderSearchResults(for: $0) }),
            PanelDefinition(
                panel: .favorites, systemImage: "star.fill", label: "お気に入り",
                sourceImage: "star",
                makeContent: { AnyView(self.customPanel()) },
                searchProvider: { self.model.favoritesSearchResults(for: $0) }),
            PanelDefinition(
                panel: .memo, systemImage: "note.text", label: "メモ",
                sourceImage: "note.text",
                makeContent: { AnyView(self.memoPanel()) },
                searchProvider: { self.model.memoSearchResults(for: $0) }),
            PanelDefinition(
                panel: .link, systemImage: "link", label: "リンク",
                sourceImage: "link",
                makeContent: { AnyView(self.linkPanel()) },
                searchProvider: nil),
            PanelDefinition(
                panel: .search, systemImage: "magnifyingglass", label: "検索",
                sourceImage: "magnifyingglass",
                makeContent: { AnyView(self.searchPanel()) },
                searchProvider: nil),
            PanelDefinition(
                panel: .review, systemImage: "text.bubble", label: "レビュー",
                sourceImage: "text.bubble",
                makeContent: { AnyView(ReviewPanel(desk: self.reviews)) },
                searchProvider: nil),
        ]
    }

    // MARK: - Content switching （①パネル）

    private var content: some View {
        // The active panel's view comes from the registry, so a
        // panel added there appears here with no further wiring.
        panelDefinitions.first(where: { $0.panel == model.activePanel })?.makeContent()
            ?? AnyView(EmptyView())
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
            // One button per registered panel, generated from the
            // registry — a new panel appears here automatically.
            // レビュー sits apart from the working panels, at the bottom.
            ForEach(panelDefinitions) { definition in
                if definition.panel == .review { Spacer() }
                selectorButton(systemName: definition.systemImage, label: definition.label,
                               selected: model.activePanel == definition.panel) {
                    model.selectPanel(definition.panel)
                }
            }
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

    // MARK: - Memo panel

    private func memoPanel() -> some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 0) {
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
                        .headerHitArea()
                }
                .buttonStyle(.plain)
                .help("フォルダを追加")
                // The "+" button adds a memo and puts its title field
                // into typing mode (v1.10.0: title first, then Enter
                // moves into the body editor).
                Button {
                    model.addMemo()
                    freshMemoId = model.expandedMemoID
                } label: {
                    Image(systemName: "plus")
                        .font(.caption)
                        .fontWeight(.semibold)
                        .headerHitArea()
                }
                .buttonStyle(.plain)
                .help("メモを追加")
            }
            .padding(.leading, 10)
            .padding(.trailing, 6)
            .padding(.top, 6)
            .padding(.bottom, 2)
            if let renamingId = renamingFolderId {
                renameFolderRow(renamingId)
            } else {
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
        // Deleting a folder deletes its memos too, so always confirm
        // first and name the count, the way other apps do.
        .confirmationDialog(
            "フォルダを削除しますか？",
            isPresented: Binding(
                get: { folderPendingDeletion != nil },
                set: { if !$0 { folderPendingDeletion = nil } }),
            presenting: folderPendingDeletion
        ) { folder in
            Button("削除する", role: .destructive) {
                model.deleteMemoFolder(folder.id)
            }
            Button("キャンセル", role: .cancel) {}
        } message: { folder in
            let count = model.memos.filter { $0.folderId == folder.id }.count
            if count > 0 {
                Text("「\(folder.name)」と、中のメモ\(count)件も一緒に削除されます。元に戻せません。")
            } else {
                Text("「\(folder.name)」を削除します。")
            }
        }
    }

    /// Folder chips: a single row — 未整理 plus every folder.
    /// Folders are single-level (user's call: grouping memos by
    /// purpose is enough; subfolders made navigation confusing), so
    /// every destination is always one tap — or one drop — away.
    /// Folders live here, not in the Panel Switcher, whose 30pt
    /// strip cannot show readable names (user's design).
    @ViewBuilder
    private func memoChipRows() -> some View {
        if !model.memoFolders.isEmpty {
            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 6) {
                    folderChip(name: "未整理", folderId: nil)
                    ForEach(model.memoFolders) { folder in
                        folderChip(name: folder.name, folderId: folder.id)
                    }
                }
                .padding(.horizontal, 8)
            }
            .padding(.bottom, 4)
        }
    }

    private func folderChip(name: String, folderId: UUID?) -> some View {
        let isSelected = model.selectedMemoFolderId == folderId
        let chipKey = folderId?.uuidString ?? "unfiled"
        let isDropTarget = dropTargetChipKey == chipKey
        // A folder icon on folder chips (and a tray icon on 未整理)
        // so the row reads as "folders" at a glance (user's point).
        return HStack(spacing: 4) {
            Image(systemName: folderId == nil ? "tray.full" : "folder.fill")
                .font(.caption2)
            Text(name)
                .font(.caption)
                .lineLimit(1)
        }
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
                folderPendingDeletion = model.memoFolders.first { $0.id == folderId }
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
                    onToggle: {
                        // Any manual toggle ends the "fresh memo"
                        // title-first focus mode.
                        freshMemoId = nil
                        model.expandedMemoID = expanded ? nil : memo.id
                    },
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
                    })
            }
            .overlay(alignment: .top) {
                if dropIndicatorMemoId == memo.id && !dropInsertAfter {
                    insertionBar()
                }
            }
            if expanded {
                // Title field (v1.10.0): edits the memo's first line;
                // the body editor below edits the rest. Enter in the
                // title field moves the caret into the body, and so
                // does Tab (v1.11.1: AppKit field, see MemoTitleField).
                MemoTitleField(text: model.memoTitleBinding(memo.id),
                               focusOnAppear: freshMemoId == memo.id)
                    .padding(.horizontal, 10)
                    .padding(.top, 6)
                    .padding(.bottom, 4)
                Divider()
                    .padding(.horizontal, 8)
                MemoEditor(text: model.memoBodyBinding(memo.id),
                           autoFocusOnAppear: freshMemoId != memo.id)
                    .frame(height: 120)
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
        .background(flashingBackground(base: Color.primary.opacity(0.05),
                                       key: LauncherModel.memoHighlightKey(memo.id)))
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

    // MARK: - Search-jump highlight

    /// A row's background with the search-jump flash layered over
    /// the row's normal background color. Only the row whose key
    /// matches the model's current highlight receives a fire date;
    /// every other row gets nil and never flashes.
    private func flashingBackground(base: Color, key: String) -> some View {
        ZStack {
            base
            HighlightFlash(fireDate: model.highlightKey == key ? model.highlightFireDate : nil)
        }
    }

    // MARK: - Search panel

    private struct SearchGroup: Identifiable {
        let definition: PanelDefinition
        let items: [SearchResultItem]
        var id: String { definition.id }
    }

    /// Results grouped by source panel, in display order: メモ
    /// first (the main use case — finding one memo among many),
    /// then お気に入り, then フォルダ. The providers come from
    /// the registry, so a future panel joins the search by adding
    /// its definition (and itself to this order).
    private func searchGroups() -> [SearchGroup] {
        let query = searchQuery.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !query.isEmpty else { return [] }
        let order: [LauncherModel.ActivePanel] = [.memo, .favorites, .folder]
        return order.compactMap { panel in
            guard let definition = panelDefinitions.first(where: { $0.panel == panel })
            else { return nil }
            // searchResults stamps each hit with the panel's
            // sourceImage, so rows carry their source badge.
            let items = definition.searchResults(for: query)
            return items.isEmpty ? nil : SearchGroup(definition: definition, items: items)
        }
    }

    private func searchPanel() -> some View {
        let groups = searchGroups()
        let query = searchQuery.trimmingCharacters(in: .whitespacesAndNewlines)
        return VStack(alignment: .leading, spacing: 0) {
            HStack {
                Text("検索")
                    .font(.caption)
                    .fontWeight(.semibold)
                    .foregroundStyle(.secondary)
                Spacer()
            }
            .padding(.horizontal, 10)
            .padding(.top, 8)
            .padding(.bottom, 4)
            TextField("メモ・お気に入り・ファイルを検索", text: $searchQuery)
                .textFieldStyle(.roundedBorder)
                .focused($searchFieldFocused)
                .padding(.horizontal, 8)
                .padding(.bottom, 6)
            ScrollView {
                VStack(alignment: .leading, spacing: 10) {
                    if query.isEmpty {
                        Text("探したい言葉を入力すると、メモ・お気に入り・フォルダの中身から探します。")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .padding(.top, 12)
                    } else if groups.isEmpty {
                        Text("「\(searchQuery)」に一致するものはありませんでした。")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .padding(.top, 12)
                    }
                    ForEach(groups) { group in
                        VStack(alignment: .leading, spacing: 4) {
                            Text(group.definition.label)
                                .font(.caption)
                                .fontWeight(.semibold)
                                .foregroundStyle(.secondary)
                            ForEach(group.items) { item in
                                searchResultRow(item)
                            }
                        }
                    }
                }
                .padding(.horizontal, 8)
                .padding(.bottom, 8)
            }
        }
        .frame(width: LauncherModel.searchPanelWidth)
        // Same focus pattern as the folder rename field (proven on
        // the user's machine): grab the field when the panel opens.
        .onAppear { searchFieldFocused = true }
    }

    private func searchResultRow(_ item: SearchResultItem) -> some View {
        Button {
            item.activate()
        } label: {
            HStack(spacing: 6) {
                if let fileURL = item.fileURL {
                    Image(nsImage: model.icon(for: LauncherItem(url: fileURL, isDirectory: item.isDirectory), size: 20))
                } else {
                    Image(systemName: item.systemImage)
                        .font(.system(size: 13))
                        .frame(width: 20, height: 20)
                        .foregroundStyle(.secondary)
                }
                VStack(alignment: .leading, spacing: 1) {
                    Text(item.title)
                        .lineLimit(1)
                        .truncationMode(.middle)
                    if let subtitle = item.subtitle {
                        Text(subtitle)
                            .font(.caption2)
                            .foregroundStyle(.secondary)
                            .lineLimit(1)
                            .truncationMode(.middle)
                    }
                }
                Spacer(minLength: 0)
                if !item.sourceImage.isEmpty {
                    // Source badge: which panel this hit came
                    // from. Small and at the trailing edge, so
                    // it never reads as the item's own icon
                    // (leading) and the title layout is stable
                    // whether a badge is present or not.
                    Image(systemName: item.sourceImage)
                        .font(.system(size: 10))
                        .foregroundStyle(.secondary)
                        .frame(width: 14, height: 14)
                }
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 5)
            .contentShape(Rectangle())
            .background(Color.primary.opacity(0.05))
            .clipShape(RoundedRectangle(cornerRadius: 6))
        }
        .buttonStyle(.plain)
    }

    // MARK: - リンク panel

    private func linkPanel() -> some View {
        VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 0) {
                Text("リンク")
                    .font(.caption)
                    .fontWeight(.semibold)
                    .foregroundStyle(.secondary)
                Spacer()
                // The "+" button adds an empty link at the top and
                // puts its name field into typing mode.
                Button {
                    let item = model.addLink()
                    selectedLinkId = item.id
                    freshLinkId = item.id
                } label: {
                    Image(systemName: "plus")
                        .font(.caption)
                        .fontWeight(.semibold)
                        .headerHitArea()
                }
                .buttonStyle(.plain)
                .help("リンクを追加")
            }
            .padding(.leading, 10)
            .padding(.trailing, 6)
            .padding(.top, 6)
            .padding(.bottom, 2)
            ScrollView {
                VStack(spacing: 6) {
                    if model.links.isEmpty {
                        Text("リンクはまだありません。「＋」で追加できます。")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .padding(.top, 12)
                    }
                    ForEach(model.links) { link in
                        linkRow(link)
                    }
                }
                .padding(.horizontal, 8)
                .padding(.bottom, 8)
            }
        }
        .frame(width: LauncherModel.linkPanelWidth)
    }

    /// One bookmark: the name and URL (and the tag, when set)
    /// always show; the selected row also shows the inline
    /// editor. Click = select, double-click = open in the
    /// browser — the same Finder-style rule as the file rows.
    /// Tap gestures only: no dragging in this panel, and no
    /// SwiftUI drag & drop anywhere in this app (see memoRow).
    private func linkRow(_ link: LinkItem) -> some View {
        let selected = selectedLinkId == link.id
        return VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 6) {
                Image(systemName: "link")
                    .font(.caption)
                    .foregroundStyle(.secondary)
                VStack(alignment: .leading, spacing: 1) {
                    Text(link.name.isEmpty ? "（名前なし）" : link.name)
                        .lineLimit(1)
                    Text(link.url.isEmpty ? "（URLなし）" : link.url)
                        .font(.caption2)
                        .foregroundStyle(.secondary)
                        .lineLimit(1)
                        .truncationMode(.middle)
                }
                Spacer(minLength: 0)
                if !link.tag.isEmpty {
                    Text(link.tag)
                        .font(.caption2)
                        .lineLimit(1)
                        .padding(.horizontal, 6)
                        .padding(.vertical, 2)
                        .background(Capsule().fill(Color.primary.opacity(0.10)))
                }
            }
            .padding(.horizontal, 8)
            .padding(.vertical, 7)
            .contentShape(Rectangle())
            // The double-click gesture is attached first so the
            // single click waits for it to fail — click selects,
            // double-click opens, like the file rows.
            .onTapGesture(count: 2) {
                model.openLink(link)
                onHide()
            }
            .onTapGesture {
                // Any manual tap ends the "fresh link" focus mode.
                freshLinkId = nil
                selectedLinkId = selected ? nil : link.id
            }
            if selected {
                linkEditor(link)
            }
        }
        .background(selected ? Color.blue.opacity(0.25) : Color.primary.opacity(0.05))
        .clipShape(RoundedRectangle(cornerRadius: 8))
    }

    /// The selected row's inline editor: 名前 / URL / タグ fields
    /// bound straight into the model (every change saves), plus
    /// open and delete buttons. The fields are AppKit
    /// PanelTextFields (v1.11.1) so Tab walks 名前 → URL → タグ
    /// and Shift+Tab walks back — the app-wide rule for panels
    /// with several fields; the chain cycles at both ends.
    private func linkEditor(_ link: LinkItem) -> some View {
        let chain = "link-\(link.id.uuidString)"
        return VStack(alignment: .leading, spacing: 6) {
            PanelTextField(text: model.linkBinding(link.id, keyPath: \.name),
                           placeholder: "名前",
                           focusID: "\(chain)-name",
                           nextID: "\(chain)-url",
                           previousID: "\(chain)-tag",
                           focusOnAppear: freshLinkId == link.id)
            PanelTextField(text: model.linkBinding(link.id, keyPath: \.url),
                           placeholder: "URL",
                           focusID: "\(chain)-url",
                           nextID: "\(chain)-tag",
                           previousID: "\(chain)-name")
            PanelTextField(text: model.linkBinding(link.id, keyPath: \.tag),
                           placeholder: "タグ（任意）",
                           focusID: "\(chain)-tag",
                           nextID: "\(chain)-name",
                           previousID: "\(chain)-url")
            HStack {
                Button("ブラウザで開く") {
                    model.openLink(link)
                    onHide()
                }
                .buttonStyle(.plain)
                Spacer()
                Button(role: .destructive) {
                    model.deleteLink(link.id)
                    if selectedLinkId == link.id { selectedLinkId = nil }
                    if freshLinkId == link.id { freshLinkId = nil }
                } label: {
                    Text("削除")
                        .font(.caption)
                }
                .buttonStyle(.plain)
            }
        }
        .padding(.horizontal, 8)
        .padding(.bottom, 8)
    }

    private var displayColumns: [Int] {
        Array((0..<model.numCols).reversed())
    }

    // MARK: - お気に入り panel

    private func customPanel() -> some View {
        let items = model.customLauncherItems()
        return VStack(alignment: .leading, spacing: 0) {
            HStack(spacing: 0) {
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
                        .headerHitArea()
                }
                .buttonStyle(.plain)
                .help("アプリやファイルを追加")
            }
            .padding(.leading, 10)
            .padding(.trailing, 6)
            .padding(.top, 6)
            .padding(.bottom, 2)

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
        .background(flashingBackground(base: selectedURL == item.url ? Color.blue.opacity(0.32) : Color.clear,
                                       key: LauncherModel.fileHighlightKey(item.url)))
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
        .background(flashingBackground(base: rowBackground(item, col: col),
                                       key: LauncherModel.fileHighlightKey(item.url)))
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

/// The brief accent flash on the row a search-result jump landed
/// on: an accent fill that starts clearly visible and fades to
/// nothing over about 1.3 seconds. `fireDate` is non-nil only
/// while this row is the jump target. The fade starts when the
/// view appears with a fire date it has not shown yet, or when
/// the fire date changes while the view is on screen (a second
/// jump to the same row) — a plain re-render never restarts it,
/// and PanelView clears the model's highlight after the fade, so
/// leaving and returning later cannot replay it either.
private struct HighlightFlash: View {
    let fireDate: Date?
    @State private var opacity: Double = 0
    @State private var shownFireDate: Date?

    var body: some View {
        Color.accentColor
            .opacity(opacity)
            .allowsHitTesting(false)
            .onAppear { startIfNeeded() }
            .onChange(of: fireDate) { _, _ in startIfNeeded() }
    }

    private func startIfNeeded() {
        guard let fireDate, shownFireDate != fireDate else { return }
        shownFireDate = fireDate
        opacity = 0.45
        withAnimation(.easeOut(duration: 1.3)) {
            opacity = 0
        }
    }
}

private extension View {
    /// The clickable area of a panel header button. A plain-style button
    /// only reacts on the drawn strokes of its symbol, which made "+"
    /// easy to miss. The areas sit side by side without overlapping, so
    /// a neighbouring button never loses clicks to this one.
    func headerHitArea() -> some View {
        frame(width: 26, height: 24).contentShape(Rectangle())
    }
}
