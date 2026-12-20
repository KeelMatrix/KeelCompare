namespace KeelCompare.Core;

public interface ITextComparer
{
    /// <summary>
    /// Compares immutable input snapshots. All ranges refer to the original strings.
    /// </summary>
    ComparisonResult Compare(
        string left,
        string right,
        ComparisonOptions options,
        CancellationToken cancellationToken = default);
}

/// <summary>Zero-based UTF-16 offsets, with an exclusive end. Empty ranges are insertion points.</summary>
public readonly record struct TextRange(int Start, int Length)
{
    public int End => Start + Length;
}

/// <summary>Original zero-based lines and their full text, including any terminators.</summary>
public readonly record struct LineRange(int Start, int Count, TextRange Text);

/// <summary>An empty left range denotes an addition, an empty right range a removal.</summary>
public readonly record struct LineChange(LineRange Left, LineRange Right);
