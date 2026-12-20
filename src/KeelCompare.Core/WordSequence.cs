using System.Globalization;
using System.Text;

namespace KeelCompare.Core;

internal sealed class WordSequence : TokenSequence
{
    private enum Kind { Word, Whitespace, Symbol }

    private readonly List<TextRange> _tokens = [];
    private readonly int _start;

    public WordSequence(string text, TextRange range, ComparisonOptions options, CancellationToken cancellationToken)
        : base(text, options)
    {
        _start = range.Start;
        foreach (var line in SourceLine.Read(text, range, options, cancellationToken))
        {
            if (options.IgnoreBlankLines && line.ContentEnd == line.Start)
                continue;

            Tokenize(line.Start, line.ContentEnd, cancellationToken);
            int ending = line.EndingStart(text);
            if (ending != line.End)
                _tokens.Add(new TextRange(ending, line.End - ending));
        }
    }

    public override int Count => _tokens.Count;

    public bool IsEnding(int index) => SourceLine.IsBreak(Text[_tokens[index].Start]);

    protected override ReadOnlySpan<char> Key(int index, out int ending)
    {
        var token = _tokens[index];
        ending = 0;
        return Options.IgnoreLineEndings && IsEnding(index)
            ? "\n".AsSpan()
            : Text.AsSpan(token.Start, token.Length);
    }

    public TextRange TakeRun(ref int index, int limit, bool ending)
    {
        if (index == limit || IsEnding(index) != ending)
            return new TextRange(index == 0 ? _start : _tokens[index - 1].End, 0);

        var first = _tokens[index++];
        if (ending)
            return first;

        while (index < limit && !IsEnding(index))
            index++;
        return new TextRange(first.Start, _tokens[index - 1].End - first.Start);
    }

    private void Tokenize(int start, int end, CancellationToken cancellationToken)
    {
        int runStart = start;
        var previous = Kind.Symbol;
        int steps = 0;
        for (int i = start; i < end;)
        {
            if ((steps++ & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();

            var remaining = Text.AsSpan(i, end - i);
            var kind = Classify(remaining);
            if (i > runStart && (kind != previous || kind == Kind.Symbol))
            {
                _tokens.Add(new TextRange(runStart, i - runStart));
                runStart = i;
            }
            previous = kind;
            i += GraphemeSequence.NextLength(remaining);
        }
        if (runStart < end)
            _tokens.Add(new TextRange(runStart, end - runStart));
    }

    private static Kind Classify(ReadOnlySpan<char> text)
    {
        char first = text[0];
        if (char.IsAscii(first))
        {
            if (char.IsAsciiLetterOrDigit(first) || first == '_')
                return Kind.Word;
            return char.IsWhiteSpace(first) ? Kind.Whitespace : Kind.Symbol;
        }

        Rune.DecodeFromUtf16(text, out var rune, out _);
        if (Rune.IsWhiteSpace(rune))
            return Kind.Whitespace;
        return Rune.IsLetterOrDigit(rune) || Rune.GetUnicodeCategory(rune) is
            UnicodeCategory.ConnectorPunctuation or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber
            or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
            ? Kind.Word : Kind.Symbol;
    }
}
