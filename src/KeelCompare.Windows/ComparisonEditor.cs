using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using KeelCompare.Application;
using KeelCompare.Core;
using TextChange = KeelCompare.Core.TextChange;

namespace KeelCompare.Windows;

/// <summary>A plain-text editor that preserves the clipboard's text and line endings.</summary>
public sealed class ComparisonEditor : TextEditor
{
    private static readonly DependencyPropertyKey CaretLineNumberPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(CaretLineNumber), typeof(int), typeof(ComparisonEditor), new PropertyMetadata(1));

    public static readonly DependencyProperty CaretLineNumberProperty = CaretLineNumberPropertyKey.DependencyProperty;
    public int CaretLineNumber => (int)GetValue(CaretLineNumberProperty);

    private static readonly DependencyPropertyKey EmptyPromptMarginPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(EmptyPromptMargin), typeof(Thickness), typeof(ComparisonEditor), new PropertyMetadata(new Thickness(54, 11, 0, 0)));

    public static readonly DependencyProperty EmptyPromptMarginProperty = EmptyPromptMarginPropertyKey.DependencyProperty;
    public Thickness EmptyPromptMargin => (Thickness)GetValue(EmptyPromptMarginProperty);

    private readonly DiffHighlighter _highlighter;
    internal AlignmentSpacerGenerator Spacers { get; } = new();
    private readonly UnicodeLineBreaks _unicodeBreaks = new();
    private readonly UnicodeLineNumberMargin _lineNumbers;
    private TextDocument? _numberedDocument;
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

        _highlighter = new DiffHighlighter(TextArea.TextView, Spacers);
        TextArea.TextView.BackgroundRenderers.Add(_highlighter);
        TextArea.LeftMargins.Insert(0, _highlighter.Margin);
        _lineNumbers = new UnicodeLineNumberMargin(this, _unicodeBreaks);
        TextArea.LeftMargins.Insert(0, _lineNumbers);
        TextArea.TextView.ElementGenerators.Insert(0, new UnicodeBreakGenerator());
        TextArea.TextView.ElementGenerators.Insert(0, Spacers);
        DocumentChanged += (_, _) => AttachNumberedDocument();
        TextArea.Caret.PositionChanged += (_, _) => UpdateCaretLineNumber();
        AttachNumberedDocument();

        CommandManager.AddPreviewCanExecuteHandler(TextArea, OnClipboardCanExecute);
        CommandManager.AddPreviewExecutedHandler(TextArea, OnClipboardExecuted);
        ContextMenu = CreateEditMenu();
    }

    internal int PhysicalLineCount => (Document?.LineCount ?? 1) + _unicodeBreaks.Count;
    internal IEnumerable<VisibleLineNumber> VisibleLineNumbers() => _lineNumbers.VisibleNumbers();

    private void AttachNumberedDocument()
    {
        if (_numberedDocument is not null)
            _numberedDocument.Changed -= OnNumberedDocumentChanged;
        _numberedDocument = Document;
        _unicodeBreaks.Reset(_numberedDocument?.Text ?? string.Empty);
        if (_numberedDocument is not null)
            _numberedDocument.Changed += OnNumberedDocumentChanged;
        UpdateCaretLineNumber();
        _lineNumbers.OnDocumentChanged();
        UpdateEmptyPromptMargin();
    }

    private void OnNumberedDocumentChanged(object? sender, DocumentChangeEventArgs e)
    {
        _unicodeBreaks.ApplyChange(e);
        UpdateCaretLineNumber();
        _lineNumbers.OnDocumentChanged();
        UpdateEmptyPromptMargin();
    }

    private void UpdateCaretLineNumber()
    {
        int offset = Math.Clamp(CaretOffset, 0, Document?.TextLength ?? 0);
        int number = (Document?.GetLineByOffset(offset).LineNumber ?? 1) + _unicodeBreaks.CountBefore(offset);
        SetValue(CaretLineNumberPropertyKey, number);
    }

    private void UpdateEmptyPromptMargin() => SetValue(EmptyPromptMarginPropertyKey,
        new Thickness(_lineNumbers.Width + _highlighter.Margin.Width + Padding.Left + 6, Padding.Top + 3, 0, 0));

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

    internal void LoadContents(string text)
    {
        Text = text;
        TextArea.ClearSelection();
        CaretOffset = 0;
    }

    internal void InsertPlainText(string text)
    {
        if (text.Length == 0)
            return;

        TextArea.Selection.ReplaceSelectionWithText(text);
        TextArea.Caret.BringCaretToView();
    }

    internal void ApplyAppearance(PreviewAppearance appearance)
    {
        var palette = appearance.Palette;
        Background = palette.Surface;
        Foreground = palette.Ink;
        LineNumbersForeground = palette.Muted;
        FontSize = appearance.FontSize;
        WordWrap = appearance.WordWrap;
        Options.ShowSpaces = appearance.ShowWhitespace;
        Options.ShowTabs = appearance.ShowWhitespace;
        Options.ShowEndOfLine = appearance.ShowWhitespace;
        TextArea.SelectionBrush = palette.SelectionFill;
        TextArea.SelectionForeground = palette.SelectionInk;
        TextArea.SelectionBorder = new Pen(palette.SelectedInk, 1);
        TextArea.TextView.NonPrintableCharacterBrush = palette.Muted;
        _highlighter.ApplyAppearance(appearance);
        _lineNumbers.UpdateAppearance(appearance);
        UpdateEmptyPromptMargin();
    }

    internal void SelectMatch(TextRange range)
    {
        Select(range.Start, range.Length);
        CaretOffset = range.End;
        TextArea.Caret.BringCaretToView();
    }

    internal void ShowComparison(ComparisonResult? comparison, int selectedIndex,
        ImmutableDictionary<int, ImmutableArray<TextChange>> details, bool isLeft) =>
        _highlighter.Update(comparison, selectedIndex, details, isLeft);

    internal IEnumerable<int> VisibleChangeIndices() => _highlighter.VisibleChangeIndices();

    internal event Action<int>? ChangeMarkerSelected
    {
        add => _highlighter.MarkerSelected += value;
        remove => _highlighter.MarkerSelected -= value;
    }

    internal bool SelectMarkerAt(double viewportY) => _highlighter.SelectMarkerAt(viewportY);

    internal void ApplyEdit(TextEdit edit)
    {
        using (Document.RunUpdate())
        {
            Document.Replace(edit.Range.Start, edit.Range.Length, edit.Replacement);
            TextArea.ClearSelection();
            CaretOffset = edit.Range.Start + edit.Replacement.Length;
        }
    }

    internal bool TryGetTopPosition(out int offset, out double withinLine)
    {
        offset = 0;
        withinLine = 0;
        var view = TextArea.TextView;
        if (ActualHeight <= 0 || view.ActualHeight <= 0 || !view.VisualLinesValid)
            return false;

        var line = view.GetDocumentLineByVisualTop(view.VerticalOffset);
        // Formatting an off-screen line can adjust its estimated height by
        // a fraction of a pixel. Treat a nearly exposed next row as the top.
        if (line.NextLine is { } next &&
            view.GetVisualTopByDocumentLine(next.LineNumber) - view.VerticalOffset <= 0.5)
            line = next;
        offset = line.Offset;
        double top = view.GetVisualTopByDocumentLine(line.LineNumber);
        if (_unicodeBreaks.CountBefore(line.EndOffset) > _unicodeBreaks.CountBefore(line.Offset) &&
            view.GetVisualLine(line.LineNumber) is { } visual)
        {
            double y = Math.Clamp(view.VerticalOffset, visual.VisualTop, visual.VisualTop + visual.Height - 0.01);
            var textLine = visual.GetTextLineByVisualYPosition(y);
            int column = visual.GetTextLineVisualStartColumn(textLine);
            int relative = Math.Min(line.Length, visual.GetRelativeOffset(column));
            offset = _unicodeBreaks.PhysicalStart(line.Offset + relative, line.Offset);
            top = visual.GetVisualPosition(visual.GetVisualColumn(offset - line.Offset), VisualYPosition.LineTop).Y;
            int nextBreak = _unicodeBreaks.CountBefore(offset);
            if (nextBreak < _unicodeBreaks.Count && _unicodeBreaks[nextBreak] < line.EndOffset)
            {
                int following = _unicodeBreaks[nextBreak] + 1;
                double followingTop = visual.GetVisualPosition(visual.GetVisualColumn(following - line.Offset), VisualYPosition.LineTop).Y;
                if (followingTop <= view.VerticalOffset + 0.5)
                {
                    offset = following;
                    top = followingTop;
                }
            }
        }
        withinLine = Math.Max(0, view.VerticalOffset - top);
        return true;
    }

    internal void ScrollToTopPosition(int offset, double withinLine = 0)
    {
        var view = TextArea.TextView;
        if (ActualHeight <= 0 || view.ActualHeight <= 0)
            return;

        offset = Math.Clamp(offset, 0, Document.TextLength);
        var line = Document.GetLineByOffset(offset);
        double top = view.GetVisualTopByDocumentLine(line.LineNumber);
        double bottom = line.NextLine is { } next ? view.GetVisualTopByDocumentLine(next.LineNumber) : double.PositiveInfinity;
        int start = _unicodeBreaks.PhysicalStart(Math.Min(offset, line.EndOffset), line.Offset);
        int nextBreak = _unicodeBreaks.CountBefore(start);
        if (start > line.Offset || nextBreak < _unicodeBreaks.Count && _unicodeBreaks[nextBreak] < line.EndOffset)
        {
            var visual = view.GetOrConstructVisualLine(line);
            top = visual.GetVisualPosition(visual.GetVisualColumn(start - line.Offset), VisualYPosition.LineTop).Y;
            bottom = nextBreak < _unicodeBreaks.Count && _unicodeBreaks[nextBreak] < line.EndOffset
                ? visual.GetVisualPosition(visual.GetVisualColumn(_unicodeBreaks[nextBreak] + 1 - line.Offset), VisualYPosition.LineTop).Y
                : visual.VisualTop + visual.Height;
        }
        withinLine = Math.Min(withinLine, Math.Max(0, bottom - top - 0.5));
        var scroll = (IScrollInfo)view;
        double maxOffset = Math.Max(0, scroll.ExtentHeight - scroll.ViewportHeight);
        scroll.SetVerticalOffset(Math.Clamp(top + withinLine, 0, maxOffset));
    }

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
