using KeelCompare.Application;

namespace KeelCompare.Windows.Tests;

internal sealed class TestFileInteraction : IFileInteraction
{
    public string[]? OpenPaths { get; set; }
    public string? SavePath { get; set; }
    public string? Error { get; private set; }
    public string? Clipboard { get; private set; }
    public UnsavedDecision Decision { get; set; } = UnsavedDecision.Discard;
    public CloseDecision CloseChoice { get; set; } = CloseDecision.DiscardAll;
    public int ClosePrompts { get; private set; }
    public CloseDecision ConfirmClose(PaneDocumentInfo left, PaneDocumentInfo right)
    {
        ClosePrompts++;
        return CloseChoice;
    }
    public string[]? ChooseOpenFiles(bool pair) => OpenPaths;
    public string? ChooseSavePath(string suggestedPath, FileSaveKind kind) => SavePath;
    public UnsavedDecision ConfirmUnsaved(PaneDocumentInfo document, ComparisonSide side) => Decision;
    public bool ConfirmOverwrite(string path, bool changedExternally) => true;
    public void ShowError(string message) => Error = message;
    public void CopyText(string text) => Clipboard = text;
}
