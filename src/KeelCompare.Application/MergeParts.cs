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
            foreach (var change in alignment.Comparison.CompareWordParts(changeIndex, cancellationToken).Changes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                parts.Add(new MergePart(change));
            }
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
