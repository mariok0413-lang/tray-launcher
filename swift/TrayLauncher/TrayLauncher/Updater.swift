import AppKit
import CryptoKit

/// In-app updater for the Swift version.
/// Releases live in the same GitHub repository as the Avalonia version,
/// tagged "swift-v<version>", with the installer DMG attached as
/// "StowBoard.dmg", and a copy of it named "StowBoard-Update.dmg" that
/// only this updater downloads, so that GitHub counts installs and
/// updates separately. Only those releases are considered, so the
/// Avalonia v0.6.x releases never interfere.
/// The download must match the SHA-256 digest GitHub publishes for it;
/// otherwise the installed app is left untouched. Releases without a
/// digest are never offered.
enum Updater {
    private static let releasesURL = URL(string: "https://api.github.com/repos/mariok0413-lang/tray-launcher/releases?per_page=100")!
    private static let tagPrefix = "swift-v"
    /// In order of preference. Releases without the update copy fall back to the installer DMG.
    private static let dmgAssetNames = ["StowBoard-Update.dmg", "StowBoard.dmg"]
    private static var busy = false

    static var currentVersion: String {
        Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0.0.0"
    }

    private struct GHAsset: Decodable {
        let name: String
        let digest: String?
        let browser_download_url: String
    }

    private struct GHRelease: Decodable {
        let tag_name: String
        let body: String?
        let assets: [GHAsset]
    }

    struct ReleaseInfo {
        let version: String
        let dmgURL: URL
        let sha256: String
        let notes: String
    }

    // MARK: - Manual check (menu / footer button)

    static func checkManually() {
        runCheck(manual: true)
    }

    // MARK: - Automatic check (at launch, then once a day)

    private static var autoTimer: Timer?
    private static let dismissedVersionKey = "dismissedUpdateVersion"

    /// Starts the automatic update check: once shortly after launch and
    /// then every 24 hours while the app keeps running. Automatic checks
    /// stay silent when there is nothing to report, and a version the
    /// user postponed with 「後で」 is not announced again.
    static func startAutoCheck() {
        DispatchQueue.main.asyncAfter(deadline: .now() + 3) {
            runCheck(manual: false)
        }
        autoTimer?.invalidate()
        autoTimer = Timer.scheduledTimer(withTimeInterval: 24 * 60 * 60, repeats: true) { _ in
            runCheck(manual: false)
        }
    }

    private static func runCheck(manual: Bool) {
        guard !busy else { return }
        busy = true
        Task {
            let result: Result<ReleaseInfo?, Error>
            do {
                result = .success(try await fetchLatest())
            } catch {
                result = .failure(error)
            }
            await MainActor.run {
                busy = false
                switch result {
                case .failure:
                    if manual {
                        showAlert(title: "更新を確認できませんでした",
                                  message: "通信に失敗しました。ネットワーク接続を確認して、もう一度お試しください。")
                    }
                case .success(nil):
                    if manual {
                        showAlert(title: "最新です",
                                  message: "現在のバージョンは v\(currentVersion) です。")
                    }
                case .success(let info?):
                    if !manual,
                       UserDefaults.standard.string(forKey: dismissedVersionKey) == info.version {
                        return
                    }
                    let notes = info.notes.isEmpty ? "" : "\n\n" + String(info.notes.prefix(600))
                    let response = showAlert(
                        title: "新しいバージョン v\(info.version) があります",
                        message: "現在のバージョンは v\(currentVersion) です。\(notes)",
                        buttons: ["ダウンロードして更新", "後で"])
                    if response == .alertFirstButtonReturn {
                        downloadAndInstall(info)
                    } else if !manual {
                        UserDefaults.standard.set(info.version, forKey: dismissedVersionKey)
                    }
                }
            }
        }
    }

    private static func fetchLatest() async throws -> ReleaseInfo? {
        var request = URLRequest(url: releasesURL)
        request.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        request.setValue("TrayLauncher-Swift", forHTTPHeaderField: "User-Agent")
        let (data, response) = try await URLSession.shared.data(for: request)
        guard let http = response as? HTTPURLResponse, http.statusCode == 200 else {
            throw URLError(.badServerResponse)
        }
        return try newest(in: data, after: currentVersion)
    }

    /// The newest installable Swift release in GitHub's release list, or nil when none is newer.
    static func newest(in data: Data, after current: String) throws -> ReleaseInfo? {
        let releases = try JSONDecoder().decode([GHRelease].self, from: data)
        var best: ReleaseInfo?
        for release in releases where release.tag_name.hasPrefix(tagPrefix) {
            let version = String(release.tag_name.dropFirst(tagPrefix.count))
            guard let asset = dmgAssetNames.lazy.compactMap({ name in release.assets.first { $0.name == name } }).first,
                  let url = URL(string: asset.browser_download_url),
                  let sha256 = sha256(fromDigest: asset.digest) else { continue }
            if best == nil || isNewer(version, than: best!.version) {
                best = ReleaseInfo(version: version, dmgURL: url, sha256: sha256, notes: release.body ?? "")
            }
        }
        guard let found = best, isNewer(found.version, than: current) else { return nil }
        return found
    }

    /// "sha256:<64 hex digits>" as published by GitHub; anything else is rejected.
    private static func sha256(fromDigest digest: String?) -> String? {
        guard let digest = digest?.lowercased(), digest.hasPrefix("sha256:") else { return nil }
        let hex = String(digest.dropFirst("sha256:".count))
        guard hex.count == 64, hex.allSatisfy({ "0123456789abcdef".contains($0) }) else { return nil }
        return hex
    }

    /// Whether the file is exactly the one GitHub published for the release.
    static func matches(fileAt path: String, sha256: String) throws -> Bool {
        let data = try Data(contentsOf: URL(fileURLWithPath: path), options: .mappedIfSafe)
        return SHA256.hash(data: data).map { String(format: "%02x", $0) }.joined() == sha256
    }

    private static func isNewer(_ a: String, than b: String) -> Bool {
        let pa = a.split(separator: ".").map { Int($0) ?? 0 }
        let pb = b.split(separator: ".").map { Int($0) ?? 0 }
        for i in 0..<max(pa.count, pb.count) {
            let x = i < pa.count ? pa[i] : 0
            let y = i < pb.count ? pb[i] : 0
            if x != y { return x > y }
        }
        return false
    }

    // MARK: - Download & install

    private static func downloadAndInstall(_ info: ReleaseInfo) {
        // Placement guard (the Avalonia v0.6.9 lesson): in TCC-protected
        // locations such as Downloads the app bundle cannot be replaced.
        let bundlePath = Bundle.main.bundlePath
        let parent = (bundlePath as NSString).deletingLastPathComponent
        let fm = FileManager.default
        guard fm.isWritableFile(atPath: parent), fm.isWritableFile(atPath: bundlePath) else {
            showAlert(title: "今の場所では更新できません",
                      message: "アプリのある場所には書き込めないため、自動更新できません。アプリをホームフォルダや「アプリケーション」フォルダへ移動してから、もう一度お試しください。")
            return
        }
        guard !busy else { return }
        busy = true
        Task {
            do {
                let (downloaded, _) = try await URLSession.shared.download(from: info.dmgURL)
                let dmgPath = NSTemporaryDirectory() + "TrayLauncher-update.dmg"
                try? FileManager.default.removeItem(atPath: dmgPath)
                try FileManager.default.moveItem(at: downloaded, to: URL(fileURLWithPath: dmgPath))
                guard try matches(fileAt: dmgPath, sha256: info.sha256) else {
                    try? FileManager.default.removeItem(atPath: dmgPath)
                    await MainActor.run {
                        busy = false
                        showAlert(title: "更新を中止しました",
                                  message: "ダウンロードしたファイルが配布元の記録と一致しなかったため、更新を中止しました。現在のバージョンのまま使えます。")
                    }
                    return
                }
                await MainActor.run {
                    if launchInstaller(dmgPath: dmgPath, destAppPath: bundlePath) {
                        NSApp.terminate(nil)
                    } else {
                        busy = false
                        showAlert(title: "更新に失敗しました",
                                  message: "更新用プログラムを起動できませんでした。もう一度お試しください。")
                    }
                }
            } catch {
                await MainActor.run {
                    busy = false
                    showAlert(title: "更新に失敗しました",
                              message: error.localizedDescription)
                }
            }
        }
    }

    /// Launches a detached helper that waits for this process to exit,
    /// swaps the app bundle with the one inside the DMG, and relaunches.
    /// Returns false when the helper could not be started at all, so the
    /// caller keeps the app running instead of quitting into nothing.
    @discardableResult
    private static func launchInstaller(dmgPath: String, destAppPath: String) -> Bool {
        let script = """
        #!/bin/sh
        PID="$1"; DMG="$2"; DEST="$3"
        while kill -0 "$PID" 2>/dev/null; do sleep 0.3; done
        MNT="$(mktemp -d /tmp/tl-mnt.XXXXXX)"
        if hdiutil attach "$DMG" -nobrowse -readonly -mountpoint "$MNT" >/dev/null 2>&1; then
          APP="$(ls -d "$MNT"/*.app 2>/dev/null | head -n 1)"
          if [ -n "$APP" ]; then
            rm -rf "$DEST.new"
            if cp -R "$APP" "$DEST.new"; then
              rm -rf "$DEST"
              mv "$DEST.new" "$DEST"
              xattr -dr com.apple.quarantine "$DEST" 2>/dev/null
            fi
          fi
          hdiutil detach "$MNT" >/dev/null 2>&1
        fi
        rmdir "$MNT" 2>/dev/null
        rm -f "$DMG"
        open "$DEST"
        """
        let scriptPath = NSTemporaryDirectory() + "tl-install.sh"
        do {
            try script.write(toFile: scriptPath, atomically: true, encoding: .utf8)
        } catch {
            return false
        }
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/bin/sh")
        process.arguments = [scriptPath,
                             String(ProcessInfo.processInfo.processIdentifier),
                             dmgPath,
                             destAppPath]
        do {
            try process.run()
            return true
        } catch {
            return false
        }
    }

    // MARK: - Alerts

    @discardableResult
    private static func showAlert(title: String, message: String, buttons: [String] = ["OK"]) -> NSApplication.ModalResponse {
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = message
        for button in buttons {
            alert.addButton(withTitle: button)
        }
        return alert.runModal()
    }
}
