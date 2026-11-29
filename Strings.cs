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
}
