using System.Globalization;
using System.Text;

namespace KeelCompare.Core;

internal sealed class GraphemeSequence : TokenSequence
{
    private readonly TextRange _range;
    private readonly List<int>? _starts;
    private readonly List<TextRange>? _filteredRanges;

    public GraphemeSequence(string text, TextRange range, ComparisonOptions options, CancellationToken cancellationToken)
        : base(text, options, cancellationToken)
    {
        _range = range;
        if (options.IgnoreAllWhitespace)
        {
            _filteredRanges = [];
            FilteredGraphemes.AddRanges(text, range.Start, range.End, _filteredRanges, cancellationToken);
            return;
        }
        var span = text.AsSpan(range.Start, range.Length);
        if (Ascii.IsValid(span) && span.IndexOf("\r\n".AsSpan()) < 0)
            return;

        _starts = [];
        for (int i = 0; i < span.Length;)
        {
            if ((_starts.Count & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            _starts.Add(range.Start + i);
            i += NextLength(span[i..]);
        }
    }

    // Two adjacent ASCII characters cannot form a cluster except for CRLF.
    // A non-ASCII follower could be a combining mark, variation selector or ZWJ.
    internal static int NextLength(ReadOnlySpan<char> text) =>
        char.IsAscii(text[0]) && text[0] != '\r' && (text.Length == 1 || char.IsAscii(text[1]))
            ? 1 : StringInfo.GetNextTextElementLength(text);

    public override int Count => _filteredRanges?.Count ?? _starts?.Count ?? _range.Length;

    public static CommonEdges SharedElements(ReadOnlySpan<char> left, ReadOnlySpan<char> right,
        CancellationToken cancellationToken)
    {
        if (Math.Min(left.Length, right.Length) < 4096)
            return default;

        var (prefix, suffix) = CommonEdges.Find(left, right, cancellationToken);
        if (prefix + suffix < 4096)
            return default;
        // These ranges are single words or runs without line breaks.
        if (Ascii.IsValid(left) && Ascii.IsValid(right))
            return new CommonEdges(prefix, suffix);

        // A common UTF-16 suffix can begin inside a cluster (even in the
        // middle of a regional indicator pair). Walk forward on both sides
        // until the remaining spans begin at matching grapheme boundaries.
        int start = 0, steps = 0;
        while (start < prefix)
        {
            if ((steps++ & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            int length = NextLength(left[start..]);
            if (length > prefix - start || length != NextLength(right[start..]))
                break;
            start += length;
        }

        if (suffix < 1024)
            return new CommonEdges(start, 0);
        int x = start, y = start;
        while (left.Length - x > suffix || left.Length - x != right.Length - y)
        {
            if ((steps++ & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            if (left.Length - x >= right.Length - y)
                x += NextLength(left[x..]);
            else
                y += NextLength(right[y..]);
        }
        return new CommonEdges(start, left.Length - x);
    }

    protected override ReadOnlySpan<char> Key(int index, out int ending)
    {
        ending = 0;
        var token = Map(index, 1);
        return Text.AsSpan(token.Start, token.Length);
    }

    public TextRange Map(int index, int count)
    {
        if (_filteredRanges is not null)
        {
            if (count == 0)
                return new TextRange(index == 0 ? _range.Start : _filteredRanges[index - 1].End, 0);
            int first = _filteredRanges[index].Start;
            return new TextRange(first, _filteredRanges[index + count - 1].End - first);
        }
        if (_starts is null)
            return new TextRange(_range.Start + index, count);

        int start = index == Count ? _range.End : _starts[index];
        int end = index + count == Count ? _range.End : _starts[index + count];
        return new TextRange(start, end - start);
    }
}
