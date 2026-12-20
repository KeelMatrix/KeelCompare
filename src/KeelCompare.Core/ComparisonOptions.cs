namespace KeelCompare.Core;

public sealed record ComparisonOptions(
    bool IgnoreCase = false,
    bool IgnoreTrailingWhitespace = false,
    bool IgnoreBlankLines = false,
    bool IgnoreLineEndings = false,
    bool IgnoreAllWhitespace = false,
    bool NormalizeUnicode = false);
