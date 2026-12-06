import AppKit
import SwiftUI

/// AppKit text view for the memo panel. SwiftUI's TextEditor could not
/// take keyboard focus inside the non-activating menu-bar panel
/// (verified on the user's machine 2026-12-04: clicking the memo area
/// never produced a caret, keystrokes leaked to the frontmost app, and
/// nothing was ever saved). This wraps a real NSTextView instead:
/// clicking it activates the app so keystrokes land here, and the text
/// syncs back on every committed change, IME confirmations included.
struct MemoEditor: NSViewRepresentable {
    @Binding var text: String
    /// Whether the editor claims keyboard focus when it appears.
    /// True for a memo the user expands by hand (type right away);
    /// false for a freshly added memo, whose title field takes the
    /// focus first (v1.10.0). Clicking the editor always claims it.
    var autoFocusOnAppear: Bool = true

    func makeCoordinator() -> Coordinator { Coordinator(text: $text) }

    static func dismantleNSView(_ scrollView: NSScrollView, coordinator: Coordinator) {
        coordinator.stopObserving()
    }

    func makeNSView(context: Context) -> NSScrollView {
        let scrollView = NSScrollView()
        scrollView.hasVerticalScroller = true
        scrollView.drawsBackground = false
        scrollView.borderType = .noBorder

        // The text view MUST be given an explicit size: created with a
        // zero frame it stays zero-sized inside the scroll view, so
        // clicks land on the scroll view's background instead of the
        // text and even focused input renders nowhere (the actual cause
        // of the "still cannot type" result on 2026-12-04, fix 3).
        let initialSize = NSSize(width: 300, height: 400)
        let textView = ActivatingTextView(frame: NSRect(origin: .zero, size: initialSize))
        textView.autoFocusOnAppear = autoFocusOnAppear
        textView.delegate = context.coordinator
        textView.isRichText = false
        textView.font = .systemFont(ofSize: NSFont.systemFontSize)
        textView.textColor = .labelColor
        textView.drawsBackground = false
        textView.isAutomaticQuoteSubstitutionEnabled = false
        textView.isAutomaticDashSubstitutionEnabled = false
        textView.allowsUndo = true
        textView.string = text
        textView.textContainerInset = NSSize(width: 6, height: 6)
        // Fill the scroll view's width, grow vertically with content,
        // and never be shorter than the visible area.
        textView.minSize = NSSize(width: 0, height: initialSize.height)
        textView.maxSize = NSSize(width: CGFloat.greatestFiniteMagnitude,
                                  height: CGFloat.greatestFiniteMagnitude)
        textView.isHorizontallyResizable = false
        textView.isVerticallyResizable = true
        textView.autoresizingMask = [.width]
        textView.textContainer?.containerSize = NSSize(width: initialSize.width,
                                                        height: CGFloat.greatestFiniteMagnitude)
        textView.textContainer?.widthTracksTextView = true

        scrollView.documentView = textView
        context.coordinator.textView = textView
        context.coordinator.startObserving()
        return scrollView
    }

    func updateNSView(_ scrollView: NSScrollView, context: Context) {
        guard let textView = context.coordinator.textView else { return }
        // Keep the text view at least as tall as the visible area so the
        // whole memo surface stays clickable/editable. Longer content
        // grows it further via the text system; never shrink it here.
        let contentSize = scrollView.contentSize
        if contentSize.width > 0
            && (textView.frame.width != contentSize.width
                || textView.frame.height < contentSize.height) {
            textView.frame = NSRect(
                origin: .zero,
                size: NSSize(width: contentSize.width,
                             height: max(contentSize.height, textView.frame.height)))
            textView.textContainer?.containerSize = NSSize(
                width: contentSize.width, height: CGFloat.greatestFiniteMagnitude)
        }
        if textView.string != text && !textView.hasMarkedText() {
            textView.string = text
        }
    }

    final class Coordinator: NSObject, NSTextViewDelegate {
        var text: Binding<String>
        weak var textView: NSTextView?

        init(text: Binding<String>) { self.text = text }

        /// The memo title field's Enter key posts this notification
        /// (v1.10.0: title first, Enter moves down into the body);
        /// focus is claimed from that reliable user-action trigger.
        func startObserving() {
            NotificationCenter.default.addObserver(
                self, selector: #selector(focusRequested),
                name: .memoFocusRequested, object: nil)
        }

        func stopObserving() {
            NotificationCenter.default.removeObserver(self, name: .memoFocusRequested, object: nil)
        }

        @objc private func focusRequested() {
            (textView as? ActivatingTextView)?.claimFocusWithRetry()
        }

        func textDidChange(_ notification: Notification) {
            guard let tv = notification.object as? NSTextView else { return }
            // While the IME is composing (marked text), the string is not
            // final; the confirming change syncs right after.
            if !tv.hasMarkedText() {
                text.wrappedValue = tv.string
            }
        }

        func textDidEndEditing(_ notification: Notification) {
            guard let tv = notification.object as? NSTextView else { return }
            text.wrappedValue = tv.string
        }
    }
}

/// NSTextView that pulls the app forward and takes keyboard focus
/// itself. The non-activating panel alone never made it first
/// responder: the first fix (activate on click) stopped keystrokes
/// leaking to other apps, but typed text still went nowhere because
/// no view was the first responder (verified 2026-12-04, second
/// recording). So focus is now claimed explicitly, both when the
/// view appears (memo tab shown) and on every mouse down.
final class ActivatingTextView: NSTextView {
    /// Set by MemoEditor: when false, appearing does not steal the
    /// keyboard focus (a new memo's title field goes first).
    var autoFocusOnAppear = true

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        guard window != nil, autoFocusOnAppear else { return }
        DispatchQueue.main.async { [weak self] in
            self?.claimFocusWithRetry()
        }
    }

    override func mouseDown(with event: NSEvent) {
        claimFocusWithRetry()
        super.mouseDown(with: event)
    }

    /// Claim keyboard focus, retrying briefly until it sticks. A single
    /// attempt can land before the panel has finished becoming key or
    /// before the view is fully installed; the retry loop (a fraction
    /// of a second) makes the claim reliable without user effort.
    func claimFocusWithRetry(_ attemptsLeft: Int = 12) {
        guard let window, window.isVisible else { return }
        claimFocus()
        if window.firstResponder === self || attemptsLeft <= 0 { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { [weak self] in
            self?.claimFocusWithRetry(attemptsLeft - 1)
        }
    }

    private func claimFocus() {
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
        window?.makeFirstResponder(self)
    }
}

extension Notification.Name {
    /// Posted when the memo body editor should take keyboard focus:
    /// Enter was pressed in the memo's title field.
    static let memoFocusRequested = Notification.Name("StowBoardMemoFocusRequested")
}
