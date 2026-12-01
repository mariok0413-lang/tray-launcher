import AppKit
import SwiftUI

/// Finder-style pointer handling for one panel item:
/// click = select, double-click = open, press-and-move = start a file drag.
///
/// The drag writes the real file URL to the dragging pasteboard up front
/// (no NSItemProvider / promises). SwiftUI's provider-based drag & drop
/// (.draggable / .onDrop) left drag sessions unconcluded on the user's
/// machine, which jammed ALL dragging system-wide until this app quit.
/// Pasteboard-based AppKit dragging concludes cleanly, so use it instead.
/// Reads file URLs from a dragging pasteboard: modern NSURL objects first,
/// then per-item fileURL strings, then the legacy filenames type.
enum DragURLs {
    static func read(from pasteboard: NSPasteboard) -> [URL] {
        if let objects = pasteboard.readObjects(forClasses: [NSURL.self], options: nil) as? [NSURL] {
            let urls = objects.map { $0 as URL }
            if !urls.isEmpty { return urls }
        }
        var urls: [URL] = []
        for item in pasteboard.pasteboardItems ?? [] {
            if let str = item.string(forType: .fileURL), let u = URL(string: str) {
                urls.append(u)
            }
        }
        if !urls.isEmpty { return urls }
        if let names = pasteboard.propertyList(forType: NSPasteboard.PasteboardType("NSFilenamesPboardType")) as? [String] {
            return names.map { URL(fileURLWithPath: $0) }
        }
        return []
    }
}

struct DragSourceView: NSViewRepresentable {
    let url: URL
    var onSingleClick: () -> Void
    var onDoubleClick: (() -> Void)?
    var menuItems: [(title: String, action: () -> Void)] = []
    /// When set, this item also accepts drops: dropped files move into this folder.
    var dropFolder: URL?
    var onDropMove: (([URL]) -> Void)?
    /// Called when a drag started from this item ends with an operation
    /// (i.e. the drop actually happened somewhere).
    var onDragEnded: ((NSDragOperation) -> Void)?

    func makeNSView(context: Context) -> DragView {
        let view = DragView()
        configure(view)
        return view
    }

    func updateNSView(_ nsView: DragView, context: Context) {
        configure(nsView)
    }

    private func configure(_ view: DragView) {
        view.url = url
        view.onSingleClick = onSingleClick
        view.onDoubleClick = onDoubleClick
        view.dropFolder = dropFolder
        view.onDropMove = onDropMove
        view.onDragEnded = onDragEnded
        view.updateDropRegistration()
        if menuItems.isEmpty {
            view.menu = nil
        } else {
            let menu = NSMenu()
            for item in menuItems {
                let mi = NSMenuItem(title: item.title, action: #selector(DragView.menuItemClicked(_:)), keyEquivalent: "")
                mi.target = view
                mi.representedObject = MenuActionBox(item.action)
                menu.addItem(mi)
            }
            view.menu = menu
        }
    }
}

final class MenuActionBox: NSObject {
    let action: () -> Void
    init(_ action: @escaping () -> Void) { self.action = action }
}

final class DragView: NSView, NSDraggingSource {
    var url: URL?
    var onSingleClick: (() -> Void)?
    var onDoubleClick: (() -> Void)?
    var dropFolder: URL?
    var onDropMove: (([URL]) -> Void)?
    var onDragEnded: ((NSDragOperation) -> Void)?

    func updateDropRegistration() {
        if dropFolder != nil {
            registerForDraggedTypes([.fileURL])
        } else {
            unregisterDraggedTypes()
        }
    }

    // MARK: Drop destination (Finder-style move into the folder)

    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        dropOperation(sender)
    }

    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation {
        dropOperation(sender)
    }

    private func dropOperation(_ sender: NSDraggingInfo) -> NSDragOperation {
        guard let dropFolder else { return [] }
        let urls = DragURLs.read(from: sender.draggingPasteboard)
        guard !urls.isEmpty else { return [] }
        return LauncherModel.dragOperation(for: urls, into: dropFolder)
    }

    override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool { true }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        guard dropFolder != nil, let onDropMove else { return false }
        let urls = DragURLs.read(from: sender.draggingPasteboard)
        guard !urls.isEmpty else { return false }
        onDropMove(urls)
        return true
    }

    private var downPoint: NSPoint?
    private var downEvent: NSEvent?
    private var dragged = false

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    @objc func menuItemClicked(_ sender: NSMenuItem) {
        (sender.representedObject as? MenuActionBox)?.action()
    }

    override func mouseDown(with event: NSEvent) {
        downPoint = convert(event.locationInWindow, from: nil)
        downEvent = event
        dragged = false
    }

    override func mouseDragged(with event: NSEvent) {
        guard !dragged, let url, let downPoint, let downEvent else { return }
        let p = convert(event.locationInWindow, from: nil)
        guard hypot(p.x - downPoint.x, p.y - downPoint.y) > 4 else { return }
        dragged = true
        let item = NSDraggingItem(pasteboardWriter: url as NSURL)
        let icon = NSWorkspace.shared.icon(forFile: url.path)
        let frame = NSRect(x: downPoint.x - 16, y: downPoint.y - 16, width: 32, height: 32)
        item.setDraggingFrame(frame, contents: icon)
        beginDraggingSession(with: [item], event: downEvent, source: self)
    }

    override func mouseUp(with event: NSEvent) {
        defer { downPoint = nil; downEvent = nil }
        guard !dragged else { return }
        if event.clickCount == 2, let onDoubleClick {
            onDoubleClick()
        } else {
            onSingleClick?()
        }
    }

    // MARK: NSDraggingSource

    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext) -> NSDragOperation {
        [.copy, .move, .link]
    }

    func draggingSession(_ session: NSDraggingSession, endedAt screenPoint: NSPoint, operation: NSDragOperation) {
        // A completed drag-out changes the source folder on disk (Finder
        // performs the move during its own drop handling, before this
        // callback), but nothing else tells the model, so its cached
        // listing kept showing the dragged item in its old column until
        // the panel was reopened. Notify on any completed operation —
        // a refresh after a copy is a no-op in effect, since the source
        // folder is unchanged then.
        guard operation != [] else { return }
        onDragEnded?(operation)
    }
}
