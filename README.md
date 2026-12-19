# トレイランチャー

日本語 | [English](#english)

トレイ常駐のフォルダ／ファイルランチャー（Windows / Mac）。
Finderのカラム表示のような横アコーディオンで、フォルダを素早くたどれます。

> 本ツールは、PCの中に散らばったフォルダ・リンク・メモを毎日何度も開く人が、探すためにエクスプローラーやブラウザを行き来するのが面倒な場合に使い、画面の端から、階層を見渡しながら1クリックで目的の場所を開けるようにするものです。

紹介ページ: https://mariok0413-lang.github.io/tray-launcher/

## ダウンロード

[Releases](../../releases) からお使いのOSに合わせてダウンロードしてください。

- Windows: `tray-launcher.exe`（インストール不要の単体exe。ダブルクリックで起動します）
- Mac（Appleシリコン）: `tray-launcher-mac-arm64.zip`

<details>
<summary>インストール手順</summary>

> <details>
> <summary>Windows</summary>
>
> 1. `tray-launcher.exe` をダウンロード
> 2. ダブルクリックで起動（インストール不要）。画面右下のタスクトレイにアイコンが出ます
> 3. 初回起動時に「WindowsによってPCが保護されました」と表示される場合は、「詳細情報」→「実行」を押してください（署名なしexeのため表示される通常の警告です）
>
> </details>
>
> <details>
> <summary>Mac</summary>
>
> 1. zipをダウンロードしてダブルクリックで解凍
> 2. 出てきた `TrayAccordion`（アプリ）をダブルクリック。メニューバー右上にアイコンが出ます
> 3. 初回起動時に「"TrayAccordion"は開いていません」と表示される場合は、システム設定 → プライバシーとセキュリティ → 「このまま開く」を押してください（署名なしアプリのため表示される通常の確認です）
>
> </details>

</details>

<details>
<summary>使い方</summary>

- パネルの出し入れ: Windowsはトレイアイコンをクリック、Macはメニューバーのアイコンをクリックして出るメニューの「開く / 閉じる」から
- フォルダをクリックで開く／もう一度クリックで閉じる
- 列の上にマウスを乗せると、その列が広がります（広がる列は2枚）
- ファイルをクリックすると開きます
- 右クリックメニュー：「場所を開く」など
- 設定は `%APPDATA%\TrayAccordion\settings.json` に保存されます

</details>

<details>
<summary>感想・要望</summary>

[ご意見・ご要望フォーム](https://docs.google.com/forms/d/e/1FAIpQLSdO30ZSlOnP3uACFJAu2nFLrerVbeKMPJvq6UD7ZQxXKNicZQ/viewform) からお送りください。
アカウント不要で送信できます。いただいた内容への返信は行いませんが、今後の改善の参考にさせていただきます。

</details>

<details>
<summary>開発</summary>

.NET 8 + Avalonia 11 で作られています。

```
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

現在のバージョン: v0.6.10
※ Mac版も v0.6.10 を配布しています（公開前に実機で動作確認済み）。

</details>

---

# English

# Tray Launcher

A folder & file launcher that lives in your tray (Windows / Mac).
Browse folders quickly with a horizontal accordion, like the column view in Finder.

> StowBoard is for people who open the same folders, links and notes scattered across their PC many times a day, and are tired of digging through Explorer or switching between apps to find them. From the edge of the screen, it lets you see the hierarchy at a glance and open what you need in one click.

Project page: https://mariok0413-lang.github.io/tray-launcher/

## Download

Download the file for your OS from [Releases](../../releases).

- Windows: `tray-launcher.exe` (a single portable exe — just double-click to run, no installation)
- Mac (Apple Silicon): `tray-launcher-mac-arm64.zip`

<details>
<summary>How to install</summary>

> <details>
> <summary>Windows</summary>
>
> 1. Download `tray-launcher.exe`
> 2. Double-click to run (no installation). An icon appears in the system tray at the bottom right
> 3. If Windows says "Windows protected your PC" the first time, click "More info" → "Run anyway" (the standard warning for unsigned apps)
>
> </details>
>
> <details>
> <summary>Mac</summary>
>
> 1. Download the zip and double-click to unzip it
> 2. Double-click `TrayAccordion` (the app). An icon appears at the top right of the menu bar
> 3. If macOS says the app is not opened the first time, go to System Settings → Privacy & Security → "Open Anyway" (the standard confirmation for unsigned apps)
>
> </details>

</details>

<details>
<summary>How to use</summary>

- Show or hide the panel: click the tray icon on Windows; on Mac, click the menu bar icon and choose "Open / Close" from the menu
- Click a folder to open it, click again to close it
- Hovering over a column expands it (two columns stay wide)
- Click a file to open it
- Right-click menu: "Open location" and more
- Settings are saved in `%APPDATA%\TrayAccordion\settings.json` on Windows

</details>

<details>
<summary>Feedback & requests</summary>

Please use the [feedback form](https://docs.google.com/forms/d/e/1FAIpQLSdO30ZSlOnP3uACFJAu2nFLrerVbeKMPJvq6UD7ZQxXKNicZQ/viewform).
No account is needed. We don't reply to individual messages, but everything is read and used to improve the app.

</details>

<details>
<summary>Development</summary>

Built with .NET 8 + Avalonia 11.

```
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

Current version: v0.6.10
* The Mac version is also available at v0.6.10 (verified on a real Mac before release).

</details>
