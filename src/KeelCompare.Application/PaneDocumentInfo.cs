namespace KeelCompare.Application;

/// <summary>File association and dirty state for one editable buffer.</summary>
public sealed record PaneDocumentInfo(string? Path, TextFileEncoding Encoding, FileVersion? Version,
    bool IsDirty, string LineEndings, long LoadGeneration)
{
    public string DisplayName => (Path is null ? "Untitled" : System.IO.Path.GetFileName(Path)) + (IsDirty ? " *" : "");
    public string Description => $"{Encoding.DisplayName()} · {LineEndings}";
}
