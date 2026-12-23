using ICSharpCode.AvalonEdit.Rendering;
using KeelCompare.Application;
using KeelCompare.Core;

namespace KeelCompare.Windows;

public partial class MainWindow
{
    private (LineAlignment? Alignment, double LeftWidth, double RightWidth, int Zoom, bool Wrap, bool Whitespace) _spacing;
    private readonly Dictionary<int, int> _leftHeights = [];
    private readonly Dictionary<int, int> _rightHeights = [];

    private void RefreshSpacing()
    {
        var alignment = LinkScrollingCheck.IsChecked == true ? _displayedAlignment : null;
        var left = LeftEditor.TextArea.TextView;
        var right = RightEditor.TextArea.TextView;
        var key = (alignment, left.ActualWidth, right.ActualWidth, _appearance.ZoomPercent,
            _appearance.WordWrap, _appearance.ShowWhitespace);
        bool changed = key != _spacing;
        if (changed)
        {
            _spacing = key;
            _leftHeights.Clear();
            _rightHeights.Clear();
        }
        if (alignment is null)
        {
            LeftEditor.Spacers.Apply(left, [], false);
            RightEditor.Spacers.Apply(right, [], false);
            return;
        }

        if (_reviewMode || left.ActualWidth <= 0 || right.ActualWidth <= 0)
        {
            _spacing = default;
            return;
        }

        if (_appearance.WordWrap)
        {
            // Keep formatting bounded for large inputs. Measure both sides of newly visible rows.
            if (alignment.Rows.Length <= 512 && changed)
            {
                foreach (var row in alignment.Rows)
                    MeasureRow(row);
            }
            else if (alignment.Rows.Length > 512)
            {
                MeasureVisible(left, ComparisonSide.Left);
                MeasureVisible(right, ComparisonSide.Right);
            }
        }
        if (!changed)
            return;

        Dictionary<int, int> leftPads = [], rightPads = [];
        int a = 0, b = 0;
        foreach (var row in alignment.Rows)
        {
            int l = row.LeftLine < 0 ? 0 : _leftHeights.GetValueOrDefault(row.LeftLine, 1);
            int r = row.RightLine < 0 ? 0 : _rightHeights.GetValueOrDefault(row.RightLine, 1);
            if (l > 0)
                a = alignment.Left.Lines[row.LeftLine].End;
            if (r > 0)
                b = alignment.Right.Lines[row.RightLine].End;
            Pad(a, b, l, r);
        }

        // A terminal separator leaves an extra editable caret row in AvalonEdit.
        bool leftTail = HasUnterminatedLine(alignment.Left);
        bool rightTail = HasUnterminatedLine(alignment.Right);
        Pad(a, b, leftTail ? 0 : 1, rightTail ? 0 : 1);
        LeftEditor.Spacers.Apply(left, leftPads, leftTail);
        RightEditor.Spacers.Apply(right, rightPads, rightTail);
        QueueScrollLink(_scrollSource ?? ActiveEditor);

        static bool HasUnterminatedLine(TextLineIndex lines) =>
            lines.Lines.Length != 0 && lines.Lines[^1].Ending.Length == 0;

        void Pad(int x, int y, int l, int r)
        {
            if (l < r)
                leftPads[x] = leftPads.GetValueOrDefault(x) + r - l;
            if (r < l)
                rightPads[y] = rightPads.GetValueOrDefault(y) + l - r;
        }

        void MeasureVisible(TextView view, ComparisonSide side)
        {
            if (!view.VisualLinesValid)
                return;
            foreach (var visual in view.VisualLines)
            {
                int start = alignment.RowAtOffset(side, visual.FirstDocumentLine.Offset);
                int end = alignment.RowAtOffset(side, visual.LastDocumentLine.EndOffset);
                for (int i = start; i <= end && i < alignment.Rows.Length; i++)
                    MeasureRow(alignment.Rows[i]);
            }
        }

        void MeasureRow(AlignedRow row)
        {
            Measure(LeftEditor, alignment.Left, row.LeftLine, _leftHeights);
            Measure(RightEditor, alignment.Right, row.RightLine, _rightHeights);
        }

        void Measure(ComparisonEditor editor, TextLineIndex lines, int index, Dictionary<int, int> heights)
        {
            if (index < 0 || heights.ContainsKey(index))
                return;
            var line = lines.Lines[index];
            var view = editor.TextArea.TextView;
            var docLine = editor.Document.GetLineByOffset(line.Start);
            var visual = view.GetOrConstructVisualLine(docLine);
            double Top(int offset) => visual.GetVisualPosition(visual.GetVisualColumn(offset - docLine.Offset),
                VisualYPosition.LineTop).Y;
            double bottom = line.ContentEnd < docLine.EndOffset
                ? Top(line.End) - editor.Spacers.RowsAt(line.End) * view.DefaultLineHeight
                : visual.VisualTop + visual.Height;
            if (line.End == lines.Text.Length && line.End == line.ContentEnd)
                bottom -= editor.Spacers.RowsAt(line.End) * view.DefaultLineHeight;
            int count = Math.Max(1, (int)Math.Round((bottom - Top(line.Start)) / view.DefaultLineHeight));
            heights.Add(index, count);
            changed |= count > 1;
        }
    }
}
