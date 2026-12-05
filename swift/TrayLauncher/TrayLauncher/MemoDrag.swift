import AppKit
import SwiftUI

/// Drag & drop for memos, built on the same AppKit pasteboard
/// foundation as the file panels (DragSourceView). SwiftUI's
/// provider-based drag & drop is NOT used anywhere in this app: it
/// left sessions unconcluded on the user's machine and jammed all
/// dragging system-wide.
///
/// A memo drag carries a custom pasteboard type with the memo's UUID
/// (for in-app reorder / move-to-folder) plus the memo's plain text,
/// so dropping a memo into another app pastes its text.

extension NSPasteboard.PasteboardType {
    static let memoID = NSPasteboard.PasteboardType("com.stowboard.memo")
}

enum MemoDrag {
    static func readMemoId(from pasteboard: NSPasteboard) -> UUID? {
        guard let s = pasteboard.string(forType: .memoID) else { return nil }
        return UUID(uuidString: s)
    }
}

// MARK: - Memo row header: click = expand, drag = move the memo

struct MemoDragSourceView: NSViewRepresentable {
    let memoId: UUID
    let dragText: String
    var onToggle: () -> Void
    /// Another memo was dropped on this row: move it before/after
    /// this row (Bool = after).
    var onDropReorder: (UUID, Bool) -> Void
    /// Drop indicator for this row: nil = hidden, false = insertion
    /// bar above, true = insertion bar below.
    var onDropIndicatorChange: (Bool?) -> Void
    /// The drag session started / ended (drives the all-folders
    /// drop list in the chip area).
    var onDragStateChange: (Bool) -> Void

    func makeNSView(context: Context) -> MemoDragView {
        let view = MemoDragView()
        configure(view)
        return view
    }

    func updateNSView(_ nsView: MemoDragView, context: Context) {
        configure(nsView)
    }

    private func configure(_ view: MemoDragView) {
        view.memoId = memoId
        view.dragText = dragText
        view.onToggle = onToggle
        view.onDropReorder = onDropReorder
        view.onDropIndicatorChange = onDropIndicatorChange
        view.onDragStateChange = onDragStateChange
    }
}

final class MemoDragView: NSView, NSDraggingSource {
    var memoId: UUID?
    var dragText: String = ""
    var onToggle: (() -> Void)?
    var onDropReorder: ((UUID, Bool) -> Void)?
    var onDropIndicatorChange: ((Bool?) -> Void)?
    var onDragStateChange: ((Bool) -> Void)?
    /// Which half of the row the drag is over: false = top (insert
    /// before), true = bottom (insert after).
    private var insertAfter = false

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        registerForDraggedTypes([.memoID])
    }

    required init?(coder: NSCoder) {
        super.init(coder: coder)
        registerForDraggedTypes([.memoID])
    }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    // MARK: Drag source (press-and-move, same feel as file rows)

    private var downPoint: NSPoint?
    private var downEvent: NSEvent?
    private var dragged = false

    override func mouseDown(with event: NSEvent) {
        downPoint = convert(event.locationInWindow, from: nil)
        downEvent = event
        dragged = false
    }

    override func mouseDragged(with event: NSEvent) {
        guard !dragged, let memoId, let downPoint, let downEvent else { return }
        let p = convert(event.locationInWindow, from: nil)
        guard hypot(p.x - downPoint.x, p.y - downPoint.y) > 4 else { return }
        dragged = true
        // Set the drag flag here, deterministically at drag start —
        // not only via the session's beganAt callback.
        onDragStateChange?(true)
        let item = NSPasteboardItem()
        item.setString(memoId.uuidString, forType: .memoID)
        item.setString(dragText, forType: .string)
        let dragItem = NSDraggingItem(pasteboardWriter: item)
        let icon = NSImage(systemSymbolName: "note.text",
                           accessibilityDescription: nil) ?? NSImage()
        let frame = NSRect(x: downPoint.x - 14, y: downPoint.y - 14, width: 28, height: 28)
        dragItem.setDraggingFrame(frame, contents: icon)
        beginDraggingSession(with: [dragItem], event: downEvent, source: self)
    }

    override func mouseUp(with event: NSEvent) {
        defer { downPoint = nil; downEvent = nil }
        guard !dragged else { return }
        onToggle?()
    }

    // MARK: Drop destination (reorder)

    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        updateIndicator(sender)
    }

    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation {
        updateIndicator(sender)
    }

    override func draggingExited(_ sender: NSDraggingInfo?) {
        onDropIndicatorChange?(nil)
    }

    /// Computes the insertion side from the pointer's half of the
    /// row and reports it, so the UI can draw the insertion bar at
    /// the exact edge the drop will use.
    private func updateIndicator(_ sender: NSDraggingInfo) -> NSDragOperation {
        guard let draggedId = MemoDrag.readMemoId(from: sender.draggingPasteboard),
              draggedId != memoId else {
            onDropIndicatorChange?(nil)
            return []
        }
        // View coordinates are bottom-up: the visual top half of the
        // row is y > midY and means "insert before".
        let p = convert(sender.draggingLocation, from: nil)
        insertAfter = p.y < bounds.midY
        onDropIndicatorChange?(insertAfter)
        return .move
    }

    override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool { true }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        let after = insertAfter
        onDropIndicatorChange?(nil)
        guard let draggedId = MemoDrag.readMemoId(from: sender.draggingPasteboard),
              draggedId != memoId, let onDropReorder else { return false }
        onDropReorder(draggedId, after)
        return true
    }

    // MARK: NSDraggingSource

    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext) -> NSDragOperation {
        [.move, .copy]
    }

    func draggingSession(_ session: NSDraggingSession, beganAt screenPoint: NSPoint) {
        onDragStateChange?(true)
    }

    func draggingSession(_ session: NSDraggingSession, endedAt screenPoint: NSPoint, operation: NSDragOperation) {
        onDragStateChange?(false)
    }
}

// MARK: - Folder chip interaction layer: click, right-click menu, memo drop

struct MemoChipDropView: NSViewRepresentable {
    var onClick: () -> Void
    var menuItems: [(title: String, action: () -> Void)] = []
    /// A memo was dropped on this chip: move it into this folder.
    var onDropMemo: (UUID) -> Void
    var onHoverChange: (Bool) -> Void
    /// A drag hovered this chip for a moment: navigate into this
    /// folder (spring-loading, Finder-style) so its subfolders
    /// become reachable without letting go of the drag.
    var onSpringLoad: () -> Void

    func makeNSView(context: Context) -> MemoChipView {
        let view = MemoChipView()
        configure(view)
        return view
    }

    func updateNSView(_ nsView: MemoChipView, context: Context) {
        configure(nsView)
    }

    private func configure(_ view: MemoChipView) {
        view.onClick = onClick
        view.onDropMemo = onDropMemo
        view.onHoverChange = onHoverChange
        view.onSpringLoad = onSpringLoad
        if menuItems.isEmpty {
            view.menu = nil
        } else {
            let menu = NSMenu()
            for item in menuItems {
                let mi = NSMenuItem(title: item.title, action: #selector(MemoChipView.menuItemClicked(_:)), keyEquivalent: "")
                mi.target = view
                mi.representedObject = MenuActionBox(item.action)
                menu.addItem(mi)
            }
            view.menu = menu
        }
    }
}

final class MemoChipView: NSView {
    var onClick: (() -> Void)?
    var onDropMemo: ((UUID) -> Void)?
    var onHoverChange: ((Bool) -> Void)?
    var onSpringLoad: (() -> Void)?
    private var springWork: DispatchWorkItem?

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        registerForDraggedTypes([.memoID])
    }

    required init?(coder: NSCoder) {
        super.init(coder: coder)
        registerForDraggedTypes([.memoID])
    }

    deinit { springWork?.cancel() }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    @objc func menuItemClicked(_ sender: NSMenuItem) {
        (sender.representedObject as? MenuActionBox)?.action()
    }

    override func mouseUp(with event: NSEvent) {
        // Right-clicks are handled by the NSMenu; only plain clicks
        // select the folder.
        if event.type == .leftMouseUp {
            onClick?()
        }
    }

    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        guard MemoDrag.readMemoId(from: sender.draggingPasteboard) != nil else { return [] }
        onHoverChange?(true)
        // Spring-loading: hovering a folder chip during a drag for
        // ~0.6s navigates into that folder mid-drag.
        springWork?.cancel()
        let work = DispatchWorkItem { [weak self] in self?.onSpringLoad?() }
        springWork = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.6, execute: work)
        return .move
    }

    override func draggingExited(_ sender: NSDraggingInfo?) {
        springWork?.cancel()
        onHoverChange?(false)
    }

    override func prepareForDragOperation(_ sender: NSDraggingInfo) -> Bool { true }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        springWork?.cancel()
        onHoverChange?(false)
        guard let draggedId = MemoDrag.readMemoId(from: sender.draggingPasteboard),
              let onDropMemo else { return false }
        onDropMemo(draggedId)
        return true
    }
}
