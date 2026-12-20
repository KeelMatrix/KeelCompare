namespace KeelCompare.Core;

// Tokens are views into a source string. A separate ending key lets us ignore
// trailing whitespace without joining a trimmed line and its terminator.
internal abstract class TokenSequence(string text, ComparisonOptions options, CancellationToken cancellationToken)
{
    private static readonly string Unchanged = new('\0', 1);
    private string?[]? _keys;
    protected string Text { get; } = text;
    protected ComparisonOptions Options { get; } = options;
    private readonly StringComparison _comparison = options.IgnoreCase
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    public abstract int Count { get; }
    protected abstract ReadOnlySpan<char> Key(int index, out int ending);

    private ReadOnlySpan<char> EffectiveKey(int index, out int ending)
    {
        var source = Key(index, out ending);
        if (!Options.IgnoreAllWhitespace && !Options.NormalizeUnicode)
            return source;

        // Advanced keys are cached once per token, including keys that do not
        // change. Exact comparisons retain their original allocation profile.
        var keys = _keys ??= new string?[Count];
        string key = keys[index] ??= ComparisonKey.Transform(source, Options, cancellationToken) ?? Unchanged;
        return ReferenceEquals(key, Unchanged) ? source : key.AsSpan();
    }

    public bool Matches(int index, TokenSequence other, int otherIndex)
    {
        var left = EffectiveKey(index, out int leftEnding);
        var right = other.EffectiveKey(otherIndex, out int rightEnding);
        return leftEnding == rightEnding && left.Equals(right, _comparison);
    }

    public int Hash(int index)
    {
        var key = EffectiveKey(index, out int ending);
        return HashCode.Combine(string.GetHashCode(key, _comparison), ending);
    }
}
