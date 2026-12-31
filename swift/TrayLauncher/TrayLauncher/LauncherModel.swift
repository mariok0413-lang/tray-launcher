import AppKit
import Combine
import SwiftUI

struct LauncherItem: Identifiable {
    let url: URL
    let isDirectory: Bool
    var id: String { url.path }
    var name: String { url.lastPathComponent }
}

/// One memo in the メモ tab. The title shown in the list is the first
/// line of the text; the rest is the body, revealed by expanding the
/// row (accordion style, as the user sketched: メモ１ → 本文).
struct MemoItem: Codable, Identifiable, Equatable {
    var id: UUID
    var text: String
    /// Folder this memo belongs to; nil means 未整理 (unfiled).
    /// Optional so memos saved by v1.3.0 (no folder concept) decode
    /// unchanged and land in 未整理.
    var folderId: UUID? = nil
    var title: String {
        let firstLine = text.split(separator: "\n", maxSplits: 1).first.map(String.init) ?? ""
        let trimmed = firstLine.trimmingCharacters(in: .whitespaces)
        return trimmed.isEmpty ? "無題のメモ" : trimmed
    }
    /// Everything after the first line. Computed only, so the saved
    /// JSON format is unchanged. Used by the search panel, which
    /// matches against the body as well as the title.
    var body: String {
        guard let newline = text.firstIndex(of: "\n") else { return "" }
        return String(text[text.index(after: newline)...])
    }
}

/// A folder grouping memos in the メモ tab. Single-level only
/// (user's call, 2026-12-05: grouping by purpose is enough for a
/// quick-memo panel; subfolders made navigation confusing). The
/// parentId field remains in the data for compatibility and is
/// always nil. Shown as chips at the top of the memo panel —
/// deliberately NOT in the right-edge Panel Switcher, whose 30pt
/// strip cannot fit readable names (user's call).
struct MemoFolder: Codable, Identifiable, Equatable {
    var id: UUID
    var name: String
    var parentId: UUID? = nil
}

/// One bookmark in the リンク panel (v1.11.0): a name, the URL
/// string as typed (opened in the default browser on
/// double-click), and a free-form tag shown next to the name —
/// empty means no tag. Saved as JSON in UserDefaults, the same
/// way memos are.
struct LinkItem: Codable, Identifiable, Equatable {
    var id: UUID
    var name: String
    var url: String
    var tag: String
}

final class LauncherModel: ObservableObject {
    @Published var roots: [URL] = []
    @Published var path: [URL] = []
    @Published var focus: Int = 0
    /// User-curated shortcuts shown in the fixed カスタム column (far left).
    /// The list holds plain file URLs; removing an entry never touches the file.
    @Published var customItems: [URL] = []

    /// The panel currently shown, switched by the right-edge
    /// Panel Switcher. There used to be a second layer — bottom
    /// tabs grouping the panels — but with only three panels the
    /// tabs duplicated the switcher, so the user removed them
    /// (2026-12-05); grouping can return when panels multiply.
    /// The raw values are persisted in UserDefaults, so existing
    /// cases must keep their raw values; new panels append.
    /// .search is the cross-panel search panel (user's call,
    /// 2026-12-06: one dedicated search panel instead of a search
    /// field inside every panel).
    enum ActivePanel: String { case folder, favorites, memo, search, link, review }
    @Published var activePanel: ActivePanel = .folder
    /// Memos shown in the メモ tab as a title list; each expands in
    /// place to reveal its body editor. Saved on every edit.
    @Published var memos: [MemoItem] = [] {
        didSet {
            if let data = try? JSONEncoder().encode(memos) {
                UserDefaults.standard.set(data, forKey: "memos")
            }
        }
    }
    /// The memo currently expanded in the list (one at a time).
    @Published var expandedMemoID: UUID?
    /// Memo folders (nestable). Saved on every edit.
    @Published var memoFolders: [MemoFolder] = [] {
        didSet {
            if let data = try? JSONEncoder().encode(memoFolders) {
                UserDefaults.standard.set(data, forKey: "memoFolders")
            }
        }
    }
    /// The folder whose memos the panel shows; nil = 未整理.
    @Published var selectedMemoFolderId: UUID? {
        didSet {
            if let id = selectedMemoFolderId {
                UserDefaults.standard.set(id.uuidString, forKey: "selectedMemoFolderId")
            } else {
                UserDefaults.standard.removeObject(forKey: "selectedMemoFolderId")
            }
        }
    }

    /// Bookmarks shown in the リンク panel. Saved on every edit.
    @Published var links: [LinkItem] = [] {
        didSet {
            if let data = try? JSONEncoder().encode(links) {
                UserDefaults.standard.set(data, forKey: "links")
            }
        }
    }

    /// Set by the search panel when a file result is tapped.
    /// PanelView watches this and applies it to its local row
    /// selection, then clears it. Kept on the model because the
    /// selection state itself lives in the view.
    @Published var pendingSelectionURL: URL?

    /// The row a search-result jump landed on, lit briefly so the
    /// user can spot where they arrived (user's request, 2026-12-06:
    /// the blue selection alone was easy to miss in the moment).
    /// Set only by the search navigation helpers below — ordinary
    /// selection and expansion never light a row. The key is
    /// "memo:<uuid>" for a memo row, "file:<path>" for a file row.
    @Published var highlightKey: String?
    /// When the current highlight was fired. Rows start their fade
    /// only for a fire date they have not shown yet, so a plain
    /// re-render never restarts the flash; PanelView clears both
    /// properties once the fade has finished.
    @Published var highlightFireDate: Date?

    static func memoHighlightKey(_ id: UUID) -> String { "memo:\(id.uuidString)" }
    static func fileHighlightKey(_ url: URL) -> String { "file:\(url.path)" }

    private func flashHighlight(key: String) {
        highlightKey = key
        highlightFireDate = Date()
    }

    func clearHighlight() {
        highlightKey = nil
        highlightFireDate = nil
    }

    /// Width of the right-edge panel selector strip.
    static let selectorWidth: CGFloat = 30
    static let customPanelWidth: CGFloat = 300
    static let memoPanelWidth: CGFloat = 300
    static let searchPanelWidth: CGFloat = 300
    static let linkPanelWidth: CGFloat = 300
    static let reviewPanelWidth: CGFloat = 300

    private var iconCache: [String: NSImage] = [:]
    private var contentsCache: [String: [LauncherItem]] = [:]

    static let wideWidth: CGFloat = 210
    static let stripWidth: CGFloat = 54

    init() {
        if let saved = UserDefaults.standard.array(forKey: "roots") as? [String], !saved.isEmpty {
            roots = saved.map { URL(fileURLWithPath: $0) }
        } else {
            let fm = FileManager.default
            let dirs: [FileManager.SearchPathDirectory] = [
                .desktopDirectory, .documentDirectory, .downloadsDirectory,
                .picturesDirectory, .musicDirectory, .moviesDirectory,
            ]
            roots = dirs.compactMap { fm.urls(for: $0, in: .userDomainMask).first }
        }
        if let savedCustom = UserDefaults.standard.array(forKey: "customItems") as? [String] {
            customItems = savedCustom.map { URL(fileURLWithPath: $0) }
        }
        if let p = UserDefaults.standard.string(forKey: "activePanel"),
           let panel = ActivePanel(rawValue: p) {
            activePanel = panel
        } else if UserDefaults.standard.string(forKey: "currentTab") == "memo" {
            // Migrate the pre-v1.7.0 two-layer selection (bottom tab
            // + files panel) into the single switcher selection.
            activePanel = .memo
        } else if UserDefaults.standard.string(forKey: "filesPanel") == "custom" {
            activePanel = .favorites
        }
        if let data = UserDefaults.standard.data(forKey: "memos"),
           let decoded = try? JSONDecoder().decode([MemoItem].self, from: data) {
            memos = decoded
        } else if let legacy = UserDefaults.standard.string(forKey: "memoText"),
                  !legacy.isEmpty {
            // Migrate the single v1.2.0 memo into the list.
            memos = [MemoItem(id: UUID(), text: legacy)]
        }
        if let data = UserDefaults.standard.data(forKey: "memoFolders"),
           let decoded = try? JSONDecoder().decode([MemoFolder].self, from: data) {
            memoFolders = decoded
            // Folders are single-level (user's call, 2026-12-05: a
            // quick-memo panel does not need subfolders). Flatten
            // any nested folders left over from the nested builds —
            // folders and their memos are kept, just re-parented to
            // the top level.
            if memoFolders.contains(where: { $0.parentId != nil }) {
                for i in memoFolders.indices { memoFolders[i].parentId = nil }
                if let data = try? JSONEncoder().encode(memoFolders) {
                    UserDefaults.standard.set(data, forKey: "memoFolders")
                }
            }
        }
        if let s = UserDefaults.standard.string(forKey: "selectedMemoFolderId"),
           let id = UUID(uuidString: s),
           memoFolders.contains(where: { $0.id == id }) {
            selectedMemoFolderId = id
        }
        if let data = UserDefaults.standard.data(forKey: "links"),
           let decoded = try? JSONDecoder().decode([LinkItem].self, from: data) {
            links = decoded
        }
    }

    // MARK: - Memos

    func memoBinding(_ id: UUID) -> Binding<String> {
        Binding(
            get: { self.memos.first(where: { $0.id == id })?.text ?? "" },
            set: { newValue in
                guard let i = self.memos.firstIndex(where: { $0.id == id }) else { return }
                self.memos[i].text = newValue
            })
    }

    /// The memo's raw first line (no 無題のメモ fallback), edited in
    /// the dedicated title field above the body editor (v1.10.0, the
    /// feature-vote fallback pick). Storage stays a single `text`:
    /// the title field and the body editor each edit their slice and
    /// recombine, so older saves and the search provider's title/body
    /// split keep working unchanged.
    private func firstLine(of text: String) -> String {
        text.split(separator: "\n", maxSplits: 1,
                   omittingEmptySubsequences: false).first.map(String.init) ?? ""
    }

    func memoTitleBinding(_ id: UUID) -> Binding<String> {
        Binding(
            get: {
                guard let memo = self.memos.first(where: { $0.id == id }) else { return "" }
                return self.firstLine(of: memo.text)
            },
            set: { newValue in
                guard let i = self.memos.firstIndex(where: { $0.id == id }) else { return }
                // A pasted newline would corrupt the title/body split;
                // keep only the first line of whatever was entered.
                let line = self.firstLine(of: newValue)
                let body = self.memos[i].body
                self.memos[i].text = body.isEmpty ? line : line + "\n" + body
            })
    }

    func memoBodyBinding(_ id: UUID) -> Binding<String> {
        Binding(
            get: { self.memos.first(where: { $0.id == id })?.body ?? "" },
            set: { newValue in
                guard let i = self.memos.firstIndex(where: { $0.id == id }) else { return }
                let line = self.firstLine(of: self.memos[i].text)
                self.memos[i].text = newValue.isEmpty ? line : line + "\n" + newValue
            })
    }

    /// The "+" button: add a fresh memo at the top of the current
    /// folder, expanded. Focus goes to its title field, which the
    /// panel handles via freshMemoId (v1.10.0); the body editor's
    /// focus notification now fires only from the title field's
    /// Enter key, moving the caret down into the body.
    func addMemo() {
        let item = MemoItem(id: UUID(), text: "", folderId: selectedMemoFolderId)
        memos.insert(item, at: 0)
        expandedMemoID = item.id
    }

    // MARK: - Memo folders

    /// The folder the panel is currently showing (nil selection or a
    /// stale id both mean 未整理).
    var selectedMemoFolder: MemoFolder? {
        guard let id = selectedMemoFolderId else { return nil }
        return memoFolders.first(where: { $0.id == id })
    }

    /// Memos in the currently selected folder, in list order.
    var visibleMemos: [MemoItem] {
        memos.filter { $0.folderId == selectedMemoFolderId }
    }

    func childFolders(of parentId: UUID?) -> [MemoFolder] {
        memoFolders.filter { $0.parentId == parentId }
    }

    /// Creates a top-level folder (folders are single-level) and
    /// returns it so the UI can start renaming it right away.
    @discardableResult
    func addMemoFolder() -> MemoFolder {
        let folder = MemoFolder(id: UUID(), name: "新しいフォルダ", parentId: nil)
        memoFolders.append(folder)
        return folder
    }

    func renameMemoFolder(_ id: UUID, name: String) {
        guard let i = memoFolders.firstIndex(where: { $0.id == id }) else { return }
        let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
        if !trimmed.isEmpty { memoFolders[i].name = trimmed }
    }

    /// Deleting a folder never deletes memos: its memos and subfolders
    /// move up to the deleted folder's parent (未整理 at the top).
    /// Deletes a folder together with every memo inside it. The
    /// panel always asks first, naming the memo count (user's call,
    /// 2026-12-06: people who delete a folder usually want the whole
    /// thing gone, and other apps show the count too — match that).
    /// Before v1.8.0 the memos survived by moving to 未整理.
    func deleteMemoFolder(_ id: UUID) {
        memos.removeAll { $0.folderId == id }
        memoFolders.removeAll { $0.id == id }
        if selectedMemoFolderId == id {
            selectedMemoFolderId = nil
        }
        if let expanded = expandedMemoID,
           !memos.contains(where: { $0.id == expanded }) {
            expandedMemoID = nil
        }
    }

    func deleteMemo(_ id: UUID) {
        memos.removeAll { $0.id == id }
        if expandedMemoID == id { expandedMemoID = nil }
    }

    func moveMemo(draggedID: UUID, before targetID: UUID) {
        moveMemo(draggedID: draggedID, relativeTo: targetID, after: false)
    }

    func moveMemo(draggedID: UUID, after targetID: UUID) {
        moveMemo(draggedID: draggedID, relativeTo: targetID, after: true)
    }

    /// Reorders within the visible list. The dragged memo keeps its
    /// folder; inserting it directly next to the target (a memo of
    /// the same folder, since only one folder is visible at a time)
    /// keeps the folder's internal order correct.
    private func moveMemo(draggedID: UUID, relativeTo targetID: UUID, after: Bool) {
        guard draggedID != targetID,
              let from = memos.firstIndex(where: { $0.id == draggedID }),
              memos.contains(where: { $0.id == targetID }) else { return }
        let item = memos.remove(at: from)
        var insertion = memos.firstIndex(where: { $0.id == targetID }) ?? memos.count
        if after { insertion += 1 }
        memos.insert(item, at: insertion)
    }

    /// Moves a memo into another folder (nil = 未整理), placing it at
    /// the end of that folder's list.
    func moveMemoToFolder(_ id: UUID, folderId: UUID?) {
        guard let from = memos.firstIndex(where: { $0.id == id }) else { return }
        var item = memos.remove(at: from)
        item.folderId = folderId
        if let last = memos.lastIndex(where: { $0.folderId == folderId }) {
            memos.insert(item, at: last + 1)
        } else {
            memos.append(item)
        }
    }

    // MARK: - Links

    /// The "+" button: add a fresh, empty link at the top of the
    /// list and return it, so the panel can select it and focus
    /// its name field right away.
    @discardableResult
    func addLink() -> LinkItem {
        let item = LinkItem(id: UUID(), name: "", url: "", tag: "")
        links.insert(item, at: 0)
        return item
    }

    func deleteLink(_ id: UUID) {
        links.removeAll { $0.id == id }
    }

    /// One text field of one link （名前 / URL / タグ), edited in
    /// the selected row's inline editor. Writes go through the
    /// array, so the didSet above saves on every change, the
    /// same way memo edits save.
    func linkBinding(_ id: UUID, keyPath: WritableKeyPath<LinkItem, String>) -> Binding<String> {
        Binding(
            get: { self.links.first(where: { $0.id == id })?[keyPath: keyPath] ?? "" },
            set: { newValue in
                guard let i = self.links.firstIndex(where: { $0.id == id }) else { return }
                self.links[i][keyPath: keyPath] = newValue
            })
    }

    /// Opens a link in the default browser. A URL typed without
    /// a scheme ("example.com") gets https:// prepended; a string
    /// that still does not parse into a URL is ignored.
    func openLink(_ item: LinkItem) {
        let raw = item.url.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !raw.isEmpty else { return }
        let candidate = raw.contains("://") ? raw : "https://" + raw
        guard let url = URL(string: candidate) else { return }
        NSWorkspace.shared.open(url)
    }

    var isFolderPanelActive: Bool { activePanel == .folder }

    func selectPanel(_ panel: ActivePanel) {
        activePanel = panel
        // The review panel is a one-off visit: the next launch opens
        // the panel that was in use before it.
        guard panel != .review else { return }
        UserDefaults.standard.set(panel.rawValue, forKey: "activePanel")
    }

    // MARK: - Search result navigation

    /// A memo result was tapped in the search panel: show the memo
    /// panel with the memo's folder selected and the memo expanded.
    func navigateToMemo(_ id: UUID) {
        guard let memo = memos.first(where: { $0.id == id }) else { return }
        selectedMemoFolderId = memo.folderId
        expandedMemoID = memo.id
        selectPanel(.memo)
        flashHighlight(key: Self.memoHighlightKey(memo.id))
    }

    /// A file result (お気に入り or フォルダ) was tapped in the
    /// search panel: switch to its panel and ask the view to select
    /// the row. Folder-panel files are also revealed — the folder
    /// chain from a root down to the file is opened first.
    func navigateToFile(_ url: URL, in panel: ActivePanel) {
        if panel == .folder {
            revealInFolderPanel(url)
        }
        selectPanel(panel)
        pendingSelectionURL = url
        flashHighlight(key: Self.fileHighlightKey(url))
    }

    /// Opens the chain of folders from a root down to the folder
    /// containing `url`, so the item's row is on screen in the
    /// folder panel. Items outside every root (and roots
    /// themselves) just reset to the root list.
    func revealInFolderPanel(_ url: URL) {
        let target = url.standardizedFileURL
        if roots.contains(where: { $0.standardizedFileURL == target }) {
            path = []
            focus = 0
            return
        }
        // Walk up from the containing folder, collecting the chain
        // until a root (or the filesystem root) is reached. The
        // root entry in the chain is the root's own URL and the
        // deeper entries are the found URL's ancestors, so the
        // chain's URL forms match what the columns generate and
        // row comparisons (selection, open-child) keep working.
        var chain: [URL] = []
        var current: URL? = url.deletingLastPathComponent()
        while let folder = current {
            if let root = roots.first(where: { $0.standardizedFileURL == folder.standardizedFileURL }) {
                chain.insert(root, at: 0)
                path = chain
                focus = chain.count
                return
            }
            chain.insert(folder, at: 0)
            let parent = folder.deletingLastPathComponent()
            if parent == folder { break }
            current = parent
        }
        // Not under any root: leave the current navigation alone;
        // the row simply won't be visible to select.
    }

    var numCols: Int { path.count + 1 }

    var winStart: Int { min(focus, max(0, numCols - 2)) }

    func isWide(_ col: Int) -> Bool {
        col == winStart || col == winStart + 1
    }

    /// Width of the content area for the currently shown panel (without
    /// the selector strip). Must match PanelView exactly: dropFolder
    /// (atViewX:) relies on this layout being slack-free.
    var contentWidth: CGFloat {
        switch activePanel {
        case .memo:
            return Self.memoPanelWidth
        case .search:
            return Self.searchPanelWidth
        case .link:
            return Self.linkPanelWidth
        case .review:
            return Self.reviewPanelWidth
        case .favorites:
            return Self.customPanelWidth
        case .folder:
            var w: CGFloat = 0
            for c in 0..<numCols {
                w += isWide(c) ? Self.wideWidth : Self.stripWidth
            }
            w += CGFloat(max(0, numCols - 1))
            return w
        }
    }

    var panelWidth: CGFloat {
        // 1pt padding on each side, the content, a 1pt divider, and the
        // right-edge selector strip.
        2 + contentWidth + 1 + Self.selectorWidth
    }

    /// Whether a panel-content x-coordinate falls on the カスタム panel
    /// (shown instead of the folder columns). Drops there register
    /// shortcuts instead of moving files.
    func isCustomArea(atViewX x: CGFloat) -> Bool {
        activePanel == .favorites && x < 1 + Self.customPanelWidth
    }

    /// Which folder a drop at panel-content x-coordinate belongs to, walking
    /// columns from the right edge (column 0 is rightmost). Column 0 is the
    /// root list — its tiles handle their own drops, so it returns nil and
    /// the caller falls back to the focused folder.
    func dropFolder(atViewX x: CGFloat, viewWidth: CGFloat) -> URL? {
        guard isFolderPanelActive else { return nil }
        var cursor = viewWidth - 1 - Self.selectorWidth - 1
        for c in 0..<numCols {
            cursor -= isWide(c) ? Self.wideWidth : Self.stripWidth
            if x >= cursor {
                return c == 0 ? nil : path[c - 1]
            }
            cursor -= 1 // divider
        }
        return nil
    }

    func refresh() {
        contentsCache.removeAll()
        objectWillChange.send()
    }

    func items(forColumn col: Int) -> [LauncherItem] {
        if col == 0 {
            return roots.map { LauncherItem(url: $0, isDirectory: true) }
        }
        let dir = path[col - 1]
        if let cached = contentsCache[dir.path] { return cached }
        let fm = FileManager.default
        let urls = (try? fm.contentsOfDirectory(at: dir, includingPropertiesForKeys: [.isDirectoryKey], options: [.skipsHiddenFiles])) ?? []
        var items: [LauncherItem] = urls.map { u in
            var isDir = false
            if let vals = try? u.resourceValues(forKeys: [.isDirectoryKey]) {
                isDir = vals.isDirectory ?? false
            }
            return LauncherItem(url: u, isDirectory: isDir)
        }
        items.sort {
            if $0.isDirectory != $1.isDirectory { return $0.isDirectory }
            return $0.name.localizedStandardCompare($1.name) == .orderedAscending
        }
        contentsCache[dir.path] = items
        return items
    }

    func icon(for item: LauncherItem, size: CGFloat) -> NSImage {
        let key = item.url.path + "@" + String(Int(size))
        if let cached = iconCache[key] { return cached }
        let img = NSWorkspace.shared.icon(forFile: item.url.path)
        img.size = NSSize(width: size, height: size)
        iconCache[key] = img
        return img
    }

    func openFolder(_ item: LauncherItem, inColumn col: Int) {
        path = Array(path.prefix(col)) + [item.url]
        focus = col + 1
    }

    func toggleFolder(_ item: LauncherItem, inColumn col: Int) {
        if isOpenChild(item, inColumn: col) {
            path = Array(path.prefix(col))
            focus = col
        } else {
            openFolder(item, inColumn: col)
        }
    }

    func isOpenChild(_ item: LauncherItem, inColumn col: Int) -> Bool {
        path.count > col && path[col] == item.url
    }

    func setFocus(_ col: Int) {
        if focus != col { focus = col }
    }

    func addRoot() {
        let openPanel = NSOpenPanel()
        openPanel.canChooseDirectories = true
        openPanel.canChooseFiles = false
        openPanel.allowsMultipleSelection = false
        openPanel.prompt = "追加"
        if openPanel.runModal() == .OK, let url = openPanel.url, !roots.contains(url) {
            roots.append(url)
            saveRoots()
        }
    }

    /// The deepest currently open folder (target for drops on empty panel areas).
    var focusedFolder: URL? { path.last }

    /// Finder semantics: same volume = move, different volume = copy.
    static func dragOperation(for urls: [URL], into dest: URL) -> NSDragOperation {
        guard let first = urls.first else { return [] }
        let srcVol = (try? first.resourceValues(forKeys: [.volumeIdentifierKey]))?.volumeIdentifier as? NSObject
        let dstVol = (try? dest.resourceValues(forKeys: [.volumeIdentifierKey]))?.volumeIdentifier as? NSObject
        if let srcVol, let dstVol, srcVol == dstVol { return .move }
        return .copy
    }

    /// Drag & drop in this app means the same as in Finder: dropping items on a
    /// folder moves them into it. (Registering a new root is the button's job.)
    func moveItems(_ urls: [URL], into dest: URL) {
        let fm = FileManager.default
        var destIsDir: ObjCBool = false
        guard fm.fileExists(atPath: dest.path, isDirectory: &destIsDir), destIsDir.boolValue else { return }
        let destStd = dest.standardizedFileURL
        for src in urls {
            let std = src.standardizedFileURL
            if std == destStd { continue }                                  // onto itself
            if destStd.path.hasPrefix(std.path + "/") { continue }          // into its own subfolder
            if std.deletingLastPathComponent() == destStd { continue }      // already there
            var target = dest.appendingPathComponent(src.lastPathComponent)
            if fm.fileExists(atPath: target.path) {
                let isDir = (try? src.resourceValues(forKeys: [.isDirectoryKey]))?.isDirectory ?? false
                let base = isDir ? src.lastPathComponent : src.deletingPathExtension().lastPathComponent
                let ext = isDir ? "" : src.pathExtension
                var n = 2
                while fm.fileExists(atPath: target.path) {
                    let name = ext.isEmpty ? "\(base) \(n)" : "\(base) \(n).\(ext)"
                    target = dest.appendingPathComponent(name)
                    n += 1
                }
            }
            do {
                if Self.dragOperation(for: [src], into: dest) == .move {
                    try fm.moveItem(at: src, to: target)
                } else {
                    try fm.copyItem(at: src, to: target)
                }
            } catch {
                // Skip items that fail; the rest still land.
            }
        }
        refresh()
    }

    func removeRoot(_ item: LauncherItem) {
        roots.removeAll { $0 == item.url }
        path = []
        focus = 0
        saveRoots()
    }

    private func saveRoots() {
        UserDefaults.standard.set(roots.map { $0.path }, forKey: "roots")
    }

    // MARK: - カスタム column

    func customLauncherItems() -> [LauncherItem] {
        customItems.map { url in
            let isDir = (try? url.resourceValues(forKeys: [.isDirectoryKey]))?.isDirectory ?? false
            return LauncherItem(url: url, isDirectory: isDir)
        }
    }

    /// URLs read from a drag pasteboard can carry a file-reference form
    /// (verified 2026-12-03: such an item shows fine, but Finder refuses
    /// it as a drag source — the drag travels, no target ever highlights).
    /// Convert to a plain path-based URL before the address is kept.
    static func normalizedFileURL(_ url: URL) -> URL {
        let pathURL = (url as NSURL).filePathURL as URL? ?? url
        return pathURL.standardizedFileURL
    }

    /// Register dropped files/apps/folders as shortcuts. Duplicates are
    /// skipped; the files themselves are never moved or copied.
    func addCustomItems(_ urls: [URL]) {
        var added = false
        for raw in urls {
            let url = Self.normalizedFileURL(raw)
            if !customItems.contains(url) {
                customItems.append(url)
                added = true
            }
        }
        if added { saveCustomItems() }
    }

    func addCustomViaPanel() {
        let openPanel = NSOpenPanel()
        openPanel.canChooseDirectories = true
        openPanel.canChooseFiles = true
        openPanel.allowsMultipleSelection = true
        openPanel.prompt = "追加"
        if openPanel.runModal() == .OK {
            addCustomItems(openPanel.urls)
        }
    }

    /// Remove a shortcut from the list. The file itself is untouched.
    func removeCustomItem(_ item: LauncherItem) {
        customItems.removeAll { $0 == item.url }
        saveCustomItems()
    }

    func moveCustomItem(_ item: LauncherItem, up: Bool) {
        guard let i = customItems.firstIndex(of: item.url) else { return }
        let j = up ? i - 1 : i + 1
        guard customItems.indices.contains(j) else { return }
        customItems.swapAt(i, j)
        saveCustomItems()
    }

    private func saveCustomItems() {
        UserDefaults.standard.set(customItems.map { $0.path }, forKey: "customItems")
    }
}
