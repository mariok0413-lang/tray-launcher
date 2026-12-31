using System.Globalization;

namespace TrayAccordion;

// UI text in Japanese or English, following the OS display language.
// Japanese systems get Japanese; everything else gets English.
public static class Strings
{
    public static bool IsJapanese =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ja";

    private static string S(string ja, string en) => IsJapanese ? ja : en;

    public static string AppName => S("StowBoard", "StowBoard");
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
    public static string OpenWith => S("プログラムから開く", "Open With");
    public static string Open => S("開く", "Open");
    public static string RunAsAdmin => S("管理者として実行", "Run as Administrator");
    public static string Cut => S("切り取り", "Cut");
    public static string Copy => S("コピー", "Copy");
    public static string Paste => S("貼り付け", "Paste");
    public static string Rename => S("名前の変更", "Rename");
    public static string CopyPath => S("パスをコピー", "Copy Path");
    public static string Properties => S("プロパティ", "Properties");
    public static string Ok => S("OK", "OK");
    public static string RenamePrompt => S("新しい名前を入力してください", "Enter the new name");
    public static string RenameInvalid => S("その名前は使えません", "That name cannot be used");
    public static string RenameExists => S("同じ名前のものが既にあります", "An item with that name already exists");
    public static string RenameFailed => S("名前の変更に失敗しました", "Rename failed");
    public static string PickerTitle => S("一覧に追加するフォルダ", "Choose a folder to add");
    public static string TreeView => S("ツリー表示", "Tree View");
    public static string ColumnView => S("カラム表示", "Column View");
    public static string Pin => S("固定する", "Pin");
    public static string Pinned => S("固定中", "Pinned");
    public static string TreeHint => S(
        "左の一覧でフォルダを選ぶと、その下の階層が全部ここに出ます。",
        "Select a folder on the left to see everything under it here.");
    public static string Loading => S("読み込み中…", "Loading…");
    public static string TreeTruncated(int cap) => S(
        $"（多いため、{cap}件まで表示しています）",
        $"(Too many items; showing up to {cap})");
    public static string PickFolder => S("フォルダを選ぶ", "Choose a folder");
    public static string Drives => S("ドライブ", "Drives");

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

    // The memo panel.
    public static string Memos => S("メモ", "Memos");
    public static string AddMemo => S("メモを追加", "Add memo");
    public static string AddMemoFolder => S("フォルダを追加", "Add folder");
    public static string Unfiled => S("未整理", "Unfiled");
    public static string NewFolderName => S("新しいフォルダ", "New folder");
    public static string NoMemos => S(
        "このフォルダにメモはありません。「＋」で追加できます。",
        "No memos in this folder. Add one with the + button.");
    public static string UntitledMemo => S("無題のメモ", "Untitled memo");
    public static string RenameFolder => S("名前を変える", "Rename");
    public static string DeleteFolder => S("フォルダを消す", "Delete folder");
    public static string Decide => S("決定", "Done");
    public static string FolderNameHint => S("フォルダ名", "Folder name");
    public static string DeleteFolderTitle => S("フォルダを削除しますか？", "Delete this folder?");
    public static string DeleteFolderWithMemos(string name, int count) => S(
        $"「{name}」と、中のメモ{count}件も一緒に削除されます。元に戻せません。",
        $"\"{name}\" and its {count} memo(s) will also be deleted. This cannot be undone.");
    public static string DeleteFolderOnly(string name) => S(
        $"「{name}」を削除します。",
        $"\"{name}\" will be deleted.");
    public static string DeleteConfirm => S("削除する", "Delete");
    public static string Cancel => S("キャンセル", "Cancel");

    // The review panel and its one-time notice.
    public static string Review => S("レビュー", "Review");
    public static string Rating => S("評価", "Rating");
    public static string Required => S("必須", "Required");
    public static string StarName(int n) => S($"星{n}つ", n == 1 ? "1 star" : $"{n} stars");
    public static string ReviewKind => S("コメントの種類（任意）", "Type of comment (optional)");
    public static string[] ReviewKinds => IsJapanese
        ? new[] { "要望", "不具合", "感想" }
        : new[] { "Request", "Bug", "Feedback" };
    public static string ReviewComment => S("コメント（任意）", "Comment (optional)");
    public static string ReviewHint => S("追加してほしい機能、改善点、感想など", "Ideas, problems, impressions");
    public static string ReviewCount(int n, int max) => S($"{n}／{max}文字", $"{n}/{max}");
    public static string ReviewPrivacy => S(
        "評価とコメント、アプリの名前、OSの種類、使用期間だけが送信されます。メモ、リンク、フォルダの内容は送信されません。個人情報は書かないでください。コメントは、紹介ページに掲載することがあります。",
        "Only the rating, the comment, the app's name, the OS (Windows or Mac) and how long you have used it are sent. Your memos, links and folders are never sent. Please don't include personal information. Comments may be shown on the project page.");
    public static string Send => S("送信", "Send");
    public static string ReviewTooLong(int max) => S(
        $"コメントは{max}文字以内で入力してください。", $"Please keep the comment within {max} characters.");
    public static string ReviewUnrated => S("評価を選択してください。", "Please choose a rating.");
    public static string ReviewFailed => S("送信できませんでした。あとでやり直してください", "Couldn't send it. Please try again later.");
    public static string ReviewThanks => S(
        "ご協力ありがとうございました。レビューを送信しました。", "Thank you! Your review was sent.");
    public static string ReviewNoticeTitle => S("インストールから半月が経過しました", "You've had StowBoard for two weeks");
    public static string ReviewNoticeBody => S("半月使った感想をお聞かせください。", "Tell us what you think so far.");
    public static string ReviewNoticeClosed => S(
        "本案内は今回限りとなりますが、下部の「レビュー」からいつでも送信可能です。",
        "This notice won't appear again. You can send a review anytime from \"Review\" below.");
    public static string Close => S("閉じる", "Close");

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
    public static string UpdateHashMismatch =>
        S("ダウンロードしたファイルが配布元の記録と一致しなかったため、更新を中止しました。",
          "The downloaded file didn't match the publisher's record, so the update was stopped.");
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
