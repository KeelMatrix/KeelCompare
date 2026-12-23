using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace KeelCompare.Windows;

/// <summary>Display-only space before the next physical line, or after an unterminated final line.</summary>
internal sealed class AlignmentSpacerGenerator : VisualLineElementGenerator
{
    private int[] _offsets = [];
    private Dictionary<int, int> _rows = [];
    private bool _tail;

    public int RowsAt(int offset) => _rows.GetValueOrDefault(offset);

    public void Apply(TextView view, Dictionary<int, int> rows, bool tail)
    {
        if (_rows.Count == 0 && rows.Count == 0)
            return;

        var old = _offsets;
        _rows = rows;
        _offsets = rows.Keys.Order().ToArray();
        _tail = tail;
        view.Redraw();
        // AvalonEdit estimates offscreen line heights until they are formatted.
        foreach (int offset in old.Union(_offsets).Take(512))
            if (offset <= view.Document.TextLength && view.ActualWidth > 0)
                view.GetOrConstructVisualLine(view.Document.GetLineByOffset(offset));
    }

    public override int GetFirstInterestedOffset(int startOffset)
    {
        int index = Array.BinarySearch(_offsets, startOffset);
        if (index < 0)
            index = ~index;
        return index < _offsets.Length && _offsets[index] <= CurrentContext.VisualLine.LastDocumentLine.EndOffset
            ? _offsets[index] : -1;
    }

    public override VisualLineElement ConstructElement(int offset)
    {
        bool end = offset == CurrentContext.VisualLine.LastDocumentLine.EndOffset;
        bool tail = _tail && offset == CurrentContext.Document.TextLength;
        return new Spacer(_rows[offset], end, tail);
    }

    // Each chunk uses one empty object and one hard break. This avoids formatting
    // thousands of empty text lines when a large block exists on only one side.
    private const int ChunkSize = 4096;
    private sealed class Spacer(int rows, bool end, bool tail)
        : VisualLineElement(((rows - 1) / ChunkSize + 1) * 2 + (end && !tail ? 1 : 0), 0)
    {
        private int Caret => tail ? VisualColumn : VisualColumn + VisualLength;
        public override int GetVisualColumn(int relativeTextOffset) => Caret;
        public override int GetRelativeOffset(int visualColumn) => RelativeTextOffset;
        public override bool HandlesLineBorders => true;
        public override int GetNextCaretPosition(int visualColumn, LogicalDirection direction, CaretPositioningMode mode) =>
            (direction == LogicalDirection.Forward ? visualColumn < Caret : visualColumn > Caret) ? Caret : -1;

        public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
        {
            int start = startVisualColumn - VisualColumn;
            if (end && !tail && start == VisualLength - 1)
                return new TextCharacters("\u200B", TextRunProperties);
            if (start % 2 == (tail ? 0 : 1))
                return new TextCharacters("\u2028", TextRunProperties);
            int count = Math.Min(rows - start / 2 * ChunkSize, ChunkSize);
            return new EmptyRun(TextRunProperties, count, context.TextView);
        }
    }

    private sealed class EmptyRun(TextRunProperties properties, int count, TextView view) : TextEmbeddedObject
    {
        public override CharacterBufferReference CharacterBufferReference => default;
        public override int Length => 1;
        public override TextRunProperties Properties => properties;
        public override LineBreakCondition BreakBefore => LineBreakCondition.BreakRestrained;
        public override LineBreakCondition BreakAfter => LineBreakCondition.BreakRestrained;
        public override bool HasFixedSize => true;
        public override TextEmbeddedObjectMetrics Format(double remainingParagraphWidth) =>
            new(0, count * view.DefaultLineHeight, (count - 1) * view.DefaultLineHeight + view.DefaultBaseline);
        public override Rect ComputeBoundingBox(bool rightToLeft, bool sideways) => new();
        public override void Draw(DrawingContext drawingContext, Point origin, bool rightToLeft, bool sideways) { }
    }
}
