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
    public ComparisonStatus Status { get; }
    public ImmutableArray<LineChange> Changes { get; }

    internal ComparisonResult(ComparisonStatus status, ImmutableArray<LineChange> changes)
    {
        Status = status;
        Changes = changes;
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
            return new ComparisonResult(ComparisonStatus.Identical, []);

        var a = new LineSequence(left, options, cancellationToken);
        var b = new LineSequence(right, options, cancellationToken);
        var edits = SequenceDiff.Compare(a, b, cancellationToken);
        var changes = ImmutableArray.CreateBuilder<LineChange>(edits.Count);
        foreach (var edit in edits)
        {
            cancellationToken.ThrowIfCancellationRequested();
            changes.Add(new LineChange(a.Map(edit.Left, edit.LeftCount), b.Map(edit.Right, edit.RightCount)));
        }

        var status = changes.Count == 0 ? ComparisonStatus.EqualWithFilters : ComparisonStatus.Different;
        return new ComparisonResult(status, changes.MoveToImmutable());
    }
}
