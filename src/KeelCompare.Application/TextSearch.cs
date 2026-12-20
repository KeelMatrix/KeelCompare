using KeelCompare.Core;

namespace KeelCompare.Application;

public readonly record struct SearchMatch(TextRange Range, bool Wrapped);

/// <summary>Literal ordinal search on original UTF-16 offsets, with wrap-around.</summary>
public static class TextSearch
{
    public static SearchMatch? Find(string text, string query, int boundary, bool forward, bool matchCase = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(query);
        if (query.Length == 0 || query.Length > text.Length)
            return null;
        boundary = Math.Clamp(boundary, 0, text.Length);
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        int index;
        if (forward)
        {
            index = text.IndexOf(query, boundary, comparison);
            if (index >= 0)
                return new SearchMatch(new TextRange(index, query.Length), false);
            index = text.IndexOf(query, comparison);
        }
        else
        {
            // Search matches whose start lies strictly before the boundary, even
            // if the occurrence extends past it (for an overlapping match).
            int length = (int)Math.Min(text.Length, boundary + (long)query.Length - 1);
            index = boundary == 0 ? -1 : text.AsSpan(0, length).LastIndexOf(query.AsSpan(), comparison);
            if (index >= 0)
                return new SearchMatch(new TextRange(index, query.Length), false);
            index = text.LastIndexOf(query, comparison);
        }
        return index < 0 ? null : new SearchMatch(new TextRange(index, query.Length), true);
    }
}
