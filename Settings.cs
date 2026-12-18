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
    public string? SelectedMemoFolderId { get; set; }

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
                if (s is not null && s.Roots.Count > 0) return s;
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
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* ignore */ }
    }
}
