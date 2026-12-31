import AppKit
import SwiftUI
import Combine

/// AppKit-level drop target wrapping the SwiftUI panel content.
/// It catches drops on areas not covered by an item view (empty column
/// space, footer); those land in the folder of the column under the
/// cursor, falling back to the currently open folder. Drops on a
/// specific item are handled by that item's DragView instead, which knows
/// its folder. SwiftUI's onDrop is not used anywhere: its drag sessions
/// did not conclude cleanly on the user's machine.
final class DropTargetView: NSView {
    /// Maps a drop point (view coordinates + view width) to the folder the
    /// drop belongs to: the column under the cursor, or the focused folder.
    var resolveFolder: ((NSPoint, CGFloat) -> URL?)?
    var onDropMove: (([URL], URL) -> Void)?
    /// The カスタム column (far left) plays by different rules: drops there
    /// register shortcuts instead of moving files.
    var isCustomArea: ((NSPoint, CGFloat) -> Bool)?
    var onDropAddCustom: (([URL]) -> Void)?

    override init(frame frameRect: NSRect) {
        super.init(frame: frameRect)
        registerForDraggedTypes([.fileURL])
    }

    required init?(coder: NSCoder) {
        super.init(coder: coder)
        registerForDraggedTypes([.fileURL])
    }

    private func destination(_ sender: NSDraggingInfo) -> (urls: [URL], folder: URL)? {
        let urls = DragURLs.read(from: sender.draggingPasteboard)
        guard !urls.isEmpty,
              let folder = resolveFolder?(convert(sender.draggingLocation, from: nil), bounds.width)
        else { return nil }
        return (urls, folder)
    }

    private func customURLs(_ sender: NSDraggingInfo) -> [URL]? {
        let point = convert(sender.draggingLocation, from: nil)
        guard isCustomArea?(point, bounds.width) == true else { return nil }
        let urls = DragURLs.read(from: sender.draggingPasteboard)
        return urls.isEmpty ? nil : urls
    }

    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        if customURLs(sender) != nil { return .link }
        guard let dest = destination(sender) else { return [] }
        return LauncherModel.dragOperation(for: dest.urls, into: dest.folder)
    }

    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation {
        draggingEntered(sender)
    }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        if let urls = customURLs(sender) {
            onDropAddCustom?(urls)
            return true
        }
        guard let dest = destination(sender) else { return false }
        onDropMove?(dest.urls, dest.folder)
        return true
    }
}

/// A borderless panel refuses key-window status by default, which
/// makes text input impossible: key events have no key window to go
/// to, so no first responder ever engages — no caret, no focus, no
/// typing. Every focus measure (app activation, makeFirstResponder,
/// retry loops, explicit sizing) failed on the user's machine for
/// exactly this reason (2026-12-04, four test recordings). This
/// subclass opts the panel back into key/main eligibility.
final class KeyablePanel: NSPanel {
    override var canBecomeKey: Bool { true }
    override var canBecomeMain: Bool { true }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private var statusItem: NSStatusItem!
    private var panel: NSPanel!
    private let model = LauncherModel()
    private let reviews = ReviewDesk()
    private var cancellables = Set<AnyCancellable>()
    private var outsideClickMonitor: Any?

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.accessory)

        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let button = statusItem.button {
            button.image = NSImage(systemSymbolName: "folder.fill", accessibilityDescription: "StowBoard")
            button.image?.isTemplate = true
            button.action = #selector(statusItemClicked(_:))
            button.target = self
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }

        panel = KeyablePanel(contentRect: NSRect(x: 0, y: 0, width: 480, height: 520),
                        styleMask: [.borderless, .nonactivatingPanel],
                        backing: .buffered, defer: false)
        panel.isFloatingPanel = true
        panel.level = .floating
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.hasShadow = true
        panel.hidesOnDeactivate = false
        let hosting = NSHostingView(rootView: PanelView(model: model, reviews: reviews, onHide: { [weak self] in
            self?.hidePanel()
        }))
        let dropView = DropTargetView()
        dropView.resolveFolder = { [weak self] point, viewWidth in
            guard let self else { return nil }
            if let folder = self.model.dropFolder(atViewX: point.x, viewWidth: viewWidth) {
                return folder
            }
            // The focused-folder fallback applies only while the folder
            // panel is shown; on other panels a stray drop must not move
            // files into a folder the user isn't looking at.
            return self.model.isFolderPanelActive ? self.model.focusedFolder : nil
        }
        dropView.onDropMove = { [weak self] urls, folder in
            guard let self else { return }
            self.model.moveItems(urls, into: folder)
            // Refresh on the receive side too, so the destination folder's
            // column reflects the drop right away (see PanelView).
            self.model.refresh()
        }
        dropView.isCustomArea = { [weak self] point, _ in
            guard let self else { return false }
            return self.model.isCustomArea(atViewX: point.x)
        }
        dropView.onDropAddCustom = { [weak self] urls in
            self?.model.addCustomItems(urls)
        }
        hosting.frame = dropView.bounds
        hosting.autoresizingMask = [.width, .height]
        dropView.addSubview(hosting)
        panel.contentView = dropView

        model.objectWillChange
            .sink { [weak self] _ in
                DispatchQueue.main.async { self?.layoutPanel() }
            }
            .store(in: &cancellables)

        reviews.refresh()
        Updater.startAutoCheck()
    }

    @objc private func statusItemClicked(_ sender: NSStatusBarButton) {
        guard let event = NSApp.currentEvent else { return }
        if event.type == .rightMouseUp || event.modifierFlags.contains(.control) {
            showMenu()
        } else {
            togglePanel()
        }
    }

    private func showMenu() {
        guard let button = statusItem.button else { return }
        let menu = NSMenu()
        let toggle = NSMenuItem(title: "開く / 閉じる", action: #selector(togglePanelAction), keyEquivalent: "")
        toggle.target = self
        menu.addItem(toggle)
        let update = NSMenuItem(title: "更新を確認", action: #selector(checkForUpdatesAction), keyEquivalent: "")
        update.target = self
        menu.addItem(update)
        menu.addItem(.separator())
        let quit = NSMenuItem(title: "終了", action: #selector(quitAction), keyEquivalent: "q")
        quit.target = self
        menu.addItem(quit)
        menu.popUp(positioning: nil, at: NSPoint(x: 0, y: button.bounds.height + 4), in: button)
    }

    @objc private func togglePanelAction() {
        togglePanel()
    }

    @objc private func checkForUpdatesAction() {
        Updater.checkManually()
    }

    @objc private func quitAction() {
        NSApp.terminate(nil)
    }

    private func togglePanel() {
        if panel.isVisible {
            hidePanel()
        } else {
            showPanel()
        }
    }

    private func showPanel() {
        model.refresh()
        reviews.refresh()
        layoutPanel()
        panel.orderFrontRegardless()
        installMonitor()
    }

    private func hidePanel() {
        panel.orderOut(nil)
        reviews.clearMessage()
        removeMonitor()
    }

    private func layoutPanel() {
        guard let screen = NSScreen.main else { return }
        let vf = screen.visibleFrame
        let w = model.panelWidth
        let h = min(520, vf.height - 16)
        let frame = NSRect(x: vf.maxX - w - 8, y: vf.maxY - h, width: w, height: h)
        // objectWillChange also fires for changes that don't affect the
        // frame (e.g. every memo keystroke). Re-laying out then would
        // animate the window under the user's cursor while typing.
        if panel.isVisible && panel.frame == frame { return }
        if panel.isVisible {
            NSAnimationContext.runAnimationGroup { ctx in
                ctx.duration = 0.25
                ctx.timingFunction = CAMediaTimingFunction(name: .easeOut)
                panel.animator().setFrame(frame, display: true)
            }
        } else {
            panel.setFrame(frame, display: false)
        }
    }

    private var pendingHide: DispatchWorkItem?

    private func installMonitor() {
        removeMonitor()
        // Hide on outside mouse-down, but deferred: a drag that starts in
        // Finder also begins with a mouse-down outside the panel. If the
        // button is still held when the delay elapses, a drag (or a press
        // about to become one) is in progress, so the panel stays open
        // and can receive the drop.
        outsideClickMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) { [weak self] _ in
            guard let self, self.panel.isVisible else { return }
            let mouse = NSEvent.mouseLocation
            if self.panel.frame.contains(mouse) { return }
            if let button = self.statusItem.button, let window = button.window {
                let rect = window.convertToScreen(button.convert(button.bounds, to: nil))
                if rect.contains(mouse) { return }
            }
            self.pendingHide?.cancel()
            let work = DispatchWorkItem { [weak self] in
                guard let self, self.panel.isVisible else { return }
                if NSEvent.pressedMouseButtons != 0 { return }
                if self.panel.frame.contains(NSEvent.mouseLocation) { return }
                self.hidePanel()
            }
            self.pendingHide = work
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.45, execute: work)
        }
    }

    private func removeMonitor() {
        pendingHide?.cancel()
        pendingHide = nil
        if let monitor = outsideClickMonitor {
            NSEvent.removeMonitor(monitor)
            outsideClickMonitor = nil
        }
    }
}
