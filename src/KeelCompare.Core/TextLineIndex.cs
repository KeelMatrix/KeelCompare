using System.Collections.Immutable;

namespace KeelCompare.Core;

/// <summary>A physical line in its original string, including its optional terminator.</summary>
public readonly record struct TextLine(int Start, int ContentEnd, int End, bool IsBlank)
{
    public TextRange Content => new(Start, ContentEnd - Start);
    public TextRange Text => new(Start, End - Start);
    public TextRange Ending => new(ContentEnd, End - ContentEnd);
}

/// <summary>Indexes the same line separators and blank lines as the comparison engine.</summary>
public sealed class TextLineIndex
{
    public string Text { get; }
    public ImmutableArray<TextLine> Lines { get; }

    private TextLineIndex(string text, ImmutableArray<TextLine> lines)
    {
        Text = text;
        Lines = lines;
    }

    public static TextLineIndex Create(string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        // LF and CRLF are the common cases. Sizing their index up front
        // avoids repeatedly copying a large array during live comparison.
        int capacity = text.AsSpan().Count('\n') +
            (text.Length > 0 && !SourceLine.IsBreak(text[^1]) ? 1 : 0);
        var lines = ImmutableArray.CreateBuilder<TextLine>(capacity);
        var options = new ComparisonOptions(IgnoreBlankLines: true);
        foreach (var line in SourceLine.Read(text, new TextRange(0, text.Length), options, cancellationToken))
        {
            lines.Add(new TextLine(line.Start, line.EndingStart(text), line.End, line.Start == line.ContentEnd));
        }

        return new TextLineIndex(text, lines.DrainToImmutable());
    }

    /// <summary>Returns the containing physical line, or the line count at EOF.</summary>
    public int FindLine(int offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, Text.Length);
        int first = 0, end = Lines.Length;
        while (first < end)
        {
            int middle = first + (end - first) / 2;
            if (Lines[middle].End <= offset)
                first = middle + 1;
            else
                end = middle;
        }

        return first;
    }
}
