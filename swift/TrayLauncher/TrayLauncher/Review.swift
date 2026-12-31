import Foundation

/// A review sent from inside the app. Only what is listed here is
/// sent; memos, links and folders never are. The fields and the
/// receiving end are shared with History Recorder and with the
/// Windows version (Review.cs).
struct Review: Encodable, Equatable {
    enum Kind: String, CaseIterable, Encodable { case request = "要望", bug = "不具合", comment = "感想" }

    static let maxLength = 200

    var stars = 0
    var kind: Kind?
    var message = ""
    var months = 0

    var canSend: Bool { (1...5).contains(stars) }
    /// Counted in UTF-16 units, like the receiving end does.
    var length: Int { message.utf16.count }
    var isTooLong: Bool { length > Self.maxLength }

    private enum CodingKeys: String, CodingKey { case app, stars, kind, message, months, os }

    func encode(to encoder: any Encoder) throws {
        var c = encoder.container(keyedBy: CodingKeys.self)
        try c.encode("StowBoard", forKey: .app)
        try c.encode(stars, forKey: .stars)
        try c.encode(kind?.rawValue ?? "", forKey: .kind)
        try c.encode(message.trimmingCharacters(in: .whitespacesAndNewlines), forKey: .message)
        try c.encode(months, forKey: .months)
        try c.encode("Mac", forKey: .os)
    }

    /// Whether the receiving end answered "ok".
    static func accepted(_ data: Data) -> Bool {
        struct Reply: Decodable { let ok: Bool }
        return (try? JSONDecoder().decode(Reply.self, from: data))?.ok == true
    }

    /// Full months since the first use.
    static func months(from start: Date, to now: Date, calendar: Calendar = .current) -> Int {
        max(0, calendar.dateComponents([.month], from: start, to: now).month ?? 0)
    }

    /// The one-time notice appears two weeks after the first use
    /// (the text calls it 半月).
    static func isNoticeDue(from start: Date, to now: Date, calendar: Calendar = .current) -> Bool {
        (calendar.dateComponents([.day], from: calendar.startOfDay(for: start),
                                 to: calendar.startOfDay(for: now)).day ?? 0) >= 14
    }
}
