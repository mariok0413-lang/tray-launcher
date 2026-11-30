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
struct DragSourceView: NSViewRepresentable {
    let url: URL
    var onSingleClick: () -> Void
    var onDoubleClick: (() -> Void)?
    var menuItems: [(title: String, action: () -> Void)] = []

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
}
