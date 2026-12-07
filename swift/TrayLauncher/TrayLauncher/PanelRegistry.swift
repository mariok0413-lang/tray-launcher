import SwiftUI

/// One hit in the search panel, produced by a panel's search
/// provider. Tapping the row runs `activate`, which navigates to
/// the item in its own panel (see LauncherModel's navigation
/// helpers).
struct SearchResultItem: Identifiable {
    let id: String
    let title: String
    /// Secondary line: a body excerpt for memo body matches, the
    /// containing folder for file matches.
    let subtitle: String?
    /// When set, the row shows the Finder icon for this file;
    /// otherwise it shows `systemImage`.
    let fileURL: URL?
    let isDirectory: Bool
    let systemImage: String
    /// SF Symbol of the panel this hit came from, shown as a
    /// small badge on the row so the source panel is visible at
    /// a glance (user's request, 2026-12-06). Providers leave
    /// this empty; `PanelDefinition.searchResults` stamps it
    /// from the panel's registration.
    var sourceImage: String = ""
    let activate: () -> Void
}

/// The registration of one panel (user's design, 2026-12-06:
/// panels are added in one place, not wired up by hand in the
/// switcher and the content switch separately).
///
/// PanelView builds the registry; everything panel-related is
/// driven from it:
/// - the Panel Switcher renders one button per definition,
/// - the content area shows the active definition's view,
/// - the search panel aggregates every definition's
///   `searchProvider`, so a panel added here automatically
///   becomes searchable (and appears in the switcher) with no
///   further wiring.
///
/// `searchProvider` is nil for panels with nothing to search —
/// the search panel itself, and the link panel for now (links
/// are not part of the search panel's coverage yet, v1.11.0).
struct PanelDefinition: Identifiable {
    let panel: LauncherModel.ActivePanel
    let systemImage: String
    let label: String
    /// SF Symbol stamped onto this panel's search hits (see
    /// `SearchResultItem.sourceImage`). Chosen to stay distinct
    /// from the item icons providers use, which are the filled
    /// variants (`folder.fill`, `star.fill`): フォルダ "folder",
    /// お気に入り "star", メモ "note.text". A future panel
    /// follows the same rule — カレンダー "calendar",
    /// リンク "link" — and gets its badge in the search panel
    /// just by registering here.
    let sourceImage: String
    let makeContent: () -> AnyView
    let searchProvider: ((String) -> [SearchResultItem])?

    var id: String { panel.rawValue }

    /// Runs the search provider and stamps every hit with this
    /// panel's `sourceImage`, so a registered panel carries its
    /// source badge into the search panel with no further
    /// wiring. Panels without a provider return no hits.
    func searchResults(for query: String) -> [SearchResultItem] {
        guard let searchProvider else { return [] }
        return searchProvider(query).map { item in
            var item = item
            item.sourceImage = sourceImage
            return item
        }
    }
}
