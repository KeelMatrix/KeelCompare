using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class MergePartsTests
{
    private static MergeParts Plan(string left, string right, MergeGranularity granularity, ComparisonOptions? options = null)
    {
        var result = new TextComparer().Compare(left, right, options ?? new());
        return MergeParts.Create(LineAlignment.Create(result), 0, granularity);
    }

    [Fact]
    public void CopyOneLineLeavesOtherChangedLinesAlone()
    {
        const string left = "before\nA\nB\nafter\n", right = "before\nC\nD\nafter\n";
        var plan = Plan(left, right, MergeGranularity.Lines);
        Assert.Equal(2, plan.Parts.Length);
        Assert.Equal("before\nA\nD\nafter\n", plan.CreateEdit(0, ComparisonSide.Right).Apply(right));
        Assert.Equal("before\nA\nD\nafter\n", plan.CreateEdit(1, ComparisonSide.Left).Apply(left));
    }

    [Fact]
    public void CopyOneLineIntoGapAndDeleteOneLine()
    {
        const string left = "before\n", right = "before\nA\nB";
        var plan = Plan(left, right, MergeGranularity.Lines);
        Assert.Equal("before\nB", plan.CreateEdit(1, ComparisonSide.Left).Apply(left));
        Assert.Equal("before\nB", plan.CreateEdit(0, ComparisonSide.Right).Apply(right));
    }

    [Fact]
    public void PartialLineCopyKeepsUnterminatedNeighborsSeparate()
    {
        const string left = "A\nB", right = "C";
        var plan = Plan(left, right, MergeGranularity.Lines);
        Assert.Equal("C\nB", plan.CreateEdit(1, ComparisonSide.Right).Apply(right));
        Assert.Equal("C\nB", plan.CreateEdit(0, ComparisonSide.Left).Apply(left));
    }

    [Fact]
    public void IgnoredBlankRowsAreNeverSelectable()
    {
        const string left = "A\n\nB\n", right = "C\n  \nD\n";
        var plan = Plan(left, right, MergeGranularity.Lines, new(IgnoreBlankLines: true));
        Assert.Equal(2, plan.Parts.Length);
        Assert.Equal("A\n  \nD\n", plan.CreateEdit(0, ComparisonSide.Right).Apply(right));
    }

    [Fact]
    public void WordMergeCopiesOneOriginalTokenAtATime()
    {
        const string left = "The red 🐋 swims", right = "The blue 🦭 swims";
        var plan = Plan(left, right, MergeGranularity.Words);
        Assert.Equal(2, plan.Parts.Length);
        Assert.Equal("The red 🦭 swims", plan.CreateEdit(0, ComparisonSide.Right).Apply(right));
        Assert.Equal("The red 🦭 swims", plan.CreateEdit(1, ComparisonSide.Left).Apply(left));
    }

    [Fact]
    public void WordMergeHonorsIgnoreWhitespaceAndKeepsOriginalOffsets()
    {
        const string left = "A  red seal", right = "A blue  whale";
        var plan = Plan(left, right, MergeGranularity.Words, new(IgnoreAllWhitespace: true));
        var first = plan.Parts[0].Ranges;
        Assert.True(first.Left.Start >= 3);
        Assert.All(plan.Parts, part =>
        {
            var edit = plan.CreateEdit(plan.Parts.IndexOf(part), ComparisonSide.Right);
            Assert.InRange(edit.Range.End, 0, right.Length);
        });
    }

    [Fact]
    public void AddedOrRemovedWordsCarryTheirChangedSeparators()
    {
        const string left = "hello brave new world", right = "hello world";
        var plan = Plan(left, right, MergeGranularity.Words);
        Assert.Equal(2, plan.Parts.Length);
        for (int i = 0; i < plan.Parts.Length; i++)
        {
            string added = plan.CreateEdit(i, ComparisonSide.Right).Apply(right);
            string removed = plan.CreateEdit(i, ComparisonSide.Left).Apply(left);
            Assert.Contains(added, new[] { "hello brave world", "hello new world" });
            Assert.Contains(removed, new[] { "hello brave world", "hello new world" });
            Assert.NotEqual(added, removed);
        }
    }
}
