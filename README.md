# トレイランチャー

トレイ常駐のフォルダ／ファイルランチャー（Windows / Mac）。
Finderのカラム表示のような横アコーディオンで、フォルダを素早くたどれます。

紹介ページ: https://mariok0413-lang.github.io/tray-launcher/

## ダウンロード

[Releases](../../releases) からお使いのOSに合わせてダウンロードしてください。

- Windows: `tray-launcher.exe`（インストール不要の単体exe。ダブルクリックで起動します）
- Mac（Appleシリコン）: `tray-launcher-mac-arm64.zip`
- Mac（Intel）: `tray-launcher-mac-x64.zip`

## インストール手順

### Windows

1. `tray-launcher.exe` をダウンロード
2. ダブルクリックで起動（インストール不要）。画面右下のタスクトレイにアイコンが出ます
3. 初回起動時に「WindowsによってPCが保護されました」と表示される場合は、「詳細情報」→「実行」を押してください（署名なしexeのため表示される通常の警告です）

### Mac

1. zipをダウンロードしてダブルクリックで解凍
2. 出てきた `TrayAccordion`（アプリ）をダブルクリック。メニューバー右上にアイコンが出ます
3. 初回起動時に「"TrayAccordion"は開いていません」と表示される場合は、システム設定 → プライバシーとセキュリティ → 「このまま開く」を押してください（署名なしアプリのため表示される通常の確認です）

## 感想・要望

[ご意見・ご要望フォーム](https://docs.google.com/forms/d/e/1FAIpQLSdO30ZSlOnP3uACFJAu2nFLrerVbeKMPJvq6UD7ZQxXKNicZQ/viewform) からお送りください。
アカウント不要で送信できます。いただいた内容への返信は行いませんが、今後の改善の参考にさせていただきます。

## 使い方

- パネルの出し入れ: Windowsはトレイアイコンをクリック、Macはメニューバーのアイコンをクリックして出るメニューの「開く / 閉じる」から
- フォルダをクリックで開く／もう一度クリックで閉じる
- 列の上にマウスを乗せると、その列が広がります（広がる列は2枚）
- ファイルをクリックすると開きます
- 右クリックメニュー：「場所を開く」など
- 設定は `%APPDATA%\TrayAccordion\settings.json` に保存されます

## 開発

.NET 8 + Avalonia 11 で作られています。

```
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

現在のバージョン: v0.6.5
※ Mac版は v0.6.5 を最終版として配布し、今後の新機能開発は Windows版のみで行います。
