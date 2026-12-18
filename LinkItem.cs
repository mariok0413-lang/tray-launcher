using System.Text.Json.Serialization;

namespace TrayAccordion;

/// One bookmark in the リンク panel: a name, the URL string as
/// typed (opened in the default browser on double-click), and a
/// free-form tag shown next to the name — empty means no tag.
/// Mirrors the Mac version's LinkItem (LauncherModel.swift) field
/// for field, including the JSON keys, so a links.json written by
/// either app reads the same.
public sealed class LinkItem
{
    [JsonPropertyName("id")]
    public Guid Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("url")]
    public string Url { get; set; } = "";

    [JsonPropertyName("tag")]
    public string Tag { get; set; } = "";
}
