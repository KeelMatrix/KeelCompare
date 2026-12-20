using System.Buffers;

namespace KeelCompare.Core;

internal readonly record struct SourceLine(int Number, int Start, int ContentEnd, int End)
{
    private static readonly SearchValues<char> Breaks = SearchValues.Create("\r\n\u0085\u2028\u2029");

    public static bool IsBreak(char value) => Breaks.Contains(value);

    public int EndingStart(string text)
    {
        if (End == ContentEnd || !Breaks.Contains(text[End - 1]))
            return End;

        return text[End - 1] == '\n' && End - Start >= 2 && text[End - 2] == '\r'
            ? End - 2
            : End - 1;
    }

    public static IEnumerable<SourceLine> Read(
        string text, TextRange range, ComparisonOptions options, CancellationToken cancellationToken)
    {
        int number = 0;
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
                int trimmed = text.AsSpan(start, bodyEnd - start).TrimEnd().Length;
                if (options.IgnoreTrailingWhitespace || trimmed == 0)
                    contentEnd = start + trimmed;
            }

            yield return new SourceLine(number++, start, contentEnd, end);
            start = end;
        }
    }
}

internal sealed class LineSequence : TokenSequence
{
    private readonly List<SourceLine> _lines;
    private readonly int _lineCount;

    public LineSequence(string text, ComparisonOptions options, CancellationToken cancellationToken)
        : base(text, options)
    {
        // Pre-size the common LF/CRLF case. Filtered files can be mostly blank.
        int capacity = options.IgnoreBlankLines ? 0 : text.AsSpan().Count('\n') + 1;
        _lines = new List<SourceLine>(capacity);
        foreach (var line in SourceLine.Read(text, new TextRange(0, text.Length), options, cancellationToken))
        {
            _lineCount++;
            if (!options.IgnoreBlankLines || line.Start != line.ContentEnd)
                _lines.Add(line);
        }
    }

    public override int Count => _lines.Count;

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
            return new LineRange(_lineCount, 0, new TextRange(Text.Length, 0));

        var first = _lines[start];
        if (count == 0)
            return new LineRange(first.Number, 0, new TextRange(first.Start, 0));

        var last = _lines[start + count - 1];
        return new LineRange(first.Number, last.Number - first.Number + 1,
            new TextRange(first.Start, last.End - first.Start));
    }
}
