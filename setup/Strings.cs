using System.Globalization;

namespace TrayLauncherSetup;

// UI text in Japanese or English, following the OS display language
// (same pattern as the main app's Strings.cs).
public static class Strings
{
    public static bool IsJapanese =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja";

    private static string S(string ja, string en) => IsJapanese ? ja : en;

    public static string SetupTitle => S("StowBoard セットアップ", "StowBoard Setup");
    public static string VersionLabel => S("バージョン", "Version");
    public static string InstallHeading => S("StowBoard をインストール", "Install StowBoard");
    public static string Description => S(
        "フォルダやファイルにすぐアクセスできる、タスクトレイ常駐ランチャーです。",
        "A tray-resident launcher for quick access to your folders and files.");
    public static string InstallLocationLabel => S("インストール先", "Install location");
    public static string AutoStart => S("Windows起動時に自動で起動する", "Launch automatically at Windows startup");
    public static string StartMenu => S("スタートメニューに登録する", "Add to the Start menu");
    public static string Install => S("インストール", "Install");
    public static string Ready => S("準備ができました", "Ready");
    public static string ErrorStatus => S("エラーが発生しました", "An error occurred");

    public static string Installing => S("インストールしています…", "Installing…");
    public static string InstallingStatus => S("インストール中…", "Installing…");
    public static string StepPrepare => S("インストール先を準備しました", "Prepared the install location");
    public static string StepPayload => S("StowBoard 本体を配置しました", "Installed the StowBoard app");
    public static string StepUninstaller => S("アンインストーラーを配置しました", "Installed the uninstaller");
    public static string StepShortcut => S("ショートカットを作成しました", "Created the shortcut");
    public static string StepAutoStart => S("自動起動を設定しました", "Configured auto-start");
    public static string StepRegister => S("アプリ情報を登録しました", "Registered the app");
    public static string StepWorking => S("処理しています…", "Working…");
    public static string Failed => S("インストールに失敗しました", "Installation failed");

    public static string CompleteHeading => S("インストールが完了しました", "Installation complete");
    public static string CompleteHint => S("タスクトレイのアイコンから開けます。", "Open it from the tray icon.");
    public static string LaunchNow => S("StowBoard を起動する", "Launch StowBoard");
    public static string Done => S("完了", "Done");
    public static string CompleteStatus => S("完了しました", "Complete");

    public static string UninstallHeading => S("StowBoard をアンインストール", "Uninstall StowBoard");
    public static string UninstallBody => S(
        "StowBoard をこのPCから削除します。よろしいですか？",
        "Remove StowBoard from this PC?");
    public static string Uninstall => S("アンインストール", "Uninstall");
    public static string Cancel => S("キャンセル", "Cancel");
    public static string UninstallingStatus => S("アンインストール中…", "Uninstalling…");
    public static string UninstallDone => S("アンインストールしました", "Uninstalled");
}
