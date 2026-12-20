using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class AdvancedComparisonTests
{
    private readonly TextComparer _comparer = new();

    [Fact]
    public void AllWhitespaceIgnoresSpacingButKeepsPhysicalLineRules()
    {
        const string left = "a\t b\u00A0c\n\n";
        const string right = "abc\n";
        var options = new ComparisonOptions(IgnoreAllWhitespace: true);
        Assert.Equal(ComparisonStatus.Different, _comparer.Compare(left, right, options).Status);
        Assert.Equal(ComparisonStatus.EqualWithFilters,
            _comparer.Compare(left, right, options with { IgnoreBlankLines = true }).Status);
        Assert.Equal(ComparisonStatus.Different, _comparer.Compare("a b\r\n", "ab\n", options).Status);
        Assert.Equal(ComparisonStatus.Different, _comparer.Compare("a\nb", "ab", options).Status);
    }

    [Fact]
    public void CanonicalUnicodeNormalizationPreservesMalformedUtf16AndOriginalRanges()
    {
        var options = new ComparisonOptions(NormalizeUnicode: true);
        Assert.Equal(ComparisonStatus.EqualWithFilters, _comparer.Compare("cafe\u0301\ud800", "café\ud800", options).Status);
        Assert.Equal(ComparisonStatus.Different, _comparer.Compare("cafe\u0301\ud800", "café\ud801", options).Status);
        Assert.Equal(ComparisonStatus.EqualWithFilters, _comparer.Compare("\ufffe cafe\u0301", "\ufffe café", options).Status);
        Assert.Equal(ComparisonStatus.EqualWithFilters, _comparer.Compare("e\u0301\U0001FFFEe\u0301\ufdd0", "é\U0001FFFEé\ufdd0", options).Status);
        Assert.Equal(ComparisonStatus.Different, _comparer.Compare("Ａ", "A", options).Status);
        const string left = "e\u0301 old", right = "é new";
        var result = _comparer.Compare(left, right, options);
        var change = Assert.Single(result.CompareWords(0).Changes);
        Assert.Equal("old", left.Substring(change.Left.Start, change.Left.Length));
        Assert.Equal("new", right.Substring(change.Right.Start, change.Right.Length));
    }

    [Fact]
    public void WhitespaceAndNormalizationMapInlineEditsToSignificantOriginalElements()
    {
        var options = new ComparisonOptions(IgnoreAllWhitespace: true, NormalizeUnicode: true);
        const string left = "e \u0301 foo  bar  OLD", right = "é foobar NEW";
        var result = _comparer.Compare(left, right, options);
        var word = Assert.Single(result.CompareWords(0).Changes);
        Assert.Equal("OLD", left.Substring(word.Left.Start, word.Left.Length));
        Assert.Equal("NEW", right.Substring(word.Right.Start, word.Right.Length));

        var joined = _comparer.Compare("\u1100 \u1161", "가", options);
        Assert.Equal(ComparisonStatus.EqualWithFilters, joined.Status);
    }

    [Fact]
    public void IndividualWordPartsSplitAWholeAddedBlockIntoOriginalTokens()
    {
        const string right = "new file\r\n";
        var comparison = _comparer.Compare("", right, new ComparisonOptions());
        var parts = comparison.CompareWordParts(0).Changes;
        Assert.Equal(new[] { "new", " ", "file", "\r\n" },
            parts.Select(part => right.Substring(part.Right.Start, part.Right.Length)));
        Assert.All(parts, part => Assert.Equal(0, part.Left.Length));
    }
}
