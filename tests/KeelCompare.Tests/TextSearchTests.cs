using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class TextSearchTests
{
    [Fact]
    public void FindsLiteralTextWithOriginalUnicodeOffsetsAndCaseOptions()
    {
        const string text = "😀A.b a.B\u2028A.b";
        Assert.Equal(new SearchMatch(new TextRange(2, 3), false), TextSearch.Find(text, "a.b", 0, true));
        Assert.Equal(new SearchMatch(new TextRange(6, 3), false), TextSearch.Find(text, "a.B", 0, true, true));
        Assert.Equal(new SearchMatch(new TextRange(10, 3), true), TextSearch.Find(text, "A.b", 0, false, true));
        Assert.Null(TextSearch.Find(text, "A?b", 0, true));
    }

    [Fact]
    public void WrapsInBothDirectionsAndCanFindOverlappingMatches()
    {
        const string text = "banana";
        Assert.Equal(new SearchMatch(new TextRange(1, 3), false), TextSearch.Find(text, "ana", 0, true));
        Assert.Equal(new SearchMatch(new TextRange(3, 3), false), TextSearch.Find(text, "ana", 2, true));
        Assert.Equal(new SearchMatch(new TextRange(1, 3), true), TextSearch.Find(text, "ana", 4, true));
        Assert.Equal(new SearchMatch(new TextRange(1, 3), false), TextSearch.Find(text, "ana", 3, false));
        Assert.Equal(new SearchMatch(new TextRange(3, 3), true), TextSearch.Find(text, "ana", 1, false));
    }

    [Theory]
    [InlineData("", "x", 0)]
    [InlineData("abc", "", 3)]
    [InlineData("abc", "abcd", -1)]
    [InlineData("abc", "z", int.MaxValue)]
    public void MissingAndEmptyQueriesHaveNoMatch(string text, string query, int boundary)
    {
        Assert.Null(TextSearch.Find(text, query, boundary, true));
        Assert.Null(TextSearch.Find(text, query, boundary, false));
    }
}
