using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class ChangesOnlyProjectionTests
{
    [Fact]
    public void RetainsContextAroundEveryChangeAndMapsExpandedRows()
    {
        string left = string.Join('\n', Enumerable.Range(0, 40).Select(i => $"line {i}"));
        string right = left.Replace("line 10\n", "new ten\n").Replace("line 14\n", "new fourteen\n");
        var alignment = LineAlignment.Create(new TextComparer().Compare(left, right, new ComparisonOptions()));
        var projection = new ChangesOnlyProjection(alignment);
        Assert.Equal(new ChangesOnlyProjection.Entry(0, 7), projection.At(0));
        Assert.Equal(new ChangesOnlyProjection.Entry(18, 22), projection.At(projection.Count - 1));
        for (int i = 0; i < alignment.Rows.Length; i++)
        {
            var entry = projection.At(projection.IndexOfRow(i));
            if (alignment.Rows[i].ChangeIndex >= 0)
                Assert.Equal(new ChangesOnlyProjection.Entry(i, 0), entry);
            else
                Assert.InRange(i, entry.Row, entry.Row + Math.Max(1, entry.HiddenCount) - 1);
        }
        int collapsed = projection.Count;
        Assert.True(projection.Expand(0));
        Assert.Equal(collapsed + 6, projection.Count);
        Assert.Equal(new ChangesOnlyProjection.Entry(4, 0), projection.At(4));
        projection.CollapseAll();
        Assert.Equal(collapsed, projection.Count);
    }

    [Fact]
    public void IdenticalAndEmptyInputsRemainInspectable()
    {
        var comparer = new TextComparer();
        var identical = LineAlignment.Create(comparer.Compare("a\nb\nc", "a\nb\nc", new ComparisonOptions()));
        var projection = new ChangesOnlyProjection(identical);
        Assert.Equal(1, projection.Count);
        Assert.Equal(new ChangesOnlyProjection.Entry(0, 3), projection.At(0));
        Assert.True(projection.Expand(0));
        Assert.Equal(3, projection.Count);
        var empty = new ChangesOnlyProjection(LineAlignment.Create(comparer.Compare("", "", new ComparisonOptions())));
        Assert.Equal(0, empty.Count);
        Assert.Equal(-1, empty.IndexOfRow(0));
    }
}
