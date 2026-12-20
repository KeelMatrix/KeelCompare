using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class ChangeTransferTests
{
    private readonly TextComparer _comparer = new();

    [Theory]
    [InlineData("a\r\nold\nend", "a\r\nnew\r\nend")]
    [InlineData("", "one\r\n")]
    [InlineData("one\n", "one")]
    [InlineData("a\nremove\nsame\nend", "a\nsame\nadd\nend")]
    [InlineData("👩‍💻\u2028x", "👨‍💻\u2028y")]
    public void ApplyingEveryExactBlockInEitherDirectionReconstructsTheSource(string left, string right)
    {
        var comparison = _comparer.Compare(left, right, new ComparisonOptions());
        var alignment = LineAlignment.Create(comparison);
        foreach (var destination in new[] { ComparisonSide.Left, ComparisonSide.Right })
        {
            string target = destination == ComparisonSide.Left ? left : right;
            for (int i = comparison.Changes.Length - 1; i >= 0; i--)
                target = ChangeTransfer.Create(alignment, i, destination).Apply(target);
            Assert.Equal(destination == ComparisonSide.Left ? right : left, target);
        }
    }

    [Fact]
    public void FilteredTransferKeepsDestinationBlankGapsAndOmitsIgnoredSourceBlanks()
    {
        const string source = "old\n\nnew\n";
        const string target = "first\n\t\r\nsecond\n";
        var options = new ComparisonOptions(IgnoreBlankLines: true);
        var alignment = LineAlignment.Create(_comparer.Compare(source, target, options));
        var edit = ChangeTransfer.Create(alignment, 0, ComparisonSide.Right);
        string merged = edit.Apply(target);
        Assert.Equal("old\n\t\r\nnew\n", merged);
        Assert.Equal(ComparisonStatus.EqualWithFilters, _comparer.Compare(source, merged, options).Status);
    }

    [Fact]
    public void IgnoringEndingStyleDoesNotLoseAnInsertedBlankLineAfterLoneCr()
    {
        var options = new ComparisonOptions(IgnoreLineEndings: true);
        const string source = "a\n\nb\n";
        const string target = "a\rb\n";
        var alignment = LineAlignment.Create(_comparer.Compare(source, target, options));
        Assert.Single(alignment.Comparison.Changes);
        string merged = ChangeTransfer.Create(alignment, 0, ComparisonSide.Right).Apply(target);
        Assert.Empty(_comparer.Compare(source, merged, options).Changes);
    }

    [Theory]
    [InlineData("new", "old\n\n", "\nnew")]
    [InlineData("new", "old\n \t", " \t\nnew")]
    [InlineData("new", " \t", " \t\nnew")]
    [InlineData("", "x\r\n \r\ny", " \r\n")]
    [InlineData("x\t\r", "B\r\n\n\u2028a \n\u2028", "x\t\r\r\n\u2028\u2028")]
    public void FilteredTransferMaintainsBlankLinesAndMissingFinalTerminators(string source, string target, string expected)
    {
        var options = new ComparisonOptions(IgnoreBlankLines: true);
        var alignment = LineAlignment.Create(_comparer.Compare(source, target, options));
        Assert.Single(alignment.Comparison.Changes);
        string merged = ChangeTransfer.Create(alignment, 0, ComparisonSide.Right).Apply(target);
        Assert.Equal(expected, merged);
        Assert.Empty(_comparer.Compare(source, merged, options).Changes);
    }

    [Fact]
    public void SingleFilteredBlockTransfersRemainEquivalentForMixedRandomInputs()
    {
        var random = new Random(91);
        string[] lines = ["a\n", "B\r\n", "a \n", "\n", "\t\r", "\u2028", "x"];
        string Input() => string.Concat(Enumerable.Range(0, random.Next(6))
            .Select(_ => lines[random.Next(lines.Length)]));
        for (int trial = 0; trial < 700; trial++)
        {
            var options = new ComparisonOptions(IgnoreBlankLines: true, IgnoreCase: trial % 2 == 0,
                IgnoreLineEndings: trial % 3 == 0, IgnoreTrailingWhitespace: trial % 5 == 0);
            string a = Input(), b = Input();
            var comparison = _comparer.Compare(a, b, options);
            if (comparison.Changes.Length != 1)
                continue;
            var alignment = LineAlignment.Create(comparison);
            foreach (var destination in new[] { ComparisonSide.Left, ComparisonSide.Right })
            {
                string target = destination == ComparisonSide.Left ? a : b;
                string source = destination == ComparisonSide.Left ? b : a;
                string merged = ChangeTransfer.Create(alignment, 0, destination).Apply(target);
                Assert.True(_comparer.Compare(source, merged, options).Changes.IsEmpty,
                    System.Text.Json.JsonSerializer.Serialize(new { source, target, merged, options, trial }));
            }
        }
    }
}
