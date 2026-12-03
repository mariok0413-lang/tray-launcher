import AppKit
import SwiftUI

struct PanelView: View {
    @ObservedObject var model: LauncherModel
    var onHide: () -> Void
    @State private var hoverTask: Task<Void, Never>?
    @State private var selectedURL: URL?

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                customColumn()
                Rectangle()
                    .fill(Color.primary.opacity(0.08))
                    .frame(width: 1)
                ForEach(displayColumns, id: \.self) { col in
                    columnView(col)
                    if col != 0 {
                        Rectangle()
                            .fill(Color.primary.opacity(0.08))
                            .frame(width: 1)
                    }
                }
            }
            .frame(maxWidth: .infinity, maxHeight: .infinity, alignment: .trailing)
            .animation(.easeOut(duration: 0.3), value: model.focus)
            .animation(.easeOut(duration: 0.3), value: model.path)

            Divider()

            HStack {
                Button("フォルダを追加") { model.addRoot() }
                    .buttonStyle(.plain)
                Button("更新を確認") { Updater.checkManually() }
                    .buttonStyle(.plain)
                Text("v\(Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "?")")
                    .font(.caption2)
                    .foregroundStyle(.secondary)
                Spacer()
                Button("閉じる") { onHide() }
                    .buttonStyle(.plain)
                Button("終了") { NSApp.terminate(nil) }
                    .buttonStyle(.plain)
            }
            .padding(.horizontal, 12)
            .padding(.vertical, 8)
        }
        .background(RoundedRectangle(cornerRadius: 12).fill(Color(nsColor: .windowBackgroundColor)))
        .overlay(RoundedRectangle(cornerRadius: 12).stroke(Color.primary.opacity(0.12), lineWidth: 1))
        .clipShape(RoundedRectangle(cornerRadius: 12))
        .padding(1)
        // NOTE: ファイルドロップの受け取りは AppKit 側（各行の DragView と DropTargetView）が担う。
        // ここで .onDrop を付けると NSHostingView がドラッグ先に割り込み、
        // ドロップしても何も起きなくなるため付けないこと。
    }

    private var displayColumns: [Int] {
        Array((0..<model.numCols).reversed())
    }

    // MARK: - カスタム column (fixed, far left)

    private func customColumn() -> some View {
        let items = model.customLauncherItems()
        return VStack(alignment: .leading, spacing: 0) {
            HStack {
                Text("カスタム")
                    .font(.caption)
                    .fontWeight(.semibold)
                    .foregroundStyle(.secondary)
                Spacer()
                Button {
                    model.addCustomViaPanel()
                } label: {
                    Image(systemName: "plus")
                        .font(.caption)
                }
                .buttonStyle(.plain)
                .help("アプリやファイルを追加")
            }
            .padding(.horizontal, 10)
            .padding(.top, 8)
            .padding(.bottom, 4)

            ScrollView {
                LazyVStack(alignment: .leading, spacing: 0) {
                    if items.isEmpty {
                        Text("アプリやファイルを\nここにドロップすると\n追加されます")
                            .font(.caption)
                            .foregroundStyle(.secondary)
                            .padding(10)
                    }
                    ForEach(Array(items.enumerated()), id: \.element.id) { index, item in
                        customRow(item, index: index, count: items.count)
                    }
                }
                .padding(.vertical, 4)
            }
        }
        .frame(width: LauncherModel.wideWidth)
    }

    private func customRow(_ item: LauncherItem, index: Int, count: Int) -> some View {
        HStack(spacing: 6) {
            Image(nsImage: model.icon(for: item, size: 20))
            Text(item.name)
                .lineLimit(1)
                .truncationMode(.middle)
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 4)
        .contentShape(Rectangle())
        .background(selectedURL == item.url ? Color.blue.opacity(0.32) : Color.clear)
        .clipShape(RoundedRectangle(cornerRadius: 6))
        // Finder方式は通常の列と同じ。ドロップの受け取りは行単位では行わず、
        // 列の余白へのドロップ（ショートカット登録）を DropTargetView が担う。
        .overlay {
            DragSourceView(
                url: item.url,
                onSingleClick: { selectedURL = item.url },
                onDoubleClick: {
                    NSWorkspace.shared.open(item.url)
                    onHide()
                },
                menuItems: customMenuItems(for: item, index: index, count: count),
                onDragEnded: { _ in model.refresh() }
            )
        }
    }

    private func customMenuItems(for item: LauncherItem, index: Int, count: Int) -> [(title: String, action: () -> Void)] {
        var items: [(title: String, action: () -> Void)] = [
            (title: "場所を開く", action: { NSWorkspace.shared.open(item.url.deletingLastPathComponent()) })
        ]
        if index > 0 {
            items.append((title: "上へ", action: { model.moveCustomItem(item, up: true) }))
        }
        if index < count - 1 {
            items.append((title: "下へ", action: { model.moveCustomItem(item, up: false) }))
        }
        items.append((title: "カスタムから外す", action: { model.removeCustomItem(item) }))
        return items
    }

    @ViewBuilder
    private func columnView(_ col: Int) -> some View {
        Group {
            if model.isWide(col) {
                wideColumn(col)
                    .frame(width: LauncherModel.wideWidth)
            } else {
                stripColumn(col)
                    .frame(width: LauncherModel.stripWidth)
            }
        }
        .onHover { hovering in
            if hovering {
                hoverTask?.cancel()
                hoverTask = Task {
                    try? await Task.sleep(for: .milliseconds(200))
                    if !Task.isCancelled {
                        await MainActor.run {
                            // While any mouse button is held, a drag (ours or
                            // another app's, e.g. Finder's passing over the
                            // panel) is in progress. Rearranging columns
                            // mid-drag makes the layout jump around under the
                            // cursor, so only refocus on a plain hover.
                            if NSEvent.pressedMouseButtons == 0 {
                                model.setFocus(col)
                            }
                        }
                    }
                }
            }
        }
    }

    private func wideColumn(_ col: Int) -> some View {
        let items = model.items(forColumn: col)
        return ScrollView {
            LazyVStack(alignment: .leading, spacing: 0) {
                if items.isEmpty {
                    Text("空です")
                        .foregroundStyle(.secondary)
                        .padding(10)
                }
                ForEach(items) { item in
                    row(item, col: col)
                }
            }
            .padding(.vertical, 4)
        }
    }

    private func row(_ item: LauncherItem, col: Int) -> some View {
        HStack(spacing: 6) {
            Image(nsImage: model.icon(for: item, size: 20))
            Text(item.name)
                .lineLimit(1)
                .truncationMode(.middle)
            Spacer(minLength: 0)
            if item.isDirectory {
                Image(systemName: "chevron.right")
                    .font(.caption2)
                    .foregroundStyle(.secondary)
            }
        }
        .padding(.horizontal, 8)
        .padding(.vertical, 4)
        .contentShape(Rectangle())
        .background(rowBackground(item, col: col))
        .clipShape(RoundedRectangle(cornerRadius: 6))
        // Finder方式: クリック=選択、ダブルクリック=開く、押して動かす=ドラッグ。
        // 処理は AppKit の DragSourceView が担う（SwiftUI のドラッグ系は使わない）。
        .overlay {
            DragSourceView(
                url: item.url,
                onSingleClick: { selectedURL = item.url },
                onDoubleClick: { activate(item, col: col, fromStrip: false) },
                menuItems: menuItems(for: item, col: col),
                dropFolder: dropDestination(for: item, col: col),
                onDropMove: { urls in
                    if let dest = dropDestination(for: item, col: col) {
                        model.moveItems(urls, into: dest)
                        // Refresh on the receive side too: in testing, the
                        // destination folder's column kept showing its old
                        // listing (e.g. "空です") after a successful drop,
                        // so don't rely on moveItems' own refresh alone.
                        model.refresh()
                    }
                },
                onDragEnded: { _ in model.refresh() }
            )
        }
    }

    private func stripColumn(_ col: Int) -> some View {
        let items = model.items(forColumn: col)
        return ScrollView {
            LazyVStack(spacing: 4) {
                ForEach(items) { item in
                    tile(item, col: col)
                }
            }
            .padding(.vertical, 4)
            .frame(maxWidth: .infinity)
        }
    }

    private func tile(_ item: LauncherItem, col: Int) -> some View {
        Image(nsImage: model.icon(for: item, size: 32))
            .frame(width: 40, height: 40)
            .background(model.isOpenChild(item, inColumn: col) ? Color.blue.opacity(0.3) : Color.clear)
            .clipShape(RoundedRectangle(cornerRadius: 8))
            .contentShape(Rectangle())
            .help(item.name)
            .overlay {
                DragSourceView(
                    url: item.url,
                    onSingleClick: { activate(item, col: col, fromStrip: true) },
                    menuItems: menuItems(for: item, col: col),
                    dropFolder: dropDestination(for: item, col: col),
                    onDropMove: { urls in
                        if let dest = dropDestination(for: item, col: col) {
                            model.moveItems(urls, into: dest)
                            // Same receive-side refresh as the wide rows.
                            model.refresh()
                        }
                    },
                    onDragEnded: { _ in model.refresh() }
                )
            }
    }

    /// Dropping on a folder lands inside it; dropping on a file lands in the
    /// folder that contains it. (Column 0 lists roots, which are all folders.)
    private func dropDestination(for item: LauncherItem, col: Int) -> URL? {
        if item.isDirectory { return item.url }
        return col > 0 ? model.path[col - 1] : nil
    }

    private func rowBackground(_ item: LauncherItem, col: Int) -> Color {
        if selectedURL == item.url { return Color.blue.opacity(0.32) }
        if model.isOpenChild(item, inColumn: col) { return Color.blue.opacity(0.18) }
        return Color.clear
    }

    private func activate(_ item: LauncherItem, col: Int, fromStrip: Bool) {
        if item.isDirectory {
            if fromStrip {
                model.toggleFolder(item, inColumn: col)
            } else {
                model.openFolder(item, inColumn: col)
            }
        } else {
            NSWorkspace.shared.open(item.url)
            onHide()
        }
    }

    private func menuItems(for item: LauncherItem, col: Int) -> [(title: String, action: () -> Void)] {
        var items: [(title: String, action: () -> Void)] = [
            (title: "場所を開く", action: { NSWorkspace.shared.open(item.url.deletingLastPathComponent()) })
        ]
        if col == 0 {
            items.append((title: "このフォルダを一覧から外す", action: { model.removeRoot(item) }))
        }
        return items
    }
}
