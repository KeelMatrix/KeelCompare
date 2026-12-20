using System.Text;
using KeelCompare.Core;

namespace KeelCompare.Application;

/// <summary>One replacement in the destination's original UTF-16 coordinates.</summary>
public readonly record struct TextEdit(TextRange Range, string Replacement)
{
    public string Apply(string text) =>
        string.Concat(text.AsSpan(0, Range.Start), Replacement.AsSpan(), text.AsSpan(Range.End));
}

public static class ChangeTransfer
{
    public static TextEdit Create(LineAlignment alignment, int changeIndex, ComparisonSide destination)
    {
        ArgumentNullException.ThrowIfNull(alignment);
        var comparison = alignment.Comparison;
        ArgumentOutOfRangeException.ThrowIfNegative(changeIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(changeIndex, comparison.Changes.Length);

        var change = comparison.Changes[changeIndex];
        bool toLeft = destination == ComparisonSide.Left;
        var source = toLeft ? alignment.Right : alignment.Left;
        var target = toLeft ? alignment.Left : alignment.Right;
        var sourceRange = toLeft ? change.Right : change.Left;
        var targetRange = toLeft ? change.Left : change.Right;

        if (!comparison.Options.IgnoreBlankLines)
        {
            string replacement = source.Text.Substring(sourceRange.Text.Start, sourceRange.Text.Length);
            if (comparison.Options.IgnoreLineEndings || comparison.Options.IgnoreAllWhitespace)
                replacement = ProtectLineBoundaries(target.Text, targetRange.Text, replacement,
                    comparison.Options.IgnoreLineEndings ? "\r" : " ");
            return new TextEdit(targetRange.Text, replacement);
        }

        return TransferIgnoringBlanks(source, sourceRange, target, targetRange);
    }

    internal static TextEdit CreateLine(LineAlignment alignment, int rowIndex, ComparisonSide destination)
    {
        var row = alignment.Rows[rowIndex];
        bool toLeft = destination == ComparisonSide.Left;
        var source = toLeft ? alignment.Right : alignment.Left;
        var target = toLeft ? alignment.Left : alignment.Right;
        int sourceLine = toLeft ? row.RightLine : row.LeftLine;
        int targetLine = toLeft ? row.LeftLine : row.RightLine;
        var range = targetLine >= 0 ? target.Lines[targetLine].Text
            : new TextRange(alignment.OffsetAtRow(destination, rowIndex), 0);
        string replacement = sourceLine >= 0
            ? source.Text.Substring(source.Lines[sourceLine].Start, source.Lines[sourceLine].Text.Length)
            : string.Empty;

        if (sourceLine >= 0)
        {
            // Keep an added line independent from an unterminated destination
            // line, and keep subsequent destination lines independent.
            if (range.Start == target.Text.Length && target.Lines.Length > 0 &&
                target.Lines[^1].Ending.Length == 0)
                replacement = ChooseEnding(target, source) + replacement;
            if (source.Lines[sourceLine].Ending.Length == 0 && range.End < target.Text.Length)
            {
                var ending = targetLine >= 0 ? target.Lines[targetLine].Ending : default;
                replacement += ending.Length > 0 ? target.Text.Substring(ending.Start, ending.Length)
                    : ChooseEnding(target, source);
            }
        }

        string separator = alignment.Comparison.Options is { IgnoreAllWhitespace: true, IgnoreLineEndings: false }
            ? " " : "\r";
        return new TextEdit(range, ProtectLineBoundaries(target.Text, range, replacement, separator));
    }

    private static string ProtectLineBoundaries(string target, TextRange range, string replacement, string separator = "\r")
    {
        char previous = range.Start > 0 ? target[range.Start - 1] : '\0';
        // Keep a copied LF-only line separate after a lone CR. A space
        // preserves both original terminators when whitespace is ignored.
        if (previous == '\r' && replacement.Length > 0 && replacement[0] == '\n')
            replacement = separator + replacement;

        // The same boundary can arise after a replacement or deletion.
        char final = replacement.Length > 0 ? replacement[^1] : previous;
        if (final == '\r' && range.End < target.Length && target[range.End] == '\n')
            replacement += separator;

        return replacement;
    }

    private static TextEdit TransferIgnoringBlanks(TextLineIndex source, LineRange sourceRange,
        TextLineIndex target, LineRange targetRange)
    {
        int sourceIndex = sourceRange.Start;
        int sourceEnd = sourceIndex + sourceRange.Count;
        int targetEnd = targetRange.Start + targetRange.Count;
        int replacementEnd = targetRange.Text.End;
        var replacement = new StringBuilder();
        TextLine? unterminated = null;

        // Appending to an ignored, unterminated blank at EOF requires a real line boundary.
        if (targetRange.Count == 0 && targetRange.Start == target.Lines.Length &&
            target.Lines.Length > 0 && target.Lines[^1] is { IsBlank: true, Ending.Length: 0 })
        {
            replacement.Append(ChooseEnding(target, source));
        }

        for (int i = targetRange.Start; i < targetEnd; i++)
        {
            var line = target.Lines[i];
            if (line.IsBlank)
                Append(target, line);
            else
                AppendNextSource();
        }

        while (sourceIndex < sourceEnd)
            AppendNextSource();

        // Retain ignored destination blanks even when the new final visible
        // line must remain unterminated. In that case preceding blank lines
        // are the only place where they can remain independent lines.
        if (unterminated is { } finalLine)
        {
            while (targetEnd < target.Lines.Length && target.Lines[targetEnd].IsBlank)
            {
                var line = target.Lines[targetEnd++];
                Append(target, line);
                if (line.Ending.Length == 0)
                    replacement.Append(ChooseEnding(target, source));
                replacementEnd = line.End;
            }
            Append(source, finalLine);
        }

        // A lone CR and a following LF would combine into a different
        // terminator. Extend the ignored LF-only line to CRLF instead.
        if (replacementEnd < target.Text.Length && target.Text[replacementEnd] == '\n' && PreviousCharacter() == '\r')
            replacement.Append('\r');

        return new TextEdit(new TextRange(targetRange.Text.Start, replacementEnd - targetRange.Text.Start),
            replacement.ToString());

        void AppendNextSource()
        {
            while (sourceIndex < sourceEnd)
            {
                var line = source.Lines[sourceIndex++];
                if (line.IsBlank)
                    continue;
                if (line.Ending.Length == 0)
                    unterminated = line;
                else
                    Append(source, line);
                return;
            }
        }

        void Append(TextLineIndex index, TextLine line)
        {
            if (index.Text[line.Start] == '\n' && PreviousCharacter() == '\r')
                replacement.Append('\r');
            replacement.Append(index.Text, line.Start, line.End - line.Start);
        }

        char PreviousCharacter() => replacement.Length > 0 ? replacement[^1]
            : targetRange.Text.Start > 0 ? target.Text[targetRange.Text.Start - 1] : '\0';
    }

    private static string ChooseEnding(TextLineIndex target, TextLineIndex source)
    {
        for (int i = target.Lines.Length - 1; i >= 0; i--)
        {
            var line = target.Lines[i];
            if (line.Ending.Length > 0)
                return target.Text.Substring(line.ContentEnd, line.Ending.Length);
        }
        foreach (var line in source.Lines)
        {
            if (line.Ending.Length > 0)
                return source.Text.Substring(line.ContentEnd, line.Ending.Length);
        }

        return "\n";
    }
}
