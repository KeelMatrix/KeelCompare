using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using KeelCompare.Core;

namespace KeelCompare.Windows;

/// <summary>A plain-text editor that preserves the clipboard's text and line endings.</summary>
public sealed class ComparisonEditor : TextEditor
{
    private readonly DiffHighlighter _highlighter;
    private readonly Func<string> _readClipboard;
    private readonly Action<string> _writeClipboard;

    public ComparisonEditor() : this(
        () => Clipboard.GetText(TextDataFormat.UnicodeText),
        text => Clipboard.SetText(text, TextDataFormat.UnicodeText))
    {
    }

    internal ComparisonEditor(Func<string> readClipboard, Action<string> writeClipboard)
    {
        _readClipboard = readClipboard;
        _writeClipboard = writeClipboard;
        Options.ConvertTabsToSpaces = false;
        Options.CutCopyWholeLine = false;
        Options.EnableRectangularSelection = false;
        Options.AllowToggleOverstrikeMode = false;
        Options.EnableHyperlinks = false;
        Options.EnableEmailHyperlinks = false;
        Options.EnableTextDragDrop = false;
        TextArea.IndentationStrategy = null;

        _highlighter = new DiffHighlighter(TextArea.TextView);
        TextArea.TextView.BackgroundRenderers.Add(_highlighter);
        TextArea.LeftMargins.Insert(0, _highlighter.Margin);

        CommandManager.AddPreviewCanExecuteHandler(TextArea, OnClipboardCanExecute);
        CommandManager.AddPreviewExecutedHandler(TextArea, OnClipboardExecuted);
        ContextMenu = CreateEditMenu();
    }

    // Assigning Text would clear the editor's undo history.
    internal void ReplaceContents(string text)
    {
        if (string.Equals(Text, text, StringComparison.Ordinal))
            return;

        int caret = CaretOffset;
        using (Document.RunUpdate())
        {
            Document.Replace(0, Document.TextLength, text);
            TextArea.ClearSelection();
            CaretOffset = Math.Min(caret, Document.TextLength);
        }
    }

    internal void InsertPlainText(string text)
    {
        if (text.Length == 0)
            return;

        TextArea.Selection.ReplaceSelectionWithText(text);
        TextArea.Caret.BringCaretToView();
    }

    internal void ShowComparison(ComparisonResult? comparison, int selectedIndex,
        WordComparison? words, bool isLeft) =>
        _highlighter.Update(comparison, selectedIndex, words, isLeft);

    internal void Reveal(int offset)
    {
        if (ActualHeight <= 0 || ActualWidth <= 0)
            return;

        var location = Document.GetLocation(Math.Clamp(offset, 0, Document.TextLength));
        ScrollTo(location.Line, location.Column);
    }

    private void OnClipboardCanExecute(object sender, CanExecuteRoutedEventArgs e)
    {
        if (e.Command == ApplicationCommands.Paste)
        {
            e.CanExecute = !IsReadOnly;
            e.Handled = true;
        }
        else if (e.Command == ApplicationCommands.Copy || e.Command == ApplicationCommands.Cut)
        {
            e.CanExecute = SelectionLength > 0 && (e.Command == ApplicationCommands.Copy || !IsReadOnly);
            e.Handled = true;
        }
    }

    private void OnClipboardExecuted(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Command != ApplicationCommands.Paste && e.Command != ApplicationCommands.Copy &&
            e.Command != ApplicationCommands.Cut)
            return;

        e.Handled = true;
        try
        {
            if (e.Command == ApplicationCommands.Paste)
            {
                if (!IsReadOnly)
                {
                    InsertPlainText(_readClipboard());
                    TextArea.Focus();
                }
            }
            else if (SelectionLength > 0)
            {
                _writeClipboard(SelectedText);
                if (e.Command == ApplicationCommands.Cut && !IsReadOnly)
                    TextArea.Selection.ReplaceSelectionWithText(string.Empty);
            }
        }
        catch (ExternalException)
        {
            MessageBox.Show(Window.GetWindow(this), "The clipboard is unavailable. Try again.",
                "KeelCompare", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private ContextMenu CreateEditMenu()
    {
        var menu = new ContextMenu();
        void Add(string label, RoutedCommand command) =>
            menu.Items.Add(new MenuItem { Header = label, Command = command, CommandTarget = TextArea });

        Add("_Undo", ApplicationCommands.Undo);
        Add("_Redo", ApplicationCommands.Redo);
        menu.Items.Add(new Separator());
        Add("Cu_t", ApplicationCommands.Cut);
        Add("_Copy", ApplicationCommands.Copy);
        Add("_Paste", ApplicationCommands.Paste);
        menu.Items.Add(new Separator());
        Add("Select _all", ApplicationCommands.SelectAll);
        return menu;
    }
}
