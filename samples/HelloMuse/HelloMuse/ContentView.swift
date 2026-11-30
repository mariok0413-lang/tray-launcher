import SwiftUI

struct ContentView: View {
    @State private var count = 0

    var body: some View {
        VStack(spacing: 16) {
            Text("こんにちは、ネク！")
                .font(.largeTitle)
                .bold()
            Text("これは練習用のSwiftアプリだよ。")
                .foregroundStyle(.secondary)
            Text("ボタンを押した回数: \(count)")
                .font(.title3)
            Button("押してみて") {
                count += 1
            }
            .buttonStyle(.borderedProminent)
            if count >= 10 {
                Text("10回達成！ビルド成功だね")
                    .font(.headline)
            }
        }
        .padding(40)
        .frame(minWidth: 440, minHeight: 320)
    }
}

#Preview {
    ContentView()
}
