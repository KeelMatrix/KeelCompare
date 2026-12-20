namespace KeelCompare.Core;

// Matching UTF-16 edges are only candidates. Each caller rounds them inward to
// boundaries of its own tokens before discarding any part of the documents.
internal readonly record struct CommonEdges(int Prefix, int Suffix)
{
    public TextRange Trim(TextRange range) =>
        new(range.Start + Prefix, range.Length - Prefix - Suffix);

    public static CommonEdges Find(ReadOnlySpan<char> left, ReadOnlySpan<char> right,
        CancellationToken cancellationToken)
    {
        const int chunk = 16 * 1024;
        int length = Math.Min(left.Length, right.Length);
        int prefix = 0;
        while (prefix < length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int size = Math.Min(chunk, length - prefix);
            int match = left.Slice(prefix, size).CommonPrefixLength(right.Slice(prefix, size));
            prefix += match;
            if (match != size)
                break;
        }

        int suffix = 0;
        while (length - prefix - suffix >= chunk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!left.Slice(left.Length - suffix - chunk, chunk)
                .SequenceEqual(right.Slice(right.Length - suffix - chunk, chunk)))
                break;
            suffix += chunk;
        }
        while (suffix < length - prefix && left[^(suffix + 1)] == right[^(suffix + 1)])
            suffix++;

        return new CommonEdges(prefix, suffix);
    }
}
