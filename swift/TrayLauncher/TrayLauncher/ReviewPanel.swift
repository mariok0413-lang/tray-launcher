import SwiftUI

/// The review draft and the one-time notice shown two weeks after
/// the first use. Same behavior as in History Recorder.
@MainActor
final class ReviewDesk: ObservableObject {
    enum Phase { case idle, sending, unrated, failed, sent, dismissed }

    /// Adds one row to the author's private sheet and answers only
    /// whether that worked.
    static let endpoint: URL? = {
        #if DEBUG
        // Debug builds never reach the real sheet.
        return ProcessInfo.processInfo.environment["STOWBOARD_REVIEW_URL"].flatMap(URL.init(string:))
        #else
        return URL(string: "https://script.google.com/macros/s/AKfycbxxl5CUVODM65e2LZ6TKWd0Hg0KOlqve-z6Emlxt-QGobzWw3TdB3dC2tHnJgns4XeH/exec")
        #endif
    }()

    @Published var draft = Review() { didSet { if phase == .unrated, draft.canSend { phase = .idle } } }
    @Published private(set) var phase = Phase.idle
    @Published private(set) var showsNotice = false

    private let defaults: UserDefaults
    private let session = URLSession(configuration: .ephemeral)
    private static let firstKey = "firstUseDate", doneKey = "didAnswerReviewNotice"

    init(defaults: UserDefaults = .standard) { self.defaults = defaults }

    /// Called at launch and whenever the panel opens. The first-use
    /// date is decided once and kept.
    func refresh(now: Date = .now) {
        let first = defaults.object(forKey: Self.firstKey) as? Date ?? now
        defaults.set(first, forKey: Self.firstKey)
        showsNotice = !defaults.bool(forKey: Self.doneKey) && Review.isNoticeDue(from: first, to: now)
    }

    func dismissNotice() {
        finishNotice()
        phase = .dismissed
    }

    private func finishNotice() {
        guard showsNotice else { return }
        showsNotice = false
        defaults.set(true, forKey: Self.doneKey)
    }

    /// The thank-you and "one time only" lines stay until the panel
    /// is switched or closed.
    func clearMessage() { if phase != .sending { phase = .idle } }

    func send() async {
        guard phase != .sending, !draft.isTooLong else { return }
        guard draft.canSend else { phase = .unrated; return }
        phase = .sending
        let first = defaults.object(forKey: Self.firstKey) as? Date ?? .now
        draft.months = Review.months(from: first, to: .now)
        if await post(draft) {
            draft = Review()
            finishNotice()
            phase = .sent
        } else {
            phase = .failed
        }
    }

    private func post(_ review: Review) async -> Bool {
        guard let endpoint = Self.endpoint, let body = try? JSONEncoder().encode(review) else { return false }
        var request = URLRequest(url: endpoint, timeoutInterval: 30)
        request.httpMethod = "POST"
        request.httpBody = body
        request.setValue("application/json", forHTTPHeaderField: "Content-Type")
        guard let (data, response) = try? await session.data(for: request) else { return false }
        return (response as? HTTPURLResponse)?.statusCode == 200 && Review.accepted(data)
    }
}

/// The notice at the top of the panel, and the line that replaces it.
struct ReviewNotice: View {
    @ObservedObject var desk: ReviewDesk
    let open: () -> Void

    var body: some View {
        Group {
            if desk.showsNotice {
                VStack(alignment: .leading, spacing: 6) {
                    Text("インストールから半月が経過しました").fontWeight(.semibold)
                    Text("半月使った感想をお聞かせください。")
                    HStack(spacing: 8) {
                        Spacer()
                        Button("閉じる") { desk.dismissNotice() }
                        Button("レビュー", action: open).buttonStyle(.borderedProminent)
                    }
                    .controlSize(.small)
                }
                .modifier(NoticeCard())
            } else if desk.phase == .dismissed {
                Text("本案内は今回限りとなりますが、下部の「レビュー」からいつでも送信可能です。")
                    .modifier(NoticeCard())
            }
        }
        .font(.caption)
    }
}

private struct NoticeCard: ViewModifier {
    func body(content: Content) -> some View {
        content
            .frame(maxWidth: .infinity, alignment: .leading)
            .padding(10)
            .background(RoundedRectangle(cornerRadius: 8).fill(Color.accentColor.opacity(0.14)))
            .padding(8)
    }
}

/// The レビュー panel. Wording and order match the Windows version.
struct ReviewPanel: View {
    @ObservedObject var desk: ReviewDesk

    var body: some View {
        VStack(alignment: .leading, spacing: 0) {
            Text("レビュー")
                .font(.caption).fontWeight(.semibold).foregroundStyle(.secondary)
                .padding(.horizontal, 10).padding(.top, 10).padding(.bottom, 4)
            ScrollView {
                VStack(alignment: .leading, spacing: 14) {
                    if desk.phase == .sent {
                        Text("ご協力ありがとうございました。レビューを送信しました。")
                            .font(.callout).fixedSize(horizontal: false, vertical: true)
                            .frame(maxWidth: .infinity, alignment: .leading)
                            .padding(10)
                            .background(RoundedRectangle(cornerRadius: 8).fill(Color.accentColor.opacity(0.14)))
                    }
                    field("評価", note: "必須") { stars }
                    field("コメントの種類（任意）") { kinds }
                    field("コメント（任意）") { comment }
                    HStack(spacing: 8) {
                        Button("送信") { Task { await desk.send() } }
                            .buttonStyle(.borderedProminent)
                            .disabled(desk.draft.isTooLong || desk.phase == .sending)
                        if desk.phase == .sending { ProgressView().controlSize(.small) }
                        if let warning {
                            Label(warning, systemImage: "exclamationmark.triangle.fill")
                                .font(.caption).foregroundStyle(Self.warningColor)
                                .fixedSize(horizontal: false, vertical: true)
                        }
                    }
                }
                .padding(.horizontal, 12).padding(.top, 6).padding(.bottom, 12)
                .frame(maxWidth: .infinity, alignment: .leading)
            }
        }
        .frame(width: LauncherModel.reviewPanelWidth)
    }

    private static let warningColor = Color(nsColor: NSColor(name: nil) {
        $0.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua
            ? NSColor(red: 1, green: 0.62, blue: 0.42, alpha: 1)
            : NSColor(red: 0.70, green: 0.22, blue: 0.05, alpha: 1)
    })

    private var warning: String? {
        switch desk.phase {
        case _ where desk.draft.isTooLong: "コメントは\(Review.maxLength)文字以内で入力してください。"
        case .unrated: "評価を選択してください。"
        case .failed: "送信できませんでした。あとでやり直してください"
        default: nil
        }
    }

    private func field(_ title: String, note: String? = nil, @ViewBuilder content: () -> some View) -> some View {
        VStack(alignment: .leading, spacing: 6) {
            HStack(spacing: 6) {
                Text(title).font(.callout).fontWeight(.semibold)
                if let note { Text(note).font(.caption).foregroundStyle(Self.warningColor) }
            }
            content()
        }
    }

    private var stars: some View {
        HStack(spacing: 4) {
            ForEach(1...5, id: \.self) { n in
                Button { desk.draft.stars = n } label: {
                    Image(systemName: n <= desk.draft.stars ? "star.fill" : "star")
                        .font(.system(size: 22))
                        .foregroundStyle(n <= desk.draft.stars ? Color.orange : Color.secondary)
                        .frame(width: 34, height: 32)
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityLabel("星\(n)つ")
                .accessibilityAddTraits(n == desk.draft.stars ? .isSelected : [])
            }
        }
        .padding(.leading, -5)
    }

    private var kinds: some View {
        HStack(spacing: 6) {
            ForEach(Review.Kind.allCases, id: \.self) { kind in
                let isOn = desk.draft.kind == kind
                Button { desk.draft.kind = isOn ? nil : kind } label: {
                    Text(kind.rawValue)
                        .font(.caption)
                        .padding(.horizontal, 12).padding(.vertical, 5)
                        .background(Capsule().fill(isOn ? Color.accentColor : Color.primary.opacity(0.08)))
                        .foregroundStyle(isOn ? Color.white : Color.primary)
                        .contentShape(Capsule())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(isOn ? .isSelected : [])
            }
        }
    }

    private var comment: some View {
        VStack(alignment: .leading, spacing: 6) {
            MemoEditor(text: $desk.draft.message, autoFocusOnAppear: false)
                .frame(height: 96)
                .background(RoundedRectangle(cornerRadius: 8).fill(Color.primary.opacity(0.05)))
                .clipShape(RoundedRectangle(cornerRadius: 8))
                .overlay(RoundedRectangle(cornerRadius: 8).stroke(Color.primary.opacity(0.15), lineWidth: 1))
                .accessibilityLabel("コメント（任意）")
            HStack(alignment: .top) {
                if desk.draft.message.isEmpty {
                    Text("追加してほしい機能、改善点、感想など")
                }
                Spacer()
                Text("\(desk.draft.length)／\(Review.maxLength)文字").monospacedDigit()
                    .foregroundStyle(desk.draft.isTooLong ? Self.warningColor : Color.secondary)
            }
            Text("評価とコメント、アプリの名前、OSの種類、使用期間だけが送信されます。メモ、リンク、フォルダの内容は送信されません。個人情報は書かないでください。コメントは、紹介ページに掲載することがあります。")
                .fixedSize(horizontal: false, vertical: true)
        }
        .font(.caption).foregroundStyle(.secondary)
    }
}
