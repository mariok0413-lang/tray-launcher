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
    }

    var numCols: Int { path.count + 1 }

    var winStart: Int { min(focus, max(0, numCols - 2)) }

    func isWide(_ col: Int) -> Bool {
        col == winStart || col == winStart + 1
    }

    var panelWidth: CGFloat {
        var w: CGFloat = 18
        for c in 0..<numCols {
            w += isWide(c) ? Self.wideWidth : Self.stripWidth
        }
        return w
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

    // Drag & drop: dropping a folder anywhere on the panel adds it as a root.
    // Finder aliases are resolved to the folder they point at.
    func addRoot(url: URL) {
        var target = url
        if let resolved = try? URL(resolvingAliasFileAt: url, options: []) {
            target = resolved
        }
        var isDir: ObjCBool = false
        guard FileManager.default.fileExists(atPath: target.path, isDirectory: &isDir), isDir.boolValue else { return }
        let standardized = target.standardizedFileURL
        if !roots.contains(standardized) {
            roots.append(standardized)
            saveRoots()
        }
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
}
