using System.Text.Json;

namespace TrayAccordion;

/// Loads and saves the memo panel's data: memos.json and
/// memo-folders.json in the settings folder (the Mac version
/// keeps the same split in UserDefaults). Like LinkStore, every
/// edit saves immediately and a missing or unreadable file just
/// starts empty. The list operations mirror the Mac version's
/// LauncherModel memo methods so both apps behave the same.
public sealed class MemoStore
{
    public List<MemoItem> Items { get; private set; } = new();
    public List<MemoFolder> Folders { get; private set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
    };

    private static string MemosPath =>
        Path.Combine(Settings.DataDirectory, "memos.json");

    private static string FoldersPath =>
        Path.Combine(Settings.DataDirectory, "memo-folders.json");

    public static MemoStore Load()
    {
        return new MemoStore
        {
            Items = LoadList<MemoItem>(MemosPath),
            Folders = LoadList<MemoFolder>(FoldersPath),
        };
    }

    private static List<T> LoadList<T>(string path)
    {
        try
        {
            if (!File.Exists(path)) return new List<T>();
            var list = JsonSerializer.Deserialize<List<T>>(
                File.ReadAllText(path), JsonOptions);
            return list ?? new List<T>();
        }
        catch
        {
            return new List<T>();
        }
    }

    public void Save()
    {
        SaveMemos();
        SaveFolders();
    }

    public void SaveMemos() => SaveList(MemosPath, Items);

    public void SaveFolders() => SaveList(FoldersPath, Folders);

    private static void SaveList<T>(string path, List<T> list)
    {
        try
        {
            Directory.CreateDirectory(Settings.DataDirectory);
            File.WriteAllText(path, JsonSerializer.Serialize(list, JsonOptions));
        }
        catch
        {
            // Losing one save must not take the app down; the
            // next edit tries again.
        }
    }

    // -- Queries ------------------------------------------------

    /// Memos shown for a folder selection, in list order. A null
    /// (or stale) selection shows the unfiled memos.
    public List<MemoItem> VisibleMemos(Guid? folderId) =>
        Items.Where(m => m.FolderId == folderId).ToList();

    public MemoFolder? FolderById(Guid id) =>
        Folders.FirstOrDefault(f => f.Id == id);

    public int MemoCountInFolder(Guid folderId) =>
        Items.Count(m => m.FolderId == folderId);

    // -- Memos --------------------------------------------------

    /// A new memo goes to the top of the list, filed under the
    /// given folder (null = 未整理).
    public MemoItem AddMemo(Guid? folderId)
    {
        var item = new MemoItem
        {
            Id = Guid.NewGuid(),
            Text = "",
            FolderId = folderId,
        };
        Items.Insert(0, item);
        SaveMemos();
        return item;
    }

    public void DeleteMemo(Guid id)
    {
        Items.RemoveAll(m => m.Id == id);
        SaveMemos();
    }

    /// Drops the dragged memo immediately before the target.
    public void MoveMemoBefore(Guid draggedId, Guid targetId) =>
        MoveMemo(draggedId, targetId, after: false);

    /// Drops the dragged memo immediately after the target.
    public void MoveMemoAfter(Guid draggedId, Guid targetId) =>
        MoveMemo(draggedId, targetId, after: true);

    private void MoveMemo(Guid draggedId, Guid targetId, bool after)
    {
        if (draggedId == targetId) return;
        var dragged = Items.FirstOrDefault(m => m.Id == draggedId);
        var target = Items.FirstOrDefault(m => m.Id == targetId);
        if (dragged is null || target is null) return;
        Items.Remove(dragged);
        var index = Items.IndexOf(target);
        Items.Insert(after ? index + 1 : index, dragged);
        SaveMemos();
    }

    /// Files the memo under the given folder, placed after that
    /// folder's last memo (the Mac version's moveMemoToFolder).
    public void MoveMemoToFolder(Guid id, Guid? folderId)
    {
        var memo = Items.FirstOrDefault(m => m.Id == id);
        if (memo is null) return;
        Items.Remove(memo);
        memo.FolderId = folderId;
        var lastIndex = Items.FindLastIndex(m => m.FolderId == folderId);
        if (lastIndex >= 0) Items.Insert(lastIndex + 1, memo);
        else Items.Add(memo);
        SaveMemos();
    }

    // -- Folders ------------------------------------------------

    /// Appends a folder with the default name. The caller starts
    /// the inline rename right after; the current selection does
    /// not change (the Mac version's addMemoFolder).
    public MemoFolder AddFolder()
    {
        var folder = new MemoFolder
        {
            Id = Guid.NewGuid(),
            Name = Strings.NewFolderName,
            ParentId = null,
        };
        Folders.Add(folder);
        SaveFolders();
        return folder;
    }

    /// An empty (after trimming) name keeps the old one.
    public void RenameFolder(Guid id, string name)
    {
        var folder = FolderById(id);
        if (folder is null) return;
        var trimmed = name.Trim();
        if (trimmed.Length == 0) return;
        folder.Name = trimmed;
        SaveFolders();
    }

    /// Deleting a folder deletes the memos inside it too (the
    /// panel confirms with the count first).
    public void DeleteFolder(Guid id)
    {
        Items.RemoveAll(m => m.FolderId == id);
        Folders.RemoveAll(f => f.Id == id);
        Save();
    }
}
