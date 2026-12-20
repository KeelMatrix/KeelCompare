using System.Collections.Immutable;

namespace KeelCompare.Core;

/// <summary>Paired UTF-16 spans in the original documents, never in normalized copies.</summary>
public readonly record struct TextChange(TextRange Left, TextRange Right);

public sealed class WordComparison
{
    private readonly ComparisonResult _comparison;
    public ImmutableArray<TextChange> Changes { get; }

    internal WordComparison(ComparisonResult comparison, LineChange block, CancellationToken cancellationToken, bool splitTokens = false)
    {
        _comparison = comparison;
        var a = block.Left.Text;
        var b = block.Right.Text;
        if (!splitTokens && (a.Length == 0 || b.Length == 0) &&
            !comparison.Options.IgnoreBlankLines && !comparison.Options.IgnoreTrailingWhitespace && !comparison.Options.IgnoreAllWhitespace)
        {
            Changes = [new TextChange(a, b)];
            return;
        }

        var edges = WordSequence.SharedWords(comparison.Left.AsSpan(a.Start, a.Length),
            comparison.Right.AsSpan(b.Start, b.Length), comparison.Options, cancellationToken);
        var left = new WordSequence(comparison.Left, edges.Trim(a), comparison.Options, cancellationToken);
        var right = new WordSequence(comparison.Right, edges.Trim(b), comparison.Options, cancellationToken);
        var edits = SequenceDiff.Compare(left, right, cancellationToken);
        var changes = ImmutableArray.CreateBuilder<TextChange>(edits.Count);
        foreach (var edit in edits)
        {
            int x = edit.Left, xEnd = x + edit.LeftCount;
            int y = edit.Right, yEnd = y + edit.RightCount;
            while (x < xEnd || y < yEnd)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Keep terminators separate so a highlight cannot span filtered
                // whitespace or blank lines between two visible runs.
                bool ending = (x == xEnd || left.IsEnding(x)) && (y == yEnd || right.IsEnding(y));
                int maximum = splitTokens ? 1 : int.MaxValue;
                if (!splitTokens && comparison.Options.IgnoreAllWhitespace && !ending &&
                    x < xEnd && y < yEnd && !left.IsEnding(x) && !right.IsEnding(y))
                {
                    // Pair contiguous significant runs without highlighting spaces
                    // that were deliberately filtered out on either side.
                    maximum = 1;
                    while (left.CanExtendRun(x + maximum, xEnd) && right.CanExtendRun(y + maximum, yEnd))
                    {
                        if ((maximum & 1023) == 0)
                            cancellationToken.ThrowIfCancellationRequested();
                        maximum++;
                    }
                }
                int leftMaximum = splitTokens ? left.WordPartLength(x, xEnd, cancellationToken) : maximum;
                int rightMaximum = splitTokens ? right.WordPartLength(y, yEnd, cancellationToken) : maximum;
                changes.Add(new TextChange(left.TakeRun(ref x, xEnd, ending, leftMaximum),
                    right.TakeRun(ref y, yEnd, ending, rightMaximum)));
            }
        }
        Changes = changes.DrainToImmutable();
    }

    /// <summary>Refines a word edit into changes between whole Unicode text elements.</summary>
    public ImmutableArray<TextChange> CompareCharacters(int wordChangeIndex,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentOutOfRangeException.ThrowIfNegative(wordChangeIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(wordChangeIndex, Changes.Length);
        var word = Changes[wordChangeIndex];
        if (word.Left.Length == 0 || word.Right.Length == 0)
            return [word];

        var edges = _comparison.Options.IgnoreAllWhitespace || _comparison.Options.NormalizeUnicode ? default
            : GraphemeSequence.SharedElements(_comparison.Left.AsSpan(word.Left.Start, word.Left.Length),
                _comparison.Right.AsSpan(word.Right.Start, word.Right.Length), cancellationToken);
        var left = new GraphemeSequence(_comparison.Left, edges.Trim(word.Left), _comparison.Options, cancellationToken);
        var right = new GraphemeSequence(_comparison.Right, edges.Trim(word.Right), _comparison.Options, cancellationToken);
        var edits = SequenceDiff.Compare(left, right, cancellationToken);
        var changes = ImmutableArray.CreateBuilder<TextChange>(edits.Count);
        foreach (var edit in edits)
        {
            cancellationToken.ThrowIfCancellationRequested();
            changes.Add(new TextChange(left.Map(edit.Left, edit.LeftCount),
                right.Map(edit.Right, edit.RightCount)));
        }
        return changes.MoveToImmutable();
    }
}
