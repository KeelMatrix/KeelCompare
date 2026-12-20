using System.Globalization;
using System.Text;

namespace KeelCompare.Core;

internal sealed class GraphemeSequence : TokenSequence
{
    private readonly TextRange _range;
    private readonly List<int>? _starts;

    public GraphemeSequence(string text, TextRange range, ComparisonOptions options, CancellationToken cancellationToken)
        : base(text, options)
    {
        _range = range;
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

    public override int Count => _starts?.Count ?? _range.Length;

    protected override ReadOnlySpan<char> Key(int index, out int ending)
    {
        ending = 0;
        var token = Map(index, 1);
        return Text.AsSpan(token.Start, token.Length);
    }

    public TextRange Map(int index, int count)
    {
        if (_starts is null)
            return new TextRange(_range.Start + index, count);

        int start = index == Count ? _range.End : _starts[index];
        int end = index + count == Count ? _range.End : _starts[index + count];
        return new TextRange(start, end - start);
    }
}
