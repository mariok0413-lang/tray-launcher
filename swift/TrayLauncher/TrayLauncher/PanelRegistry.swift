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
/// currently only the search panel itself.
struct PanelDefinition: Identifiable {
    let panel: LauncherModel.ActivePanel
    let systemImage: String
    let label: String
    let makeContent: () -> AnyView
    let searchProvider: ((String) -> [SearchResultItem])?

    var id: String { panel.rawValue }
}
