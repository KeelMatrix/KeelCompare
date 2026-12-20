using System.Text;
using KeelCompare.Core;
using Xunit;
using static KeelCompare.Tests.LineComparisonTests;

namespace KeelCompare.Tests;

public class LargeComparisonTests
{
    private readonly TextComparer _comparer = new();

    [Fact]
    public void SparseChangesAlignAcrossOneHundredThousandLines()
    {
        var a = new StringBuilder();
        var b = new StringBuilder();
        for (int i = 0; i < 100_000; i++)
        {
            a.Append(i).Append('\n');
            b.Append(i % 10_000 == 0 ? "changed" : i.ToString()).Append('\n');
        }

        string left = a.ToString(), right = b.ToString();
        var result = _comparer.Compare(left, right, new ComparisonOptions());

        Assert.Equal(10, result.Changes.Length);
        Assert.All(result.Changes, change => Assert.Equal(1, change.Left.Count));
        AssertReconstructs(left, right, result);
    }

    [Fact]
    public void LargeRewritesRetainRepeatedAnchorsAndHandleUnequalSides()
    {
        string left = string.Concat(Enumerable.Repeat("old\nanchor\n", 1500)) + "end";
        string right = string.Concat(Enumerable.Repeat("new\nmore\nanchor\n", 1500)) + "done";

        foreach (var (a, b) in new[] { (left, right), (right, left) })
        {
            var result = _comparer.Compare(a, b, new ComparisonOptions());
            Assert.Equal(1501, result.Changes.Length);
            AssertReconstructs(a, b, result);
        }
    }

    [Fact]
    public void OutOfOrderAnchorsAndDisjointBlocksRemainReconstructable()
    {
        string left = string.Concat(Enumerable.Range(0, 3000).Select(i => $"left {i}\n"));
        string right = string.Concat(Enumerable.Range(0, 3000).Select(i => $"right {i}\n"));
        Assert.Single(_comparer.Compare(left, right, new ComparisonOptions()).Changes);

        string shuffled = string.Concat(Enumerable.Range(0, 3000).Select(i => $"left {(i + 700) % 3000}\n"));
        var result = _comparer.Compare(left, shuffled, new ComparisonOptions());
        Assert.Equal(2, result.Changes.Length);
        AssertReconstructs(left, shuffled, result);
    }

    [Fact]
    public void SingleMatchDeepInAnUnbalancedInputSplitsTwoInsertions()
    {
        string right = string.Concat(Enumerable.Repeat("before\n", 4000)) + "shared\nmore\n";
        var result = _comparer.Compare("shared\n", right, new ComparisonOptions());

        Assert.Equal(2, result.Changes.Length);
        Assert.Equal(4000, result.Changes[0].Right.Count);
        AssertReconstructs("shared\n", right, result);
    }

    [Fact]
    public void DenseChangesAcrossLongRepeatedRunsRetainAllText()
    {
        string repeated = string.Concat(Enumerable.Repeat("repeat\n", 2500));
        string left = string.Concat(Enumerable.Repeat("left\n" + repeated, 40)) + "end";
        string right = string.Concat(Enumerable.Repeat("right\n" + repeated, 40)) + "other";

        var result = _comparer.Compare(left, right, new ComparisonOptions());

        Assert.Equal(41, result.Changes.Length);
        AssertReconstructs(left, right, result);
    }

    [Fact]
    public void AnchorsRespectTheActiveFilters()
    {
        string a = string.Concat(Enumerable.Repeat("old\nKeep  \r\n", 900));
        string b = string.Concat(Enumerable.Repeat("new\nKEEP\n", 900));
        var result = _comparer.Compare(a, b,
            new ComparisonOptions(IgnoreCase: true, IgnoreTrailingWhitespace: true, IgnoreLineEndings: true));

        Assert.Equal(900, result.Changes.Length);
        Assert.All(result.Changes, change => Assert.Equal("old\n", Slice(a, change.Left.Text)));
    }
}
