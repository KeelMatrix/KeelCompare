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

    [Fact]
    public void RandomizedProjectionsCoverEveryOriginalRowBeforeAndAfterExpansion()
    {
        var random = new Random(72);
        var comparer = new TextComparer();
        for (int trial = 0; trial < 80; trial++)
        {
            var left = new List<string>();
            var right = new List<string>();
            int count = random.Next(15, 120);
            for (int i = 0; i < count; i++)
            {
                string original = i % 11 == 0 ? "" : $"row {i}";
                left.Add(original);
                switch (random.Next(10))
                {
                    case 0: break;
                    case 1: right.Add($"replacement {i}"); break;
                    case 2: right.Add($"inserted {i}"); right.Add(original); break;
                    default: right.Add(original); break;
                }
            }
            var alignment = LineAlignment.Create(comparer.Compare(string.Join('\n', left), string.Join('\n', right),
                new ComparisonOptions(IgnoreBlankLines: trial % 2 == 0)));
            var projection = new ChangesOnlyProjection(alignment);
            var initial = Enumerable.Range(0, projection.Count).Select(projection.At).ToArray();
            int cursor = 0;
            foreach (var entry in initial)
            {
                Assert.Equal(cursor, entry.Row);
                int rows = Math.Max(1, entry.HiddenCount);
                for (int row = cursor; row < cursor + rows; row++)
                {
                    Assert.Equal(entry, projection.At(projection.IndexOfRow(row)));
                    if (entry.HiddenCount > 0) Assert.Equal(-1, alignment.Rows[row].ChangeIndex);
                }
                cursor += rows;
            }
            Assert.Equal(alignment.Rows.Length, cursor);
            foreach (var gap in initial.Where(entry => entry.HiddenCount > 0))
                Assert.True(projection.Expand(gap.Row));
            Assert.Equal(alignment.Rows.Length, projection.Count);
            for (int row = 0; row < projection.Count; row++)
                Assert.Equal(new ChangesOnlyProjection.Entry(row, 0), projection.At(row));
            projection.CollapseAll();
            Assert.Equal(initial, Enumerable.Range(0, projection.Count).Select(projection.At));
        }
    }
}
