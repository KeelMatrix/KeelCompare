using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit.Rendering;

namespace KeelCompare.Windows;

/// <summary>Projects Unicode separators as line breaks without modifying the text document.</summary>
internal sealed class UnicodeBreakGenerator : VisualLineElementGenerator
{
    private int _searchedFrom;
    private int _nextBreak;

    public override void StartGeneration(ITextRunConstructionContext context)
    {
        base.StartGeneration(context);
        _searchedFrom = int.MaxValue;
        _nextBreak = -1;
    }

    public override int GetFirstInterestedOffset(int startOffset)
    {
        // Other generators (for example spaces and tabs) may repeatedly ask
        // about the same suffix. Search each part of the source line only once.
        if (startOffset >= _searchedFrom && (_nextBreak < 0 || _nextBreak >= startOffset))
            return _nextBreak;

        int end = CurrentContext.VisualLine.LastDocumentLine.EndOffset;
        _searchedFrom = startOffset;
        _nextBreak = startOffset < end
            ? CurrentContext.Document.IndexOfAny(UnicodeLineBreaks.Characters, startOffset, end - startOffset)
            : -1;
        return _nextBreak;
    }

    public override VisualLineElement ConstructElement(int offset)
    {
        char separator = CurrentContext.Document.GetCharAt(offset);
        bool atLineEnd = offset + 1 == CurrentContext.VisualLine.LastDocumentLine.EndOffset;
        string marker = CurrentContext.TextView.Options.ShowEndOfLine ? separator switch
        {
            '\u0085' => "[NEL]",
            '\u2028' => "[LS]",
            _ => "[PS]"
        } : string.Empty;

        // WPF recognizes LS as a hard line break. A zero-width character
        // preserves an empty visual row when this break ends an editor line.
        string display = marker + '\u2028' + (atLineEnd ? "\u200B" : string.Empty);
        return new BreakElement(display);
    }

    private sealed class BreakElement(string display) : VisualLineElement(display.Length, 1)
    {
        public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
        {
            int start = startVisualColumn - VisualColumn;
            return new TextCharacters(display, start, display.Length - start, TextRunProperties);
        }

        public override bool IsWhitespace(int visualColumn) => true;
    }
}
