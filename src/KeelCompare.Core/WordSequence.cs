using System.Globalization;
using System.Text;

namespace KeelCompare.Core;

internal sealed class WordSequence : TokenSequence
{
    private enum Kind { Word, Whitespace, Symbol }

    private readonly List<TextRange> _tokens = [];
    private readonly int _start;

    public WordSequence(string text, TextRange range, ComparisonOptions options, CancellationToken cancellationToken)
        : base(text, options, cancellationToken)
    {
        _start = range.Start;
        foreach (var line in SourceLine.Read(text, range, options, cancellationToken))
        {
            if (options.IgnoreBlankLines && line.ContentEnd == line.Start)
                continue;

            if (options.IgnoreAllWhitespace)
                FilteredGraphemes.AddRanges(text, line.Start, line.ContentEnd, _tokens, cancellationToken);
            else
                Tokenize(line.Start, line.ContentEnd, cancellationToken);
            int ending = line.EndingStart(text);
            if (ending != line.End)
                _tokens.Add(new TextRange(ending, line.End - ending));
        }
    }

    public override int Count => _tokens.Count;

    public static CommonEdges SharedWords(ReadOnlySpan<char> left, ReadOnlySpan<char> right,
        ComparisonOptions options, CancellationToken cancellationToken)
    {
        // In long prose a single changed line can contain hundreds of thousands
        // of tokens. Only trim where it cannot affect filtering or segmentation.
        if (Math.Min(left.Length, right.Length) < 4096 || options.IgnoreBlankLines ||
            options.IgnoreTrailingWhitespace || options.IgnoreAllWhitespace || options.NormalizeUnicode)
            return default;

        var (prefix, suffix) = CommonEdges.Find(left, right, cancellationToken);
        int minPrefix = Math.Max(0, prefix - 256);
        while (prefix > minPrefix && (!Boundary(left, prefix) || !Boundary(right, prefix)))
            prefix--;
        int minSuffix = Math.Max(0, suffix - 256);
        while (suffix > minSuffix && (!Boundary(left, left.Length - suffix) || !Boundary(right, right.Length - suffix)))
            suffix--;
        return new CommonEdges(prefix == minPrefix ? 0 : prefix, suffix == minSuffix ? 0 : suffix);

        // A short ASCII neighborhood guarantees that no preceding Unicode
        // prepend character or following combining mark can join this pair.
        static bool Boundary(ReadOnlySpan<char> text, int i)
        {
            if (i == 0 || i == text.Length)
                return true;
            if (!char.IsAscii(text[i]) || !char.IsAscii(text[i - 1]) || (i > 1 && !char.IsAscii(text[i - 2]))
                || (text[i - 1] == '\r' && text[i] == '\n'))
                return false;
            var previous = Classify(text[(i - 1)..]);
            return previous == Kind.Symbol || previous != Classify(text[i..]);
        }
    }

    public bool IsEnding(int index) => SourceLine.IsBreak(Text[_tokens[index].Start]);

    public bool CanExtendRun(int index, int limit) => index < limit && !IsEnding(index) &&
        _tokens[index].Start == _tokens[index - 1].End;

    public int WordPartLength(int index, int limit, CancellationToken cancellationToken)
    {
        if (index >= limit || IsEnding(index) || !Options.IgnoreAllWhitespace)
            return 1;
        var first = _tokens[index];
        if (Classify(Text.AsSpan(first.Start, first.Length)) != Kind.Word)
            return 1;
        int end = index + 1;
        while (CanExtendRun(end, limit) && Classify(Text.AsSpan(_tokens[end].Start, _tokens[end].Length)) == Kind.Word)
        {
            if ((end & 1023) == 0)
                cancellationToken.ThrowIfCancellationRequested();
            end++;
        }
        return end - index;
    }

    protected override ReadOnlySpan<char> Key(int index, out int ending)
    {
        var token = _tokens[index];
        ending = 0;
        return Options.IgnoreLineEndings && IsEnding(index)
            ? "\n".AsSpan()
            : Text.AsSpan(token.Start, token.Length);
    }

    public TextRange TakeRun(ref int index, int limit, bool ending, int maximumTokens = int.MaxValue)
    {
        if (index == limit || IsEnding(index) != ending)
            return new TextRange(index == 0 ? _start : _tokens[index - 1].End, 0);

        int start = index;
        var first = _tokens[index++];
        if (ending)
            return first;

        while (index < limit && index - start < maximumTokens && !IsEnding(index) &&
            _tokens[index].Start == _tokens[index - 1].End)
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
