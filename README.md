# トレイランチャー

タスクトレイ常駐のフォルダ／ファイルランチャー（Windows専用）。
Finderのカラム表示のような横アコーディオンで、フォルダを素早くたどれます。

## ダウンロード

[Releases](../../releases) から `tray-launcher.exe` をダウンロードしてください。
インストール不要の単体exeです。ダブルクリックで起動します。

初回起動時に「WindowsによってPCが保護されました」と表示される場合は、
「詳細情報」→「実行」を押してください（署名なしexeのため表示される通常の警告です）。

## 感想・要望

[ご意見・ご要望フォーム](https://docs.google.com/forms/d/e/1FAIpQLSdO30ZSlOnP3uACFJAu2nFLrerVbeKMPJvq6UD7ZQxXKNicZQ/viewform) からお送りください。
アカウント不要で送信できます。いただいた内容への返信は行いませんが、今後の改善の参考にさせていただきます。

## 使い方

- トレイアイコンをクリックするとパネルが開きます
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

現在のバージョン: v0.6.1（Windows版）
※ Mac版は v0.6.1 を最終版とし、今後は Windows版のみ開発します。
