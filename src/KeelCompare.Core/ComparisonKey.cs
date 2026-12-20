using System.Text;

namespace KeelCompare.Core;

/// <summary>Transforms comparison keys while source offsets remain untouched.</summary>
internal static class ComparisonKey
{
    // Physical line endings are governed by their own comparison option.
    internal static bool IsIgnoredWhitespace(char value) => char.IsWhiteSpace(value) && !SourceLine.IsBreak(value);

    internal static string? Transform(ReadOnlySpan<char> source, ComparisonOptions options, CancellationToken cancellationToken)
    {
        string? transformed = null;
        if (options.IgnoreAllWhitespace)
        {
            StringBuilder? remaining = null;
            for (int i = 0; i < source.Length; i++)
            {
                if ((i & 4095) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                if (IsIgnoredWhitespace(source[i]))
                {
                    if (remaining is null)
                        remaining = new StringBuilder(source.Length).Append(source[..i]);
                }
                else
                {
                    remaining?.Append(source[i]);
                }
            }
            transformed = remaining?.ToString();
        }

        var key = transformed is null ? source : transformed.AsSpan();
        if (options.NormalizeUnicode && !Ascii.IsValid(key))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string normalized = Normalize(key.ToString(), cancellationToken);
            if (!key.SequenceEqual(normalized.AsSpan()))
                transformed = normalized;
        }
        return transformed;
    }

    private static string Normalize(string text, CancellationToken cancellationToken)
    {
        try { return text.Normalize(NormalizationForm.FormC); }
        catch (ArgumentException)
        {
            // .NET normalization rejects malformed UTF-16. Normalize valid
            // runs around unpaired surrogates and keep those code units intact.
            var result = new StringBuilder(text.Length);
            int start = 0;
            for (int i = 0; i < text.Length; i++)
            {
                if ((i & 4095) == 0)
                    cancellationToken.ThrowIfCancellationRequested();
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                    continue;
                }
                if (!char.IsSurrogate(text[i]))
                    continue;

                AppendNormalized(start, i);
                result.Append(text[i]);
                start = i + 1;
            }
            AppendNormalized(start, text.Length);
            return result.ToString();

            void AppendNormalized(int from, int to)
            {
                if (to == from)
                    return;
                string run = text[from..to];
                try { result.Append(run.Normalize(NormalizationForm.FormC)); }
                catch (ArgumentException) { result.Append(run); }
            }
        }
    }
}
