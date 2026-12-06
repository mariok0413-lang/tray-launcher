import Foundation

/// Search providers for the search panel. Each panel that can be
/// searched exposes one of these through its PanelDefinition;
/// the search panel aggregates them, so adding a panel (and its
/// provider) widens the search automatically (user's design,
/// 2026-12-06).
extension LauncherModel {

    /// Splits a query into terms (half- and full-width spaces).
    /// Every term must match (AND search).
    static func searchTerms(_ query: String) -> [String] {
        query.split(whereSeparator: { $0 == " " || $0 == "　" })
            .map(String.init)
            .filter { !$0.isEmpty }
    }

    static func matches(_ text: String, terms: [String]) -> Bool {
        terms.allSatisfy {
            text.range(of: $0, options: [.caseInsensitive, .diacriticInsensitive]) != nil
        }
    }

    /// A one-line window of `text` around the first occurrence of
    /// `term`, newlines flattened, with "…" marking cut ends.
    static func excerpt(in text: String, around term: String, radius: Int = 40) -> String {
        let flat = text.components(separatedBy: .newlines)
            .joined(separator: " ")
        guard let range = flat.range(of: term, options: [.caseInsensitive, .diacriticInsensitive]) else {
            return String(flat.prefix(80))
        }
        let start = flat.index(range.lowerBound, offsetBy: -radius, limitedBy: flat.startIndex) ?? flat.startIndex
        let end = flat.index(range.upperBound, offsetBy: radius, limitedBy: flat.endIndex) ?? flat.endIndex
        var result = String(flat[start..<end])
        if start > flat.startIndex { result = "…" + result }
        if end < flat.endIndex { result += "…" }
        return result
    }

    private static func parentDisplayPath(of url: URL) -> String {
        let parent = url.deletingLastPathComponent()
        return (parent.path as NSString).abbreviatingWithTildeInPath
    }

    // MARK: - メモ

    /// Memos match on title and body. Title matches come first
    /// (subtitle: the memo's folder); body-only matches follow
    /// (subtitle: an excerpt around the hit, so the user can see
    /// why it matched).
    func memoSearchResults(for query: String) -> [SearchResultItem] {
        let terms = Self.searchTerms(query)
        guard !terms.isEmpty else { return [] }
        var titleMatches: [SearchResultItem] = []
        var bodyMatches: [SearchResultItem] = []
        for memo in memos {
            let folderName = memoFolders.first(where: { $0.id == memo.folderId })?.name ?? "未整理"
            if Self.matches(memo.title, terms: terms) {
                titleMatches.append(SearchResultItem(
                    id: "memo-\(memo.id.uuidString)",
                    title: memo.title,
                    subtitle: folderName,
                    fileURL: nil,
                    isDirectory: false,
                    systemImage: "note.text",
                    activate: { [weak self] in self?.navigateToMemo(memo.id) }))
            } else if Self.matches(memo.title + "\n" + memo.body, terms: terms) {
                // Excerpt around the first term that appears in
                // the body; fall back to the first term.
                let bodyTerm = terms.first(where: {
                    memo.body.range(of: $0, options: [.caseInsensitive, .diacriticInsensitive]) != nil
                }) ?? terms[0]
                bodyMatches.append(SearchResultItem(
                    id: "memo-\(memo.id.uuidString)",
                    title: memo.title,
                    subtitle: Self.excerpt(in: memo.body, around: bodyTerm),
                    fileURL: nil,
                    isDirectory: false,
                    systemImage: "note.text",
                    activate: { [weak self] in self?.navigateToMemo(memo.id) }))
            }
        }
        return titleMatches + bodyMatches
    }

    // MARK: - お気に入り

    func favoritesSearchResults(for query: String) -> [SearchResultItem] {
        let terms = Self.searchTerms(query)
        guard !terms.isEmpty else { return [] }
        return customLauncherItems().compactMap { item in
            guard Self.matches(item.name, terms: terms) else { return nil }
            return SearchResultItem(
                id: "favorites-\(item.url.path)",
                title: item.name,
                subtitle: Self.parentDisplayPath(of: item.url),
                fileURL: item.url,
                isDirectory: item.isDirectory,
                systemImage: "star.fill",
                activate: { [weak self] in self?.navigateToFile(item.url, in: .favorites) })
        }
    }

    // MARK: - フォルダ

    /// Files and folders under the registered roots, found by
    /// name. The walk is capped (matches and scanned entries) so
    /// typing stays responsive even over large trees; hidden files
    /// and package contents are skipped, matching what the folder
    /// panel itself shows.
    func folderSearchResults(for query: String) -> [SearchResultItem] {
        let terms = Self.searchTerms(query)
        guard !terms.isEmpty else { return [] }
        let maxResults = 30
        let maxScanned = 30000
        var results: [SearchResultItem] = []
        var scanned = 0
        // Overlapping roots (a folder and its own subfolder both
        // registered, or the same root twice) would otherwise walk
        // the same subtree more than once and report the same item
        // repeatedly. Keep only the first hit per standardized path.
        var seenPaths: Set<String> = []
        let fm = FileManager.default

        func makeResult(_ url: URL, isDirectory: Bool) -> SearchResultItem {
            SearchResultItem(
                id: "folder-\(url.path)",
                title: url.lastPathComponent,
                subtitle: Self.parentDisplayPath(of: url),
                fileURL: url,
                isDirectory: isDirectory,
                systemImage: isDirectory ? "folder.fill" : "doc",
                activate: { [weak self] in self?.navigateToFile(url, in: .folder) })
        }

        outer: for root in roots {
            if Self.matches(root.lastPathComponent, terms: terms),
               seenPaths.insert(root.standardizedFileURL.path).inserted {
                results.append(makeResult(root, isDirectory: true))
                if results.count >= maxResults { break }
            }
            guard let enumerator = fm.enumerator(
                at: root,
                includingPropertiesForKeys: [.isDirectoryKey],
                options: [.skipsHiddenFiles, .skipsPackageDescendants])
            else { continue }
            for case let url as URL in enumerator {
                scanned += 1
                if scanned > maxScanned { break outer }
                if Self.matches(url.lastPathComponent, terms: terms),
                   seenPaths.insert(url.standardizedFileURL.path).inserted {
                    let isDir = (try? url.resourceValues(forKeys: [.isDirectoryKey]))?.isDirectory ?? false
                    results.append(makeResult(url, isDirectory: isDir))
                    if results.count >= maxResults { break outer }
                }
            }
        }
        return results
    }
}
