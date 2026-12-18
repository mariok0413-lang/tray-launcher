using System.Globalization;

namespace TrayAccordion;

// UI text in Japanese or English, following the OS display language.
// Japanese systems get Japanese; everything else gets English.
public static class Strings
{
    public static bool IsJapanese =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja";

    private static string S(string ja, string en) => IsJapanese ? ja : en;

    public static string AppName => S("トレイランチャー", "Tray Launcher");
    public static string OpenClose => S("開く / 閉じる", "Open / Close");
    public static string CheckForUpdates => S("更新を確認", "Check for Updates");
    public static string LaunchAtStartup => S("Windows起動時に自動で開く", "Launch at Windows startup");
    public static string Quit => S("終了", "Quit");
    public static string AddFolder => S("＋ フォルダを追加", "+ Add Folder");
    public static string NoFolders => S("（フォルダがありません）", "(No folders)");
    public static string Empty => S("（空）", "(Empty)");
    public static string EmptyFolder => S("（空のフォルダ）", "(Empty folder)");
    public static string OpenLocation => OperatingSystem.IsMacOS()
        ? S("Finderで場所を開く", "Open Location in Finder")
        : S("エクスプローラーで場所を開く", "Open Location in Explorer");
    public static string RemoveFromList => S("このフォルダを一覧から外す", "Remove from List");
    public static string PickerTitle => S("一覧に追加するフォルダ", "Choose a folder to add");

    // Panels (StowBoard port) and the link panel.
    public static string Folders => S("フォルダ", "Folders");
    public static string Links => S("リンク", "Links");
    public static string AddLink => S("リンクを追加", "Add link");
    public static string LinkName => S("名前", "Name");
    public static string LinkUrl => S("URL", "URL");
    public static string LinkTag => S("タグ（任意）", "Tag (optional)");
    public static string NoName => S("（名前なし）", "(No name)");
    public static string NoUrl => S("（URLなし）", "(No URL)");
    public static string NoLinks => S("リンクはまだありません。「＋」で追加できます。", "No links yet. Add one with the + button.");
    public static string OpenInBrowser => S("ブラウザで開く", "Open in Browser");
    public static string Delete => S("削除", "Delete");

    public static string UpdateTitle => S("アップデート", "Update");
    public static string Checking => S("アップデートを確認しています…", "Checking for updates…");
    public static string Later => S("あとで", "Later");
    public static string DownloadAndUpdate => S("ダウンロードして更新", "Download and Update");
    public static string UpToDate => S("お使いのバージョンは最新です", "You have the latest version");
    public static string CurrentVersion(string v) =>
        S($"現在のバージョン: v{v}", $"Current version: v{v}");
    public static string CheckFailed => S("確認できませんでした", "Couldn't check for updates");
    public static string CheckFailedHint => S(
        "ネットワーク接続を確認して、もう一度お試しください。",
        "Check your network connection and try again.");
    public static string UpdateAvailable => S("新しいバージョンがあります", "A new version is available");
    public static string UpdateAvailableLine(string next, string current) =>
        S($"v{next} が利用できます（現在 v{current}）", $"v{next} is available (current: v{current})");
    public static string Downloading => S("ダウンロードしています…", "Downloading…");
    public static string Applying => S("更新を適用しています…", "Applying the update…");
    public static string UpdateFailed(string message) =>
        S($"更新に失敗しました: {message}", $"Update failed: {message}");
    public static string GotIt => S("分かった", "Got it");
    public static string LocationNoticeTitle => S("置き場所のお知らせ", "About the app's location");
    public static string LocationNoticeBody => S(
        "今アプリが置かれている場所（ダウンロードフォルダなど）では、OSの保護のためアプリ内アップデートが使えません。\n\nそのまま使うこともできますが、自動でアップデートしたい場合は、アプリをホームフォルダなどに移動して起動し直してください。",
        "In the app's current location (such as the Downloads folder), OS protection prevents in-app updates.\n\nYou can keep using it as it is, but if you want automatic updates, move the app to a place such as your home folder and relaunch it.");
    public static string UpdateBlockedLocation => S("この場所では自動アップデートができません", "Automatic update isn't available from this location");
    public static string UpdateBlockedLocationDetail => S(
        "アプリが置かれているフォルダに書き込めないため、自動で入れ替えできません。アプリをホームフォルダなど、書き込める場所に移動して起動し直してから、もう一度更新してください。\n\nダウンロードフォルダやデスクトップは、macOSの保護でアプリ自身が書き込めないことがあります。移動せずに更新する場合は、紹介ページから新しい版をダウンロードして手動で入れ替えてください。",
        "The app can't replace itself because its folder isn't writable. Move the app to a writable place such as your home folder, relaunch it, and try the update again.\n\nFolders like Downloads or Desktop may be protected by macOS so the app itself can't write there. To update without moving it, download the new version from the project page and replace it manually.");
}
