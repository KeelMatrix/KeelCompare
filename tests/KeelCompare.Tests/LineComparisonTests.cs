using System.Text;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class LineComparisonTests
{
    private readonly ITextComparer _comparer = new TextComparer();

    [Theory]
    [InlineData("")]
    [InlineData("same\r\nsame\n")]
    [InlineData("👩‍💻e\u0301\u2028")]
    public void IdenticalTextsHaveNoChanges(string text)
    {
        var result = _comparer.Compare(text, text, new ComparisonOptions(IgnoreCase: true));

        Assert.Equal(ComparisonStatus.Identical, result.Status);
        Assert.Empty(result.Changes);
    }

    [Theory]
    [InlineData("", "a", 0, 0, 0, 1, "", "a")]
    [InlineData("a\n", "", 0, 1, 0, 0, "a\n", "")]
    [InlineData("a\n", "a\n\n", 1, 0, 1, 1, "", "\n")]
    [InlineData("a\nb", "a\nb\n", 1, 1, 1, 1, "b", "b\n")]
    [InlineData("a\rb\r", "a\r\nb\r", 0, 1, 0, 1, "a\r", "a\r\n")]
    [InlineData("x\na\r\nb", "x\na\nb", 1, 1, 1, 1, "a\r\n", "a\n")]
    [InlineData("a\u2028b\r\nc", "a\u2028x\rb\r\nc", 1, 0, 1, 1, "", "x\r")]
    [InlineData("a\nb\nc", "a\nc", 1, 1, 1, 0, "b\n", "")]
    [InlineData("a\rb\r\nc", "a\rx\ry\rc", 1, 1, 1, 2, "b\r\n", "x\ry\r")]
    [InlineData("a\u0085b\u2028c\u2029", "a\u0085X\u2028c\u2029", 1, 1, 1, 1, "b\u2028", "X\u2028")]
    public void MapsLineChangesToBothOriginalStrings(string left, string right,
        int a, int n, int b, int m, string removed, string added)
    {
        var result = _comparer.Compare(left, right, new ComparisonOptions());
        Assert.Equal(ComparisonStatus.Different, result.Status);
        var change = Assert.Single(result.Changes);
        Assert.Equal((a, n), (change.Left.Start, change.Left.Count));
        Assert.Equal((b, m), (change.Right.Start, change.Right.Count));
        Assert.Equal(removed, Slice(left, change.Left.Text));
        Assert.Equal(added, Slice(right, change.Right.Text));
        AssertReconstructs(left, right, result);
    }

    [Fact]
    public void FiltersRemainIndependentAndDoNotHideMissingFinalNewline()
    {
        const string left = "A\t\r\n\t \r\nb\u2003\r";
        const string right = "a\nb\n";
        for (int bits = 0; bits < 16; bits++)
        {
            var options = new ComparisonOptions((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, (bits & 8) != 0);
            var result = _comparer.Compare(left, right, options);
            Assert.Equal(bits == 15 ? ComparisonStatus.EqualWithFilters : ComparisonStatus.Different, result.Status);
            Assert.Equal(bits == 15, result.Changes.IsEmpty);
            Assert.Equal(ComparisonStatus.Different, _comparer.Compare("a", "a\n", options).Status);
        }
    }

    [Fact]
    public void FilteredLineNumbersAndInsertionPointsReferToPhysicalLines()
    {
        var options = new ComparisonOptions(IgnoreBlankLines: true);
        var result = _comparer.Compare("\r\n \nA\nB\n\n", "A\n\nC\nB\nX", options);

        Assert.Equal(2, result.Changes.Length);
        Assert.Equal(new LineRange(3, 0, new TextRange(6, 0)), result.Changes[0].Left);
        Assert.Equal(new LineRange(2, 1, new TextRange(3, 2)), result.Changes[0].Right);
        Assert.Equal(new LineRange(5, 0, new TextRange(9, 0)), result.Changes[1].Left);
        Assert.Equal(new LineRange(4, 1, new TextRange(7, 1)), result.Changes[1].Right);
    }

    [Fact]
    public void CancellationPrecedesEvenTheIdenticalTextFastPath()
    {
        var token = new CancellationToken(canceled: true);
        var error = Assert.Throws<OperationCanceledException>(
            () => _comparer.Compare("", "", new ComparisonOptions(), token));
        Assert.Equal(token, error.CancellationToken);
    }

    [Fact]
    public void RepeatedLinesGiveMinimalReconstructableEdits()
    {
        var random = new Random(941);
        string[] Lines() => Enumerable.Range(0, random.Next(25))
            .Select(_ => new[] { "a\n", "b\n", "c\n", "\n", "🚀\n" }[random.Next(5)]).ToArray();

        for (int trial = 0; trial < 1500; trial++)
        {
            string[] a = Lines(), b = Lines();
            string left = string.Concat(a), right = string.Concat(b);
            var result = _comparer.Compare(left, right, new ComparisonOptions());

            AssertReconstructs(left, right, result);
            Assert.Equal(EditDistance(a, b), result.Changes.Sum(c => c.Left.Count + c.Right.Count));
        }
    }

    // Small, independent quadratic oracle for insert/delete distance.
    private static int EditDistance(string[] a, string[] b)
    {
        int[,] costs = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++)
            costs[i, 0] = i;
        for (int j = 0; j <= b.Length; j++)
            costs[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
                costs[i, j] = a[i - 1] == b[j - 1] ? costs[i - 1, j - 1]
                    : 1 + Math.Min(costs[i - 1, j], costs[i, j - 1]);
        return costs[a.Length, b.Length];
    }

    internal static string Slice(string text, TextRange range) => text.Substring(range.Start, range.Length);

    internal static void AssertReconstructs(string left, string right, ComparisonResult result)
    {
        var output = new StringBuilder();
        int a = 0, b = 0;
        foreach (var change in result.Changes)
        {
            var x = change.Left.Text;
            var y = change.Right.Text;
            Assert.True(x.Start >= a && y.Start >= b);
            Assert.Equal(x.Start - a, y.Start - b);
            Assert.True(x.Length + y.Length > 0);
            output.Append(left, a, x.Start - a);
            output.Append(right, y.Start, y.Length);
            a = x.End;
            b = y.End;
        }
        output.Append(left, a, left.Length - a);
        Assert.Equal(right, output.ToString());
    }
}
