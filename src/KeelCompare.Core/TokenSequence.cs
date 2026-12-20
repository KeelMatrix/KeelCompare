namespace KeelCompare.Core;

// Tokens are views into a source string. A separate ending key lets us ignore
// trailing whitespace without joining a trimmed line and its terminator.
internal abstract class TokenSequence(string text, ComparisonOptions options)
{
    protected string Text { get; } = text;
    protected ComparisonOptions Options { get; } = options;
    private readonly StringComparison _comparison = options.IgnoreCase
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    public abstract int Count { get; }
    protected abstract ReadOnlySpan<char> Key(int index, out int ending);

    public bool Matches(int index, TokenSequence other, int otherIndex)
    {
        var left = Key(index, out int leftEnding);
        var right = other.Key(otherIndex, out int rightEnding);
        return leftEnding == rightEnding && left.Equals(right, _comparison);
    }

    public int Hash(int index)
    {
        var key = Key(index, out int ending);
        return HashCode.Combine(string.GetHashCode(key, _comparison), ending);
    }
}
