import AppKit
import SwiftUI
import Combine

final class AppDelegate: NSObject, NSApplicationDelegate {
    private var statusItem: NSStatusItem!
    private var panel: NSPanel!
    private let model = LauncherModel()
    private var cancellables = Set<AnyCancellable>()
    private var outsideClickMonitor: Any?

    func applicationDidFinishLaunching(_ notification: Notification) {
        NSApp.setActivationPolicy(.accessory)

        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        if let button = statusItem.button {
            button.image = NSImage(systemSymbolName: "folder.fill", accessibilityDescription: "トレイランチャー")
            button.image?.isTemplate = true
            button.action = #selector(statusItemClicked(_:))
            button.target = self
            button.sendAction(on: [.leftMouseUp, .rightMouseUp])
        }

        panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 480, height: 520),
                        styleMask: [.borderless, .nonactivatingPanel],
                        backing: .buffered, defer: false)
        panel.isFloatingPanel = true
        panel.level = .floating
        panel.backgroundColor = .clear
        panel.isOpaque = false
        panel.hasShadow = true
        panel.hidesOnDeactivate = false
        panel.contentView = NSHostingView(rootView: PanelView(model: model, onHide: { [weak self] in
            self?.hidePanel()
        }))

        model.objectWillChange
            .sink { [weak self] _ in
                DispatchQueue.main.async { self?.layoutPanel() }
            }
            .store(in: &cancellables)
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
        layoutPanel()
        panel.orderFrontRegardless()
        installMonitor()
    }

    private func hidePanel() {
        panel.orderOut(nil)
        removeMonitor()
    }

    private func layoutPanel() {
        guard let screen = NSScreen.main else { return }
        let vf = screen.visibleFrame
        let w = model.panelWidth
        let h = min(520, vf.height - 16)
        let frame = NSRect(x: vf.maxX - w - 8, y: vf.maxY - h, width: w, height: h)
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

    private func installMonitor() {
        removeMonitor()
        // Hide on mouse-UP outside, not on mouse-down: a drag that starts
        // in Finder begins with a mouse-down outside the panel, and hiding
        // at that moment would leave nothing to drop the folder onto.
        outsideClickMonitor = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseUp, .rightMouseUp]) { [weak self] _ in
            guard let self, self.panel.isVisible else { return }
            let mouse = NSEvent.mouseLocation
            if self.panel.frame.contains(mouse) { return }
            if let button = self.statusItem.button, let window = button.window {
                let rect = window.convertToScreen(button.convert(button.bounds, to: nil))
                if rect.contains(mouse) { return }
            }
            self.hidePanel()
        }
    }

    private func removeMonitor() {
        if let monitor = outsideClickMonitor {
            NSEvent.removeMonitor(monitor)
            outsideClickMonitor = nil
        }
    }
}
