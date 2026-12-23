using System.Buffers;
using System.Globalization;

namespace KeelCompare.Core;

internal readonly record struct SourceLine(int Number, int Start, int ContentEnd, int End)
{
    private static readonly SearchValues<char> Breaks = SearchValues.Create("\r\n\u0085\u2028\u2029");

    public static bool IsBreak(char value) => Breaks.Contains(value);

    public static CommonEdges SharedLines(string left, string right, CancellationToken cancellationToken)
    {
        var (prefix, suffix) = CommonEdges.Find(left, right, cancellationToken);
        if (prefix > 0 && left[prefix - 1] == '\r' && (HasLf(left, prefix) || HasLf(right, prefix)))
            prefix--;
        prefix = left.AsSpan(0, prefix).LastIndexOfAny(Breaks) + 1;

        if (suffix != 0 && (!StartsLine(left, left.Length - suffix) || !StartsLine(right, right.Length - suffix)))
        {
            // Skip the partial first line of the common suffix, including its entire terminator.
            int firstBreak = left.AsSpan(left.Length - suffix).IndexOfAny(Breaks);
            suffix = firstBreak < 0 ? 0 : suffix - firstBreak - 1;
            if (suffix > 0 && left[^(suffix + 1)] == '\r' && left[^suffix] == '\n')
                suffix--;
        }
        return new CommonEdges(prefix, suffix);

        static bool HasLf(string text, int index) => index < text.Length && text[index] == '\n';
        static bool StartsLine(string text, int index) =>
            index == 0 || (IsBreak(text[index - 1]) && !(text[index - 1] == '\r' && HasLf(text, index)));
    }

    public int EndingStart(string text)
    {
        if (End == ContentEnd || !Breaks.Contains(text[End - 1]))
            return End;

        return text[End - 1] == '\n' && End - Start >= 2 && text[End - 2] == '\r'
            ? End - 2
            : End - 1;
    }

    public static IEnumerable<SourceLine> Read(
        string text, TextRange range, ComparisonOptions options, CancellationToken cancellationToken, int number = 0)
    {
        int start = range.Start;
        while (start < range.End)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int offset = text.AsSpan(start, range.End - start).IndexOfAny(Breaks);
            int bodyEnd = offset < 0 ? range.End : start + offset;
            int end = bodyEnd;
            if (end < range.End)
            {
                end++;
                if (text[bodyEnd] == '\r' && end < range.End && text[end] == '\n')
                    end++;
            }

            int contentEnd = bodyEnd;
            if (options.IgnoreTrailingWhitespace || options.IgnoreBlankLines)
            {
                int trimmed = TrimmedLength(text.AsSpan(start, bodyEnd - start));
                if (options.IgnoreTrailingWhitespace || trimmed == 0)
                    contentEnd = start + trimmed;
            }

            yield return new SourceLine(number++, start, contentEnd, end);
            start = end;
        }
    }

    private static int TrimmedLength(ReadOnlySpan<char> body)
    {
        int length = body.TrimEnd().Length;
        if (length == 0 || length == body.Length || char.IsAscii(body[length - 1]))
            return length;

        // Unicode Prepend characters can join the first space to a non-space
        // cluster. Ignoring that space alone would split the text element.
        int last = length - 1;
        if (last > 0 && char.IsLowSurrogate(body[last]) && char.IsHighSurrogate(body[last - 1]))
            last--;
        return last + StringInfo.GetNextTextElementLength(body[last..]);
    }
}

internal sealed class LineSequence : TokenSequence
{
    private readonly List<SourceLine> _lines;
    private readonly int _lineCount;
    private readonly int _end;

    public LineSequence(string text, ComparisonOptions options, CancellationToken cancellationToken,
        CommonEdges edges, int firstLine)
        : base(text, options, cancellationToken)
    {
        var range = edges.Trim(new TextRange(0, text.Length));
        _end = range.End;
        _lineCount = firstLine;
        // Pre-size the common LF/CRLF case. Filtered files can be mostly blank.
        int capacity = options.IgnoreBlankLines ? 0 : text.AsSpan(range.Start, range.Length).Count('\n') + 1;
        _lines = new List<SourceLine>(capacity);
        foreach (var line in SourceLine.Read(text, range, options, cancellationToken, firstLine))
        {
            _lineCount++;
            if (!options.IgnoreBlankLines || line.Start != line.ContentEnd)
                _lines.Add(line);
        }
    }

    public override int Count => _lines.Count;

    public ReadOnlySpan<char> Body(int index)
    {
        var line = _lines[index];
        return Text.AsSpan(line.Start, line.ContentEnd - line.Start).Trim();
    }

    protected override ReadOnlySpan<char> Key(int index, out int ending)
    {
        var line = _lines[index];
        int endingStart = line.EndingStart(Text);
        ending = endingStart == line.End ? 0
            : Options.IgnoreLineEndings ? 1
            : line.End - endingStart == 2 ? -1 : Text[endingStart];
        return Text.AsSpan(line.Start, line.ContentEnd - line.Start);
    }

    public LineRange Map(int start, int count)
    {
        if (start == Count)
            return new LineRange(_lineCount, 0, new TextRange(_end, 0));

        var first = _lines[start];
        if (count == 0)
            return new LineRange(first.Number, 0, new TextRange(first.Start, 0));

        var last = _lines[start + count - 1];
        return new LineRange(first.Number, last.Number - first.Number + 1,
            new TextRange(first.Start, last.End - first.Start));
    }
}
