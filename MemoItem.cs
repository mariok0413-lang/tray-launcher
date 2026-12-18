using System.Text.Json.Serialization;

namespace TrayAccordion;

/// One memo in the メモ panel. The whole memo is a single Text:
/// the first line is the title shown in the list, the rest is the
/// body shown when the row expands — the Mac version's storage
/// model (LauncherModel.swift MemoItem) field for field,
/// including the JSON keys, so a memos.json written by either app
/// reads the same.
public sealed class MemoItem
{
    [JsonPropertyName("id")]
    public Guid Id { get; set; }

    [JsonPropertyName("text")]
    public string Text { get; set; } = "";

    /// The folder this memo belongs to; null means 未整理 (unfiled).
    [JsonPropertyName("folderId")]
    public Guid? FolderId { get; set; }

    /// Everything before the first newline ("" when the text
    /// starts with one). This is what the title field edits.
    public string FirstLine
    {
        get
        {
            var i = Text.IndexOf('\n');
            return i < 0 ? Text : Text[..i];
        }
    }

    /// The title shown in the list: the first non-empty line,
    /// trimmed, or the untitled placeholder when there is none —
    /// the Mac version's MemoItem.title.
    public string Title
    {
        get
        {
            foreach (var segment in Text.Split('\n'))
            {
                if (segment.Length == 0) continue;
                var trimmed = segment.Trim();
                return trimmed.Length == 0 ? Strings.UntitledMemo : trimmed;
            }
            return Strings.UntitledMemo;
        }
    }

    /// Everything after the first newline ("" when there is
    /// none). This is what the body editor edits.
    public string Body
    {
        get
        {
            var i = Text.IndexOf('\n');
            return i < 0 ? "" : Text[(i + 1)..];
        }
    }

    /// Replaces the title line, keeping the body. A newline in
    /// the input would corrupt the title/body split, so only its
    /// first line is kept (the Mac version's memoTitleBinding).
    public void SetTitle(string value)
    {
        var nl = value.IndexOf('\n');
        var line = (nl < 0 ? value : value[..nl]).TrimEnd('\r');
        var body = Body;
        Text = body.Length == 0 ? line : line + "\n" + body;
    }

    /// Replaces the body, keeping the title line (the Mac
    /// version's memoBodyBinding).
    public void SetBody(string value)
    {
        var line = FirstLine;
        Text = value.Length == 0 ? line : line + "\n" + value;
    }
}
