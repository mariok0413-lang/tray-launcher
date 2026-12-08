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
        context.coordinator.applyLinkStyling()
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
            context.coordinator.applyLinkStyling()
        }
    }

    final class Coordinator: NSObject, NSTextViewDelegate {
        var text: Binding<String>
        weak var textView: NSTextView?

        /// Detects URLs in the body text (v1.11.1). Only matches whose
        /// text starts with http:// or https:// become links.
        private let linkDetector = try? NSDataDetector(
            types: NSTextCheckingResult.CheckingType.link.rawValue)
        /// Re-entrancy guard: restyling touches the text storage, which
        /// must not trigger another styling pass.
        private var isApplyingLinkStyles = false

        init(text: Binding<String>) { self.text = text }

        /// Paint http/https URLs in the body with the link color and an
        /// underline. Display only: the saved memo stays the plain
        /// `string`, so no attributes ever reach UserDefaults. Plain
        /// clicks keep editing (caret / selection); links open via
        /// Command+click (see ActivatingTextView.mouseDown) or through
        /// the text system's own link click routed to the delegate
        /// below.
        func applyLinkStyling() {
            guard let textView, let storage = textView.textStorage,
                  !isApplyingLinkStyles, !textView.hasMarkedText() else { return }
            let string = textView.string
            let fullRange = NSRange(location: 0, length: (string as NSString).length)
            isApplyingLinkStyles = true
            storage.beginEditing()
            storage.removeAttribute(.link, range: fullRange)
            storage.removeAttribute(.underlineStyle, range: fullRange)
            storage.addAttribute(.foregroundColor, value: NSColor.labelColor,
                                 range: fullRange)
            if let linkDetector {
                linkDetector.enumerateMatches(in: string, options: [],
                                              range: fullRange) { match, _, _ in
                    guard let match, let url = match.url,
                          let scheme = url.scheme?.lowercased(),
                          scheme == "http" || scheme == "https" else { return }
                    let matchedText = (string as NSString)
                        .substring(with: match.range).lowercased()
                    guard matchedText.hasPrefix("http://")
                            || matchedText.hasPrefix("https://") else { return }
                    storage.addAttribute(.link, value: url, range: match.range)
                    storage.addAttribute(.foregroundColor, value: NSColor.linkColor,
                                         range: match.range)
                    storage.addAttribute(.underlineStyle,
                                         value: NSUnderlineStyle.single.rawValue,
                                         range: match.range)
                }
            }
            storage.endEditing()
            isApplyingLinkStyles = false
        }

        /// The text system's own link-click path (used when AppKit
        /// routes a click on a link here instead of editing).
        func textView(_ textView: NSTextView, clickedOnLink link: Any,
                      at charIndex: Int) -> Bool {
            if let url = link as? URL {
                NSWorkspace.shared.open(url)
                return true
            }
            if let string = link as? String, let url = URL(string: string) {
                NSWorkspace.shared.open(url)
                return true
            }
            return false
        }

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
                applyLinkStyling()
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
        // Command+click on a link opens it in the default browser
        // (v1.11.1). A plain click keeps the normal editing behavior
        // (caret placement, selection), so typing is never disturbed.
        if event.modifierFlags.contains(.command), openLink(at: event) {
            return
        }
        claimFocusWithRetry()
        super.mouseDown(with: event)
    }

    /// If the click point sits on a `.link` attribute, open that URL
    /// and report the click as consumed.
    private func openLink(at event: NSEvent) -> Bool {
        guard let layoutManager, let textContainer, let storage = textStorage
        else { return false }
        var point = convert(event.locationInWindow, from: nil)
        point.x -= textContainerOrigin.x
        point.y -= textContainerOrigin.y
        let glyphIndex = layoutManager.glyphIndex(for: point,
                                                  in: textContainer,
                                                  fractionOfDistanceThroughGlyph: nil)
        let charIndex = layoutManager.characterIndexForGlyph(at: glyphIndex)
        guard charIndex < storage.length,
              let url = storage.attribute(.link, at: charIndex,
                                          effectiveRange: nil) as? URL
        else { return false }
        // The glyph lookup snaps to the nearest glyph, so confirm the
        // point really is inside that character's rect (a click just
        // past the end of a line must not open the link).
        let glyphRange = layoutManager.glyphRange(
            forCharacterRange: NSRange(location: charIndex, length: 1),
            actualCharacterRange: nil)
        guard layoutManager.boundingRect(forGlyphRange: glyphRange,
                                         in: textContainer).contains(point)
        else { return false }
        NSWorkspace.shared.open(url)
        return true
    }

    /// Claim keyboard focus, retrying briefly until it sticks. A single
    /// attempt can land before the panel has finished becoming key or
    /// before the view is fully installed; the retry loop (a fraction
    /// of a second) makes the claim reliable without user effort. (An
    /// NSTextView is its own first responder, so `firstResponder ===
    /// self` is the correct success test here; the field-editor trap
    /// described on ActivatingTextField does not apply.)
    /// `isStillWanted`, when given, is consulted before every attempt:
    /// a false answer aborts the loop, so a claim that a newer focus
    /// request has superseded stops fighting for the keyboard.
    func claimFocusWithRetry(_ attemptsLeft: Int = 12,
                             isStillWanted: (() -> Bool)? = nil) {
        guard let window, window.isVisible else { return }
        if let isStillWanted, !isStillWanted() { return }
        claimFocus()
        if window.firstResponder === self || attemptsLeft <= 0 { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { [weak self] in
            self?.claimFocusWithRetry(attemptsLeft - 1, isStillWanted: isStillWanted)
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
    /// Posted when a PanelTextField should take keyboard focus: Tab
    /// or Shift+Tab was pressed in a sibling field of the same form.
    /// The target field's identity travels in userInfo["focusID"].
    static let panelFieldFocusRequested = Notification.Name("StowBoardPanelFieldFocusRequested")
}

/// AppKit text field for a memo's title (v1.11.1). It replaces the
/// SwiftUI TextField so the Tab key can be intercepted reliably: the
/// field editor's `insertTab:` command is caught in the delegate and
/// turned into the same focus move to the body that Enter already
/// performed (v1.10.0), instead of inserting a tab or wandering off
/// to the next key view. Focus handling mirrors MemoEditor: a fresh
/// memo's title claims the keyboard first.
struct MemoTitleField: NSViewRepresentable {
    @Binding var text: String
    /// True for a freshly added memo: the title takes the focus first.
    var focusOnAppear: Bool = false

    func makeCoordinator() -> Coordinator { Coordinator(text: $text) }

    func makeNSView(context: Context) -> NSTextField {
        let field = ActivatingTextField()
        field.focusOnAppear = focusOnAppear
        field.delegate = context.coordinator
        field.placeholderString = "タイトル"
        field.font = .systemFont(ofSize: NSFont.systemFontSize, weight: .semibold)
        field.textColor = .labelColor
        field.drawsBackground = false
        field.isBordered = false
        field.isBezeled = false
        field.focusRingType = .none
        field.stringValue = text
        // A single-line title: no line wrapping in the field editor.
        field.cell?.isScrollable = true
        field.cell?.wraps = false
        context.coordinator.textField = field
        return field
    }

    func updateNSView(_ field: NSTextField, context: Context) {
        (field as? ActivatingTextField)?.focusOnAppear = focusOnAppear
        if field.stringValue != text
            && !((field.currentEditor() as? NSTextView)?.hasMarkedText() ?? false) {
            field.stringValue = text
        }
    }

    final class Coordinator: NSObject, NSTextFieldDelegate {
        var text: Binding<String>
        weak var textField: NSTextField?

        init(text: Binding<String>) { self.text = text }

        func controlTextDidChange(_ obj: Notification) {
            guard let field = obj.object as? NSTextField else { return }
            // While the IME is composing (marked text), the string is
            // not final; the confirming change syncs right after.
            if !((field.currentEditor() as? NSTextView)?.hasMarkedText() ?? false) {
                text.wrappedValue = field.stringValue
            }
        }

        func controlTextDidEndEditing(_ obj: Notification) {
            guard let field = obj.object as? NSTextField else { return }
            text.wrappedValue = field.stringValue
        }

        /// Tab and Enter move the caret down into the memo body
        /// instead of their default field-editor behavior; no tab
        /// character ever lands in the title. Shift+Tab is swallowed
        /// too (there is nothing sensible above the title).
        func control(_ control: NSControl, textView: NSTextView,
                     doCommandBy commandSelector: Selector) -> Bool {
            if commandSelector == #selector(NSResponder.insertTab(_:))
                || commandSelector == #selector(NSResponder.insertBacktab(_:))
                || commandSelector == #selector(NSResponder.insertNewline(_:)) {
                NotificationCenter.default.post(name: .memoFocusRequested, object: nil)
                return true
            }
            return false
        }
    }
}

/// AppKit text field for a multi-field form inside a panel
/// (v1.11.1, link panel). SwiftUI TextFields inside the borderless
/// panel never moved focus with Tab on the user's machine, so —
/// exactly like the memo title field — the Tab key is intercepted
/// in the field editor's delegate and turned into an explicit
/// focus move: Tab posts a focus request for `nextID`, Shift+Tab
/// for `previousID`, and the sibling field whose `focusID` matches
/// claims the keyboard. The chain is wired by the caller; the link
/// editor cycles (タグ + Tab → 名前, 名前 + Shift+Tab → タグ).
/// The rounded-bezel look matches the SwiftUI `.roundedBorder`
/// fields this replaces, so the panel's appearance is unchanged.
struct PanelTextField: NSViewRepresentable {
    @Binding var text: String
    var placeholder: String
    /// This field's identity in the Tab focus chain.
    var focusID: String
    /// Focus target for Tab / Shift+Tab; nil swallows the key.
    var nextID: String?
    var previousID: String?
    /// True when the field should claim the keyboard as it appears
    /// (a freshly added link's name field).
    var focusOnAppear: Bool = false

    func makeCoordinator() -> Coordinator {
        Coordinator(text: $text, focusID: focusID,
                    nextID: nextID, previousID: previousID)
    }

    static func dismantleNSView(_ nsView: NSTextField, coordinator: Coordinator) {
        coordinator.stopObserving()
    }

    func makeNSView(context: Context) -> NSTextField {
        let field = ActivatingTextField()
        field.focusOnAppear = focusOnAppear
        // Appear-focus is routed through requestFocus so it carries a
        // generation stamp like any Tab-driven request: if SwiftUI
        // re-inserts the view and the claim fires again, the older
        // claim's retries die instead of fighting the newer one.
        field.onAppearFocusRequest = { PanelTextField.requestFocus(focusID) }
        field.delegate = context.coordinator
        field.placeholderString = placeholder
        field.font = .systemFont(ofSize: NSFont.systemFontSize)
        field.textColor = .labelColor
        field.isBordered = true
        field.isBezeled = true
        field.bezelStyle = .roundedBezel
        field.stringValue = text
        // Single line, like the SwiftUI fields: no wrapping.
        field.cell?.isScrollable = true
        field.cell?.wraps = false
        context.coordinator.textField = field
        return field
    }

    func updateNSView(_ field: NSTextField, context: Context) {
        (field as? ActivatingTextField)?.focusOnAppear = focusOnAppear
        (field as? ActivatingTextField)?.onAppearFocusRequest = {
            PanelTextField.requestFocus(focusID)
        }
        context.coordinator.nextID = nextID
        context.coordinator.previousID = previousID
        if field.stringValue != text
            && !((field.currentEditor() as? NSTextView)?.hasMarkedText() ?? false) {
            field.stringValue = text
        }
    }

    /// Monotonic stamp on focus requests: the latest request wins.
    /// Every request bumps the counter, and a claim still retrying
    /// on behalf of an older stamp aborts instead of stealing the
    /// keyboard back, so overlapping claims (a Tab chain firing while
    /// an appear-claim is still retrying, view re-insertions, …) are
    /// guaranteed to converge on the newest target.
    private static var focusGeneration = 0
    static var currentFocusGeneration: Int { focusGeneration }

    /// Ask the field with this identity to take keyboard focus.
    static func requestFocus(_ focusID: String) {
        focusGeneration += 1
        NotificationCenter.default.post(name: .panelFieldFocusRequested,
                                        object: nil,
                                        userInfo: ["focusID": focusID,
                                                   "generation": focusGeneration])
    }

    final class Coordinator: NSObject, NSTextFieldDelegate {
        var text: Binding<String>
        let focusID: String
        var nextID: String?
        var previousID: String?
        weak var textField: NSTextField?

        init(text: Binding<String>, focusID: String,
             nextID: String?, previousID: String?) {
            self.text = text
            self.focusID = focusID
            self.nextID = nextID
            self.previousID = previousID
            super.init()
            NotificationCenter.default.addObserver(
                self, selector: #selector(focusRequested(_:)),
                name: .panelFieldFocusRequested, object: nil)
        }

        func stopObserving() {
            NotificationCenter.default.removeObserver(
                self, name: .panelFieldFocusRequested, object: nil)
        }

        @objc private func focusRequested(_ note: Notification) {
            guard note.userInfo?["focusID"] as? String == focusID else { return }
            // Retry only while this request is still the newest one;
            // the moment a later request lands, this claim gives up.
            let generation = note.userInfo?["generation"] as? Int
                ?? PanelTextField.currentFocusGeneration
            (textField as? ActivatingTextField)?.claimFocusWithRetry(
                isStillWanted: { PanelTextField.currentFocusGeneration == generation })
        }

        func controlTextDidChange(_ obj: Notification) {
            guard let field = obj.object as? NSTextField else { return }
            // While the IME is composing (marked text), the string is
            // not final; the confirming change syncs right after.
            if !((field.currentEditor() as? NSTextView)?.hasMarkedText() ?? false) {
                text.wrappedValue = field.stringValue
            }
        }

        func controlTextDidEndEditing(_ obj: Notification) {
            guard let field = obj.object as? NSTextField else { return }
            text.wrappedValue = field.stringValue
        }

        /// Tab moves to the next field of the form, Shift+Tab back
        /// to the previous one; the key itself is always swallowed,
        /// so no tab character lands in the text and focus never
        /// wanders off to an unrelated key view. Enter behaves
        /// exactly like Tab (v1.11.1): it also moves to the next
        /// field instead of confirming or doing nothing — and
        /// Shift+Enter, which arrives as the same `insertNewline:`
        /// command, goes back to the previous field exactly like
        /// Shift+Tab; the two are told apart by the Shift flag on
        /// the current event.
        func control(_ control: NSControl, textView: NSTextView,
                     doCommandBy commandSelector: Selector) -> Bool {
            if commandSelector == #selector(NSResponder.insertTab(_:)) {
                if let nextID { PanelTextField.requestFocus(nextID) }
                return true
            }
            if commandSelector == #selector(NSResponder.insertNewline(_:)) {
                let shiftHeld = NSApp.currentEvent?.modifierFlags
                    .intersection(.deviceIndependentFlagsMask)
                    .contains(.shift) ?? false
                if shiftHeld {
                    if let previousID { PanelTextField.requestFocus(previousID) }
                } else if let nextID {
                    PanelTextField.requestFocus(nextID)
                }
                return true
            }
            if commandSelector == #selector(NSResponder.insertBacktab(_:)) {
                if let previousID { PanelTextField.requestFocus(previousID) }
                return true
            }
            return false
        }
    }
}

/// NSTextField that can pull the app forward and take keyboard focus
/// itself, like ActivatingTextView: used for a fresh memo's title,
/// which must be typeable the moment the memo appears.
final class ActivatingTextField: NSTextField {
    /// Set by MemoTitleField / PanelTextField: when true, appearing
    /// claims the keyboard focus (a fresh memo's title goes first).
    var focusOnAppear = false

    /// When set, appearing routes its focus claim through this
    /// closure instead of claiming directly. PanelTextField uses it
    /// so appear-focus joins the same latest-wins generation guard
    /// as its Tab-driven focus requests.
    var onAppearFocusRequest: (() -> Void)?

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        guard window != nil, focusOnAppear else { return }
        if let onAppearFocusRequest {
            DispatchQueue.main.async { onAppearFocusRequest() }
            return
        }
        DispatchQueue.main.async { [weak self] in
            self?.claimFocusWithRetry()
        }
    }

    override func mouseDown(with event: NSEvent) {
        claimFocusWithRetry()
        super.mouseDown(with: event)
    }

    /// Same retry loop as ActivatingTextView: a single attempt can
    /// land before the panel has finished becoming key. Success is
    /// judged by `hasKeyboardFocus`, NOT by `firstResponder === self`:
    /// while an NSTextField is being edited, the first responder is
    /// its field editor (an NSTextView), never the field itself, so
    /// the old test never passed mid-edit and every claim burned all
    /// 12 retries, hammering makeFirstResponder for ~0.6 s. In the
    /// link editor three such claims — re-fired on every view
    /// re-insertion — kept forcing focus from one field to the next
    /// around the circular Tab chain, which is the endless
    /// focus-ring rotation caught on the user's machine (v1.11.1).
    /// `isStillWanted`, when given, aborts the loop as soon as a
    /// newer focus request supersedes this claim.
    func claimFocusWithRetry(_ attemptsLeft: Int = 12,
                             isStillWanted: (() -> Bool)? = nil) {
        guard let window, window.isVisible else { return }
        if let isStillWanted, !isStillWanted() { return }
        NSApp.activate(ignoringOtherApps: true)
        window.makeKeyAndOrderFront(nil)
        window.makeFirstResponder(self)
        if hasKeyboardFocus || attemptsLeft <= 0 { return }
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.05) { [weak self] in
            self?.claimFocusWithRetry(attemptsLeft - 1, isStillWanted: isStillWanted)
        }
    }

    /// True once this field owns the keyboard: the field itself is
    /// first responder (focus taken, editing not yet begun) or its
    /// field editor is (editing under way).
    private var hasKeyboardFocus: Bool {
        guard let window, let responder = window.firstResponder else { return false }
        if responder === self { return true }
        if let editor = currentEditor() { return responder === editor }
        return false
    }
}
