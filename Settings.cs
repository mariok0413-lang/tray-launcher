using System.Text.Json;

namespace TrayAccordion;

public sealed class Settings
{
    public List<string> Roots { get; set; } = new();
    public bool StartWithWindows { get; set; }
    public bool LocationNoticeShown { get; set; }

    // Panel state (StowBoard port, PORTING-DESIGN §4.0). Values use
    // the Mac version's ActivePanel raw values ("folder", "link",
    // "memo", "favorites", "search") so the two apps' data stays
    // comparable. Missing fields in older settings.json files fall
    // back to these defaults, so existing users are unaffected.
    public string ActivePanel { get; set; } = "folder";
    public string? DismissedUpdateVersion { get; set; }

    // Folder panel view mode: "columns" (the Finder-style column
    // view) or "tree" (one list with the whole hierarchy under the
    // selected root expanded, added as a trial in v0.6.25).
    public string FolderViewMode { get; set; } = "columns";
    public string? SelectedMemoFolderId { get; set; }

    // The app version that ran last time (e.g. "0.6.13"). When it
    // differs from the current version at startup, the previous
    // process was the old version that just applied an in-app
    // update, so the panel opens once as the visible sign the
    // update landed (see UpdateCue). Null on the first ever run,
    // which only records the version.
    public string? LastRunVersion { get; set; }

    // The day this app was first used, and whether the one-time
    // review notice (two weeks later) was already answered.
    public DateTime? FirstUse { get; set; }
    public bool ReviewNoticeDone { get; set; }

    private static string Dir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TrayAccordion");

    // The %AppData%\TrayAccordion folder, shared with the per-panel
    // data stores (LinkStore, and MemoStore in a later stage).
    internal static string DataDirectory => Dir;

    private static string FilePath => Path.Combine(Dir, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath));
                // Any readable settings file is honored as-is —
                // including an empty Roots list, which means the
                // user removed every root on purpose. Falling back
                // to the defaults here would resurrect them all on
                // the next launch.
                if (s is not null) return s;
            }
        }
        catch { /* fall through to defaults */ }

        var defaults = new Settings();
        var candidates = new[]
        {
            Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolder.MyMusic,
            Environment.SpecialFolder.MyVideos,
        };
        foreach (var c in candidates)
        {
            var p = Environment.GetFolderPath(c);
            if (!string.IsNullOrEmpty(p) && Directory.Exists(p) && !defaults.Roots.Contains(p))
                defaults.Roots.Add(p);
        }
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        if (Directory.Exists(downloads) && !defaults.Roots.Contains(downloads))
            defaults.Roots.Insert(Math.Min(2, defaults.Roots.Count), downloads);
        return defaults;
    }

    public void Save()
    {
        try
        {
            AtomicFile.WriteAllText(FilePath,
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* ignore */ }
    }
}
