using System.Text.Json;

namespace TrayAccordion;

/// Loads and saves the link panel's bookmarks as links.json in
/// %AppData%\TrayAccordion (PORTING-DESIGN §4.0: one JSON file per
/// kind of data, like the Mac version's per-key UserDefaults).
/// Saves happen on every edit, the same policy as Settings.Save();
/// failures are swallowed so a disk hiccup never takes the panel
/// down with it.
public sealed class LinkStore
{
    public List<LinkItem> Items { get; private set; } = new();

    private static string FilePath => Path.Combine(Settings.DataDirectory, "links.json");

    public static LinkStore Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var items = JsonSerializer.Deserialize<List<LinkItem>>(File.ReadAllText(FilePath));
                if (items is not null) return new LinkStore { Items = items };
            }
        }
        catch { /* fall through to an empty list */ }
        return new LinkStore();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Settings.DataDirectory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(Items,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* ignore */ }
    }
}
