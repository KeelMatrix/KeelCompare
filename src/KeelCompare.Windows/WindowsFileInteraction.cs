using System.IO;
using System.Windows;
using KeelCompare.Application;
using Microsoft.Win32;

namespace KeelCompare.Windows;

internal sealed class WindowsFileInteraction(MainWindow owner) : IFileInteraction
{
    public CloseDecision ConfirmClose(PaneDocumentInfo left, PaneDocumentInfo right) => owner.AskAboutDrafts(left, right);

    public string[]? ChooseOpenFiles(bool pair)
    {
        var dialog = new OpenFileDialog
        {
            Title = pair ? "Select two text files for the left and right panes" : "Open text file",
            Multiselect = pair,
            CheckFileExists = true,
            Filter = "All files|*.*|Text files|*.txt;*.log;*.csv;*.json;*.xml;*.md"
        };
        return dialog.ShowDialog(owner) == true ? dialog.FileNames : null;
    }

    public string? ChooseSavePath(string suggestedPath, FileSaveKind kind)
    {
        var dialog = new SaveFileDialog
        {
            Title = kind == FileSaveKind.Text ? "Save text as" : "Export comparison report",
            FileName = Path.GetFileName(suggestedPath),
            DefaultExt = kind == FileSaveKind.HtmlReport ? ".html" : ".txt",
            Filter = kind == FileSaveKind.HtmlReport ? "HTML report|*.html;*.htm"
                : "Text files|*.txt|All files|*.*",
            AddExtension = true,
            CheckPathExists = true,
            OverwritePrompt = false
        };
        if (Path.GetDirectoryName(suggestedPath) is { Length: > 0 } directory && Directory.Exists(directory))
            dialog.InitialDirectory = directory;
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public UnsavedDecision ConfirmUnsaved(PaneDocumentInfo document, ComparisonSide side)
    {
        string name = document.Path ?? "Untitled text";
        return MessageBox.Show(owner, $"Save changes in the {side.ToString().ToLowerInvariant()} pane before continuing?\n\n{name}\n\nYes — Save\nNo — Discard\nCancel — Keep editing",
            "Unsaved text", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) switch
        {
            MessageBoxResult.Yes => UnsavedDecision.Save,
            MessageBoxResult.No => UnsavedDecision.Discard,
            _ => UnsavedDecision.Cancel
        };
    }

    public bool ConfirmOverwrite(string path, bool changedExternally) =>
        MessageBox.Show(owner, changedExternally
            ? $"The file has changed or been removed on disk. Save the current text to this path anyway?\n\n{path}"
            : $"Replace the existing file?\n\n{path}",
            "Confirm save", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    public void ShowError(string message) =>
        MessageBox.Show(owner, message, "KeelCompare", MessageBoxButton.OK, MessageBoxImage.Error);

    public void CopyText(string text) => Clipboard.SetText(text, TextDataFormat.UnicodeText);
}
