using System.Collections.Immutable;
using KeelCompare.Core;

namespace KeelCompare.Application;

public enum MergeGranularity { Lines, Words }

public readonly record struct MergePart(TextChange Ranges, int RowIndex = -1);

/// <summary>Selectable changes from one immutable comparison snapshot.</summary>
public sealed class MergeParts
{
    private MergeParts(LineAlignment alignment, int changeIndex, MergeGranularity granularity, ImmutableArray<MergePart> parts)
    {
        Alignment = alignment;
        ChangeIndex = changeIndex;
        Granularity = granularity;
        Parts = parts;
    }

    public LineAlignment Alignment { get; }
    public int ChangeIndex { get; }
    public MergeGranularity Granularity { get; }
    public ImmutableArray<MergePart> Parts { get; }

    public static MergeParts Create(LineAlignment alignment, int changeIndex, MergeGranularity granularity,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        ArgumentOutOfRangeException.ThrowIfNegative(changeIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(changeIndex, alignment.Comparison.Changes.Length);
        cancellationToken.ThrowIfCancellationRequested();
        var parts = ImmutableArray.CreateBuilder<MergePart>();
        if (granularity == MergeGranularity.Words)
        {
            AppendWordParts(alignment, changeIndex, parts, cancellationToken);
        }
        else
        {
            for (int i = alignment.FirstRowOfChange(changeIndex); i < alignment.Rows.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = alignment.Rows[i];
                if (row.ChangeIndex != changeIndex)
                    break;
                if (row.Kind == AlignedRowKind.Ignored)
                    continue;
                var left = row.LeftLine >= 0 ? alignment.Left.Lines[row.LeftLine].Text
                    : new TextRange(alignment.OffsetAtRow(ComparisonSide.Left, i), 0);
                var right = row.RightLine >= 0 ? alignment.Right.Lines[row.RightLine].Text
                    : new TextRange(alignment.OffsetAtRow(ComparisonSide.Right, i), 0);
                parts.Add(new MergePart(new TextChange(left, right), i));
            }
        }
        return new MergeParts(alignment, changeIndex, granularity, parts.DrainToImmutable());
    }

    private static void AppendWordParts(LineAlignment alignment, int changeIndex, ImmutableArray<MergePart>.Builder parts,
        CancellationToken cancellationToken)
    {
        var changes = alignment.Comparison.CompareWordParts(changeIndex, cancellationToken).Changes;
        for (int i = 0; i < changes.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var first = changes[i];
            if (first.Left.Length > 0 && first.Right.Length > 0)
            {
                parts.Add(new MergePart(first));
                i++;
                continue;
            }

            // A missing word usually includes a changed separator. Keep it
            // with that word so copying or removing one word keeps neighbors
            // separated. Standalone spaces and line endings remain selectable.
            bool fromLeft = first.Left.Length > 0;
            string source = fromLeft ? alignment.Left.Text : alignment.Right.Text;
            TextRange sourceRange = Source(first);
            int end = i + 1;
            while (end < changes.Length && Gap(changes[end]) == Gap(first) &&
                Source(changes[end - 1]).End == Source(changes[end]).Start &&
                Source(changes[end]).Length > 0 &&
                !IsEnding(Source(changes[end - 1])) && !IsEnding(Source(changes[end])))
            {
                cancellationToken.ThrowIfCancellationRequested();
                end++;
            }

            bool leadingSpace = IsSpace(sourceRange);
            while (i < end)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var range = Source(changes[i++]);
                if (leadingSpace && IsSpace(range) && i < end)
                    range = Combine(range, Source(changes[i++]));
                if (i < end && !IsSpace(range) && IsSpace(Source(changes[i])) &&
                    (!leadingSpace || i == end - 1))
                    range = Combine(range, Source(changes[i++]));
                var gap = Gap(first);
                parts.Add(new MergePart(fromLeft ? new TextChange(range, gap) : new TextChange(gap, range)));
            }

            TextRange Source(TextChange change) => fromLeft ? change.Left : change.Right;
            TextRange Gap(TextChange change) => fromLeft ? change.Right : change.Left;
            bool IsSpace(TextRange range) => !IsEnding(range) && source.AsSpan(range.Start, range.Length).Trim().IsEmpty;
            bool IsEnding(TextRange range) => range.Length > 0 &&
                source[range.Start] is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029';
        }

        static TextRange Combine(TextRange a, TextRange b) => new(a.Start, b.End - a.Start);
    }

    public TextEdit CreateEdit(int partIndex, ComparisonSide destination)
    {
        var part = Parts[partIndex];
        if (Granularity == MergeGranularity.Lines)
            return ChangeTransfer.CreateLine(Alignment, part.RowIndex, destination);

        bool toLeft = destination == ComparisonSide.Left;
        var source = toLeft ? Alignment.Right.Text : Alignment.Left.Text;
        var sourceRange = toLeft ? part.Ranges.Right : part.Ranges.Left;
        var destinationRange = toLeft ? part.Ranges.Left : part.Ranges.Right;
        return new TextEdit(destinationRange, source.Substring(sourceRange.Start, sourceRange.Length));
    }
}
