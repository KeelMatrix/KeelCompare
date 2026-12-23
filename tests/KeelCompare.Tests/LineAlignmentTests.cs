using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class LineAlignmentTests
{
    private static LineAlignment Align(string left, string right, ComparisonOptions? options = null) =>
        LineAlignment.Create(new TextComparer().Compare(left, right, options ?? new ComparisonOptions()));

    [Fact]
    public void MissingParagraphDoesNotDisplaceRelatedReplacements()
    {
        const string left = "5. Removed\n\n6. Rehearse before departure\n\n7. Open gate\n\n8. Verify cargo";
        const string right = "\n\n6. Rehearse before arrival\n\n7. Prepare gate\n\n8. Verify manifest";
        foreach (var (a, b) in new[] { (left, right), (right, left) })
        {
            var alignment = Align(a, b);
            foreach (string number in new[] { "6.", "7.", "8." })
            {
                int x = a.IndexOf(number, StringComparison.Ordinal);
                int y = b.IndexOf(number, StringComparison.Ordinal);
                Assert.Equal(y, alignment.MapOffset(ComparisonSide.Left, x));
                var row = alignment.Rows[alignment.RowAtOffset(ComparisonSide.Left, x)];
                Assert.Equal(AlignedRowKind.Replaced, row.Kind);
                var change = alignment.Comparison.Changes[row.ChangeIndex];
                Assert.Equal(x, change.Left.Text.Start);
                Assert.Equal(y, change.Right.Text.Start);
            }
        }
    }

    [Fact]
    public void DistinctiveParagraphOpeningOutweighsBlankSeparators()
    {
        const string shared = "The ferry crosses the northern channel at ";
        string left = "Removed\n\n" + shared + "noon.\n\nOld ending";
        string right = "\n\n" + shared + "sunset.\n\nNew ending";
        var alignment = Align(left, right);
        Assert.Equal(2, alignment.MapOffset(ComparisonSide.Left, left.IndexOf(shared, StringComparison.Ordinal)));
        foreach (var change in alignment.Comparison.Changes.Reverse())
            left = left.Remove(change.Left.Text.Start, change.Left.Text.Length)
                .Insert(change.Left.Text.Start, right.Substring(change.Right.Text.Start, change.Right.Text.Length));
        Assert.Equal(right, left);
    }

    [Fact]
    public void DifferentEndingsStillAlignInteriorInsertedLines()
    {
        var alignment = Align("one\r\ntwo\r\nthree\r\n", "one\nextra\ntwo\nthree\n");
        Assert.Single(alignment.Comparison.Changes);
        Assert.Equal(new AlignedRow(-1, 1, 0, AlignedRowKind.Added), alignment.Rows[1]);
        Assert.Equal(new AlignedRow(1, 2, 0, AlignedRowKind.Replaced), alignment.Rows[2]);
        var plan = MergeParts.Create(alignment, 0, MergeGranularity.Lines);
        Assert.Equal("one\r\nextra\ntwo\r\nthree\r\n", plan.CreateEdit(1, ComparisonSide.Left).Apply(alignment.Left.Text));
    }

    [Fact]
    public void InsertionsAndDeletionsCreateGapRowsAndAlignMatchingLines()
    {
        var alignment = Align("start\nremove\nsame\nend", "start\nsame\nadded\nmore\nend");
        Assert.Equal(new[]
        {
            new AlignedRow(0, 0, -1, AlignedRowKind.Equal),
            new AlignedRow(1, -1, 0, AlignedRowKind.Removed),
            new AlignedRow(2, 1, -1, AlignedRowKind.Equal),
            new AlignedRow(-1, 2, 1, AlignedRowKind.Added),
            new AlignedRow(-1, 3, 1, AlignedRowKind.Added),
            new AlignedRow(3, 4, -1, AlignedRowKind.Equal)
        }, alignment.Rows);
        Assert.Equal(1, alignment.FirstRowOfChange(0));
        Assert.Equal(3, alignment.FirstRowOfChange(1));
        Assert.Equal(6, alignment.MapOffset(ComparisonSide.Left, 6));
        Assert.Equal(18, alignment.MapOffset(ComparisonSide.Right, 11));
    }

    [Fact]
    public void IgnoredBlanksKeepTheirOriginalPositionsWithoutShiftingMatches()
    {
        var alignment = Align("\nA\r\n\t\nleft\n\nB\n\n", "a\nright\nB\r\nextra\n",
            new ComparisonOptions(IgnoreCase: true, IgnoreBlankLines: true, IgnoreLineEndings: true));
        Assert.Equal(new[]
        {
            new AlignedRow(0, -1, -1, AlignedRowKind.Ignored),
            new AlignedRow(1, 0, -1, AlignedRowKind.Equal),
            new AlignedRow(2, -1, -1, AlignedRowKind.Ignored),
            new AlignedRow(3, 1, 0, AlignedRowKind.Replaced),
            new AlignedRow(4, -1, -1, AlignedRowKind.Ignored),
            new AlignedRow(5, 2, -1, AlignedRowKind.Equal),
            new AlignedRow(6, -1, -1, AlignedRowKind.Ignored),
            new AlignedRow(-1, 3, 1, AlignedRowKind.Added)
        }, alignment.Rows);
        Assert.Equal(7, alignment.RowAtOffset(ComparisonSide.Left, alignment.Left.Text.Length));
        Assert.Equal(alignment.Right.Lines[3].Start,
            alignment.MapOffset(ComparisonSide.Left, alignment.Left.Text.Length));
    }

    [Fact]
    public void IndexUsesAllEngineLineSeparatorsAndPreservesOriginalRanges()
    {
        const string text = "a\r\nb\rc\nd\u0085e\u2028f\u2029 \t";
        var index = TextLineIndex.Create(text);
        Assert.Equal(7, index.Lines.Length);
        Assert.Equal(new[] { "a", "b", "c", "d", "e", "f", " \t" },
            index.Lines.Select(line => text.Substring(line.Content.Start, line.Content.Length)));
        Assert.Equal(new[] { "\r\n", "\r", "\n", "\u0085", "\u2028", "\u2029", "" },
            index.Lines.Select(line => text.Substring(line.Ending.Start, line.Ending.Length)));
        Assert.True(index.Lines[^1].IsBlank);
        Assert.Equal(0, index.FindLine(2));
        Assert.Equal(1, index.FindLine(3));
        Assert.Equal(7, index.FindLine(text.Length));
    }

    [Fact]
    public void EveryPhysicalLineAppearsExactlyOnceInRandomAlignments()
    {
        var random = new Random(83);
        string[] words = ["a\n", "b\r\n", "c\u2028", "\n", " \u0085"];
        string RandomText() => string.Concat(Enumerable.Range(0, random.Next(30))
            .Select(_ => words[random.Next(words.Length)]));

        for (int trial = 0; trial < 300; trial++)
        {
            var options = new ComparisonOptions(IgnoreBlankLines: trial % 2 == 0, IgnoreLineEndings: trial % 3 == 0);
            var alignment = Align(RandomText(), RandomText(), options);
            Assert.Equal(Enumerable.Range(0, alignment.Left.Lines.Length),
                alignment.Rows.Where(row => row.LeftLine >= 0).Select(row => row.LeftLine));
            Assert.Equal(Enumerable.Range(0, alignment.Right.Lines.Length),
                alignment.Rows.Where(row => row.RightLine >= 0).Select(row => row.RightLine));
            for (int rowIndex = 0; rowIndex < alignment.Rows.Length; rowIndex++)
            {
                var row = alignment.Rows[rowIndex];
                if (row.LeftLine >= 0)
                    Assert.Equal(rowIndex, alignment.RowAtOffset(ComparisonSide.Left, alignment.Left.Lines[row.LeftLine].Start));
                if (row.RightLine >= 0)
                    Assert.Equal(rowIndex, alignment.RowAtOffset(ComparisonSide.Right, alignment.Right.Lines[row.RightLine].Start));
                if (row.Kind == AlignedRowKind.Equal)
                {
                    var left = alignment.Left.Lines[row.LeftLine];
                    var right = alignment.Right.Lines[row.RightLine];
                    Assert.Equal(alignment.Left.Text.AsSpan(left.Start, left.Content.Length).ToString(),
                        alignment.Right.Text.AsSpan(right.Start, right.Content.Length).ToString());
                }
            }
        }
    }

    [Fact]
    public void EmptySideAndLargeAlignmentMapGapsWithoutScanningThem()
    {
        string text = string.Concat(Enumerable.Repeat("row\n", 100_000));
        var alignment = Align("", text);
        Assert.Equal(100_000, alignment.Rows.Length);
        Assert.Equal(0, alignment.OffsetAtRow(ComparisonSide.Left, 50_000));
        Assert.Equal(200_000, alignment.OffsetAtRow(ComparisonSide.Right, 50_000));
        Assert.Equal(text.Length, alignment.OffsetAtRow(ComparisonSide.Right, alignment.Rows.Length));
    }
}
