namespace KeelCompare.Core;

public interface ITextComparer
{
    /// <summary>
    /// Returns changed blocks in document order, relative to the original texts.
    /// An empty list means the inputs match under the selected options.
    /// </summary>
    IReadOnlyList<LineChange> Compare(
        string left,
        string right,
        ComparisonOptions options,
        CancellationToken cancellationToken);
}

/// <summary>A zero-based line range. A count of zero marks an insertion point.</summary>
public readonly record struct LineRange(int Start, int Count);

/// <summary>An empty left range denotes an addition, an empty right range a removal.</summary>
public readonly record struct LineChange(LineRange Left, LineRange Right);
