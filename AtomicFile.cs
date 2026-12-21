namespace TrayAccordion;

/// Writes a data file without ever truncating the existing one in
/// place: the new contents go to a temp file in the same folder
/// first, then move over the target. A crash or power loss during
/// a plain File.WriteAllText could leave settings.json /
/// links.json / memos.json half-written, and the next launch
/// would silently start from empty — losing the user's data.
internal static class AtomicFile
{
    public static void WriteAllText(string path, string contents)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, contents);
        File.Move(tmp, path, overwrite: true);
    }
}
