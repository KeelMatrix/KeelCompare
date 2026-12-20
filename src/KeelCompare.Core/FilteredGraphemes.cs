using System.Text;

namespace KeelCompare.Core;

/// <summary>Maps significant text elements back to whole ranges in the original document.</summary>
internal static class FilteredGraphemes
{
    private readonly record struct Element(int ProjectedEnd, TextRange Source);

    public static void AddRanges(string text, int start, int end, List<TextRange> ranges, CancellationToken cancellationToken)
    {
        var source = text.AsSpan(start, end - start);
        bool ascii = Ascii.IsValid(source);
        bool hasWhitespace = false;
        if (!ascii)
        {
            for (int i = 0; i < source.Length; i++)
            {
                if ((i & 4095) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                if (ComparisonKey.IsIgnoredWhitespace(source[i]))
                {
                    hasWhitespace = true;
                    break;
                }
            }
        }

        if (ascii || !hasWhitespace)
        {
            for (int i = start; i < end;)
            {
                if ((i & 1023) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                int length = GraphemeSequence.NextLength(text.AsSpan(i, end - i));
                if (!ascii || !ComparisonKey.IsIgnoredWhitespace(text[i]))
                    ranges.Add(new TextRange(i, length));
                i += length;
            }
            return;
        }

        // Removing spaces can join previously separate Unicode elements.
        // Intersect the original and projected boundaries so edits never split
        // an original grapheme, even when normalization composes joined marks.
        var projected = new StringBuilder(source.Length);
        var elements = new List<Element>();
        for (int i = start; i < end;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int length = GraphemeSequence.NextLength(text.AsSpan(i, end - i));
            int before = projected.Length;
            foreach (char value in text.AsSpan(i, length))
                if (!ComparisonKey.IsIgnoredWhitespace(value))
                    projected.Append(value);
            if (projected.Length > before)
                elements.Add(new Element(projected.Length, new TextRange(i, length)));
            i += length;
        }

        string significant = projected.ToString();
        int boundary = 0;
        for (int i = 0; i < elements.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int first = elements[i].Source.Start;
            while (true)
            {
                while (boundary < elements[i].ProjectedEnd)
                    boundary += GraphemeSequence.NextLength(significant.AsSpan(boundary));
                if (boundary == elements[i].ProjectedEnd)
                    break;
                i++;
            }
            ranges.Add(new TextRange(first, elements[i].Source.End - first));
        }
    }
}
