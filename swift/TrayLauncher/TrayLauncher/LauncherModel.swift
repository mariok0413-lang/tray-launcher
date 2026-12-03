import AppKit
import Combine

struct LauncherItem: Identifiable {
    let url: URL
    let isDirectory: Bool
    var id: String { url.path }
    var name: String { url.lastPathComponent }
}

final class LauncherModel: ObservableObject {
    @Published var roots: [URL] = []
    @Published var path: [URL] = []
    @Published var focus: Int = 0
    /// User-curated shortcuts shown in the fixed カスタム column (far left).
    /// The list holds plain file URLs; removing an entry never touches the file.
    @Published var customItems: [URL] = []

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
    }

    var numCols: Int { path.count + 1 }

    var winStart: Int { min(focus, max(0, numCols - 2)) }

    func isWide(_ col: Int) -> Bool {
        col == winStart || col == winStart + 1
    }

    var panelWidth: CGFloat {
        // Must match PanelView exactly: 1pt padding on each side, the column
        // widths, and a 1pt divider between columns. dropFolder(atViewX:)
        // relies on this layout being slack-free.
        // The fixed カスタム column (always wide) plus its divider come first.
        var w: CGFloat = 2 + Self.wideWidth + 1
        for c in 0..<numCols {
            w += isWide(c) ? Self.wideWidth : Self.stripWidth
        }
        w += CGFloat(max(0, numCols - 1))
        return w
    }

    /// Whether a panel-content x-coordinate falls on the カスタム column
    /// (the leftmost wide column, after the 1pt leading padding). Drops
    /// there register shortcuts instead of moving files.
    func isCustomArea(atViewX x: CGFloat) -> Bool {
        x < 1 + Self.wideWidth
    }

    /// Which folder a drop at panel-content x-coordinate belongs to, walking
    /// columns from the right edge (column 0 is rightmost). Column 0 is the
    /// root list — its tiles handle their own drops, so it returns nil and
    /// the caller falls back to the focused folder.
    func dropFolder(atViewX x: CGFloat, viewWidth: CGFloat) -> URL? {
        var cursor = viewWidth - 1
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
