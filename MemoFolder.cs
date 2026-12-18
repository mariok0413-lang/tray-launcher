using System.Text.Json.Serialization;

namespace TrayAccordion;

/// A folder grouping memos in the メモ panel, shown as a chip
/// above the list. Single-level only (the user's call, same as
/// the Mac version): ParentId stays in the data for format
/// compatibility and is always null. Mirrors the Mac version's
/// MemoFolder field for field, including the JSON keys.
public sealed class MemoFolder
{
    [JsonPropertyName("id")]
    public Guid Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("parentId")]
    public Guid? ParentId { get; set; }
}
