using System.Collections.Immutable;

namespace KeelCompare.Core;

public enum ComparisonStatus
{
    Identical,
    EqualWithFilters,
    Different
}

public sealed class ComparisonResult
{
    public string Left { get; }
    public string Right { get; }
    public ComparisonOptions Options { get; }
    public ComparisonStatus Status { get; }
    public ImmutableArray<LineChange> Changes { get; }

    internal ComparisonResult(string left, string right, ComparisonOptions options,
        ComparisonStatus status, ImmutableArray<LineChange> changes)
    {
        Left = left;
        Right = right;
        Options = options;
        Status = status;
        Changes = changes;
    }

    /// <summary>Aligns words only in the requested changed block. Ranges are document-relative.</summary>
    public WordComparison CompareWords(int lineChangeIndex, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegative(lineChangeIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lineChangeIndex, Changes.Length);
        return new WordComparison(this, Changes[lineChangeIndex], cancellationToken);
    }

    /// <summary>Returns individual changed word, punctuation, whitespace and ending tokens for a merge.</summary>
    public WordComparison CompareWordParts(int lineChangeIndex, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegative(lineChangeIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(lineChangeIndex, Changes.Length);
        return new WordComparison(this, Changes[lineChangeIndex], cancellationToken, splitTokens: true);
    }
}

/// <summary>Stateless, thread-safe text comparison. Call on a worker thread for large inputs.</summary>
public sealed class TextComparer : ITextComparer
{
    public ComparisonResult Compare(string left, string right, ComparisonOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.Equals(left, right, StringComparison.Ordinal))
            return new ComparisonResult(left, right, options, ComparisonStatus.Identical, []);

        // When blank lines are filtered, retain the physical gaps so insertion
        // points still land on the next visible line, or at the real EOF.
        var edges = options.IgnoreBlankLines ? default : SourceLine.SharedLines(left, right, cancellationToken);
        int firstLine = edges.Prefix == 0 ? 0
            : SourceLine.Read(left, new TextRange(0, edges.Prefix), options, cancellationToken).Count();
        var a = new LineSequence(left, options, cancellationToken, edges, firstLine);
        var b = new LineSequence(right, options, cancellationToken, edges, firstLine);
        var edits = SequenceDiff.Compare(a, b, cancellationToken);
        var changes = ImmutableArray.CreateBuilder<LineChange>(edits.Count);
        foreach (var edit in ParagraphAlignment.Refine(a, b, edits, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            changes.Add(new LineChange(a.Map(edit.Left, edit.LeftCount), b.Map(edit.Right, edit.RightCount)));
        }

        var status = changes.Count == 0 ? ComparisonStatus.EqualWithFilters : ComparisonStatus.Different;
        return new ComparisonResult(left, right, options, status, changes.DrainToImmutable());
    }
}
