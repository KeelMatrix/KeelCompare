using System.Collections.Immutable;
using KeelCompare.Core;

namespace KeelCompare.Application;

public enum ComparisonSide { Left, Right }

public enum AlignedRowKind { Equal, Ignored, Added, Removed, Replaced }

/// <summary>Line indices in the original documents. A value of -1 represents a gap.</summary>
public readonly record struct AlignedRow(int LeftLine, int RightLine, int ChangeIndex, AlignedRowKind Kind);

/// <summary>Immutable row alignment and offset mapping for a single comparison result.</summary>
public sealed class LineAlignment
{
    private readonly int[] _leftRows;
    private readonly int[] _rightRows;
    private readonly int[] _changeRows;

    private LineAlignment(ComparisonResult comparison, TextLineIndex left, TextLineIndex right,
        ImmutableArray<AlignedRow> rows, int[] leftRows, int[] rightRows, int[] changeRows)
    {
        Comparison = comparison;
        Left = left;
        Right = right;
        Rows = rows;
        _leftRows = leftRows;
        _rightRows = rightRows;
        _changeRows = changeRows;
    }

    public ComparisonResult Comparison { get; }
    public TextLineIndex Left { get; }
    public TextLineIndex Right { get; }
    public ImmutableArray<AlignedRow> Rows { get; }

    public static LineAlignment Create(ComparisonResult comparison, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        var left = TextLineIndex.Create(comparison.Left, cancellationToken);
        var right = comparison.Status == ComparisonStatus.Identical ? left
            : TextLineIndex.Create(comparison.Right, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var rows = ImmutableArray.CreateBuilder<AlignedRow>(Math.Max(left.Lines.Length, right.Lines.Length));
        var leftRows = new int[left.Lines.Length];
        var rightRows = new int[right.Lines.Length];
        var changeRows = new int[comparison.Changes.Length];
        bool ignoreBlank = comparison.Options.IgnoreBlankLines;
        int a = 0, b = 0;
        for (int index = 0; index < comparison.Changes.Length; index++)
        {
            var change = comparison.Changes[index];
            AppendUntil(change.Left.Start, change.Right.Start, -1);
            changeRows[index] = rows.Count;
            // An ending change can turn a whole document into one replacement.
            // Find interior anchors without changing the actual comparison or its block ranges.
            if (!comparison.Options.IgnoreLineEndings && change.Left.Count > 0 && change.Right.Count > 0 &&
                (change.Left.Count > 1 || change.Right.Count > 1) && DifferentEndings(change))
            {
                var l = change.Left.Text;
                var r = change.Right.Text;
                var anchors = new TextComparer().Compare(left.Text.Substring(l.Start, l.Length),
                    right.Text.Substring(r.Start, r.Length), comparison.Options with { IgnoreLineEndings = true }, cancellationToken);
                foreach (var part in anchors.Changes)
                {
                    int x = change.Left.Start + part.Left.Start;
                    int y = change.Right.Start + part.Right.Start;
                    AppendUntil(x, y, index);
                    AppendUntil(x + part.Left.Count, y + part.Right.Count, index);
                }
            }
            AppendUntil(change.Left.Start + change.Left.Count, change.Right.Start + change.Right.Count, index);
        }
        AppendUntil(left.Lines.Length, right.Lines.Length, -1);
        cancellationToken.ThrowIfCancellationRequested();
        return new LineAlignment(comparison, left, right, rows.DrainToImmutable(), leftRows, rightRows, changeRows);

        bool DifferentEndings(LineChange change)
        {
            for (int i = 0; i < Math.Min(change.Left.Count, change.Right.Count); i++)
            {
                if ((i & 1023) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                var x = left.Lines[change.Left.Start + i].Ending;
                var y = right.Lines[change.Right.Start + i].Ending;
                if (!left.Text.AsSpan(x.Start, x.Length).SequenceEqual(right.Text.AsSpan(y.Start, y.Length)))
                    return true;
            }
            return false;
        }

        void AppendUntil(int leftEnd, int rightEnd, int changeIndex)
        {
            while (a < leftEnd || b < rightEnd)
            {
                if ((rows.Count & 1023) == 0)
                    cancellationToken.ThrowIfCancellationRequested();

                bool blankLeft = ignoreBlank && a < leftEnd && left.Lines[a].IsBlank;
                bool blankRight = ignoreBlank && b < rightEnd && right.Lines[b].IsBlank;
                bool takeLeft = a < leftEnd && (blankLeft || !blankRight);
                bool takeRight = b < rightEnd && (blankRight || !blankLeft);
                int leftLine = takeLeft ? a++ : -1;
                int rightLine = takeRight ? b++ : -1;
                if (takeLeft)
                    leftRows[leftLine] = rows.Count;
                if (takeRight)
                    rightRows[rightLine] = rows.Count;

                var kind = blankLeft || blankRight ? AlignedRowKind.Ignored
                    : changeIndex < 0 ? AlignedRowKind.Equal
                    : !takeLeft ? AlignedRowKind.Added
                    : !takeRight ? AlignedRowKind.Removed
                    : AlignedRowKind.Replaced;
                rows.Add(new AlignedRow(leftLine, rightLine, changeIndex, kind));
            }
        }
    }

    public int FirstRowOfChange(int index) => _changeRows[index];

    public int RowAtOffset(ComparisonSide side, int offset)
    {
        var lines = side == ComparisonSide.Left ? Left : Right;
        var mapping = side == ComparisonSide.Left ? _leftRows : _rightRows;
        int line = lines.FindLine(offset);
        return line < mapping.Length ? mapping[line] : mapping.Length == 0 ? 0 : mapping[^1] + 1;
    }

    /// <summary>Returns the next real line at or after a row, or EOF if the remaining rows are gaps.</summary>
    public int OffsetAtRow(ComparisonSide side, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(row, Rows.Length);
        var lines = side == ComparisonSide.Left ? Left : Right;
        var mapping = side == ComparisonSide.Left ? _leftRows : _rightRows;
        int line = Array.BinarySearch(mapping, row);
        if (line < 0)
            line = ~line;
        return line < mapping.Length ? lines.Lines[line].Start : lines.Text.Length;
    }

    public int MapOffset(ComparisonSide from, int offset) =>
        OffsetAtRow(from == ComparisonSide.Left ? ComparisonSide.Right : ComparisonSide.Left,
            RowAtOffset(from, offset));
}
