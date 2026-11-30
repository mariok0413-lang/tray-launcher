import SwiftUI
import UniformTypeIdentifiers

struct PanelView: View {
    @ObservedObject var model: LauncherModel
    var onHide: () -> Void
    @State private var hoverTask: Task<Void, Never>?
    @State private var selectedURL: URL?

    var body: some View {
        VStack(spacing: 0) {
            HStack(spacing: 0) {
                ForEach(displayColumns, id: \.self) { col in
                    columnView(col)
                    if col != 0 {
                        Rectangle()
                            .fill(Color.primary.opacity(0.08))
                            .frame(width: 1)
                    }
                }
            }
            .frame(maxHeight: .infinity)
            .animation(.easeOut(duration: 0.3), value: model.focus)
            .animation(.easeOut(duration: 0.3), value: model.path)

            Divider()

            HStack {
                Button("フォルダを追加") { model.addRoot() }
                    .buttonStyle(.plain)
                Button("更新を確認") { Updater.checkManually() }
                    .buttonStyle(.plain)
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
        // NOTE: ファイルドロップの受け取りは AppKit 側の DropTargetView が担う。
        // ここで .onDrop を付けると NSHostingView がドラッグ先に割り込み、
        // ドロップしても何も起きなくなるため付けないこと。
    }

    private var displayColumns: [Int] {
        Array((0..<model.numCols).reversed())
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
                        await MainActor.run { model.setFocus(col) }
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
        // Finder方式: クリック=選択（ドラッグの開始も兼ねる）、ダブルクリック=開く。
        // クリックで即開くと、押す動作がドラッグ開始と取り合いになって
        // アイテムを掴めなくなるため、この役割分担にする。
        .onTapGesture(count: 2) { activate(item, col: col, fromStrip: false) }
        .onTapGesture(count: 1) { selectedURL = item.url }
        .draggable(item.url)
        .contextMenu { itemMenu(item, col: col) }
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
            .onTapGesture { activate(item, col: col, fromStrip: true) }
            .draggable(item.url)
            .help(item.name)
            .contextMenu { itemMenu(item, col: col) }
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

    @ViewBuilder
    private func itemMenu(_ item: LauncherItem, col: Int) -> some View {
        Button("場所を開く") {
            NSWorkspace.shared.open(item.url.deletingLastPathComponent())
        }
        if col == 0 {
            Button("このフォルダを一覧から外す") {
                model.removeRoot(item)
            }
        }
    }
}
