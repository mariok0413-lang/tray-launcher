<div align="center">

<img src="docs/icon.png" alt="StowBoard" width="96">

# StowBoard（ストウボード）

**画面の端から、階層を見渡しながら1クリックで開くランチャー**

![Platform](https://img.shields.io/badge/Windows%20%2F%20macOS-%E5%AF%BE%E5%BF%9C-0078D6)
![Price](https://img.shields.io/badge/%E6%96%99%E9%87%91-%E7%84%A1%E6%96%99-green)
![Sign up](https://img.shields.io/badge/%E7%99%BB%E9%8C%B2-%E4%B8%8D%E8%A6%81-lightgrey)

日本語 | [English](#english)

</div>

<img src="docs/thumbs/stowboard.png" alt="StowBoardの画面" width="1280">

> 本ツールは、PCの中に散らばったフォルダ・リンク・メモを毎日何度も開く人が、探すためにエクスプローラーやブラウザを行き来するのが面倒な場合に使い、画面の端から、階層を見渡しながら1クリックで目的の場所を開けるようにするものです。

**紹介ページ（スクリーンショット・変更履歴）:** https://mariok0413-lang.github.io/tray-launcher/

---

## 目次

- [特徴](#特徴)
- [ダウンロード](#ダウンロード)
- [インストール](#インストール)
- [使い方](#使い方)
- [感想・要望](#感想要望)
- [開発について](#開発について)

## 特徴

- **フォルダパネル** — フォルダの階層を横に並べて表示。上の階層と下の階層を同時に見渡しながらたどれます。ドライブ（C:など）も最初から一覧に出ます
- **リンクパネル** — よく使うWebページを登録して、トレイからすぐ開けます
- **メモパネル** — ちょっとしたメモをフォルダ分けして置いておけます
- **アプリ内アップデート** — 新しいバージョンが出るとアプリが知らせて、その場で更新できます
- **軽い** — 常駐しても邪魔にならない、画面の端に出る小さなパネルです

※ Mac版には、お気に入り・検索などのパネルもあります。

## ダウンロード

[Releases](../../releases) から、最新の正式版をダウンロードしてください。

| OS | ファイル | 現在の正式版 |
|---|---|---|
| Windows | `TrayLauncher-Setup.exe` | v0.6.26 |
| Mac | `StowBoard.dmg` | v1.11.1 |

開発中のβ版（試験版）は、紹介ページのβボタンからダウンロードできます。

## インストール

### Windows

1. `TrayLauncher-Setup.exe` をダウンロード
2. ダブルクリックして、セットアップ画面の案内に従ってインストール
3. 画面右下のタスクトレイにアイコンが出ます。クリックするとパネルが開きます

> 初回起動時に「WindowsによってPCが保護されました」と表示される場合は、「詳細情報」→「実行」を押してください（署名なしアプリのため表示される通常の警告です）。

### Mac

1. `StowBoard.dmg` をダウンロードして開く
2. StowBoardをアプリケーションフォルダへドラッグ
3. メニューバーのアイコンをクリックするとパネルが開きます

> 初回起動時に開けない旨の表示が出る場合は、システム設定 → プライバシーとセキュリティ → 「このまま開く」を押してください（署名なしアプリのため表示される通常の確認です）。

## 使い方

- **パネルの出し入れ** — トレイ／メニューバーのアイコンをクリック
- **フォルダ** — クリックで開く／もう一度クリックで閉じる。列にマウスを乗せると、その列が広がります
- **ファイル** — クリックで開きます。右クリックで「プログラムから開く」などのメニューが出ます
- **フォルダの追加** — パネル下部の「フォルダを追加」ボタン、またはパネルへのドラッグ＆ドロップ

## 感想・要望

[ご意見・ご要望フォーム](https://docs.google.com/forms/d/e/1FAIpQLSdO30ZSlOnP3uACFJAu2nFLrerVbeKMPJvq6UD7ZQxXKNicZQ/viewform) からお送りください。
アカウント不要で送信できます。いただいた内容への返信は行いませんが、今後の改善の参考にさせていただきます。

## 開発について

- Windows版: .NET 8 + Avalonia 11
- Mac版: Swift
- 設定ファイル: Windows は `%APPDATA%\TrayAccordion\settings.json` に保存されます

---

<a name="english"></a>

<div align="center">

<img src="docs/icon.png" alt="StowBoard" width="96">

# StowBoard

**A launcher that opens what you need in one click, from the edge of your screen, with the whole hierarchy in view.**

![Platform](https://img.shields.io/badge/Platform-Windows%20%2F%20macOS-0078D6)
![Price](https://img.shields.io/badge/Price-Free-green)
![Sign up](https://img.shields.io/badge/Sign%20up-Not%20required-lightgrey)

[日本語](#stowboardストウボード) | English

</div>

> StowBoard is for people who open the same folders, links and notes scattered across their PC many times a day, and are tired of digging through Explorer or switching between apps to find them. From the edge of the screen, it lets you see the hierarchy at a glance and open what you need in one click.

**Project page (screenshots & changelog):** https://mariok0413-lang.github.io/tray-launcher/

---

## Contents

- [Features](#features)
- [Download](#download)
- [Install](#install)
- [How to use](#how-to-use)
- [Feedback & requests](#feedback--requests)
- [Development](#development)

## Features

- **Folder panel** — Folder hierarchies side by side: see the levels above and below at the same time while you browse. Drives (such as C:) are listed from the start
- **Link panel** — Save your everyday web pages and open them right from the tray
- **Memo panel** — Keep small notes, sorted into folders
- **In-app updates** — When a new version is out, the app tells you and updates in place
- **Lightweight** — A small panel at the edge of your screen that stays out of the way

*The Mac version also has Favorites, Search and more panels.*

## Download

Get the latest stable release from [Releases](../../releases).

| OS | File | Current stable |
|---|---|---|
| Windows | `TrayLauncher-Setup.exe` | v0.6.26 |
| Mac | `StowBoard.dmg` | v1.11.1 |

Beta (prerelease) builds are available from the beta button on the project page.

## Install

### Windows

1. Download `TrayLauncher-Setup.exe`
2. Double-click it and follow the setup wizard
3. An icon appears in the system tray at the bottom right. Click it to open the panel

> If Windows says "Windows protected your PC" the first time, click "More info" → "Run anyway" (the standard warning for unsigned apps).

### Mac

1. Download `StowBoard.dmg` and open it
2. Drag StowBoard into your Applications folder
3. Click the menu bar icon to open the panel

> If macOS refuses to open it the first time, go to System Settings → Privacy & Security → "Open Anyway" (the standard confirmation for unsigned apps).

## How to use

- **Show / hide the panel** — Click the tray / menu bar icon
- **Folders** — Click to open, click again to close. Hovering over a column expands it
- **Files** — Click to open. Right-click for "Open with" and other actions
- **Adding folders** — Use the "Add folder" button at the bottom of the panel, or drag & drop onto the panel

## Feedback & requests

Please use the [feedback form](https://docs.google.com/forms/d/e/1FAIpQLSdO30ZSlOnP3uACFJAu2nFLrerVbeKMPJvq6UD7ZQxXKNicZQ/viewform).
No account is needed. We don't reply to individual messages, but everything is read and used to improve the app.

## Development

- Windows: .NET 8 + Avalonia 11
- Mac: Swift
- Settings are saved in `%APPDATA%\TrayAccordion\settings.json` on Windows
