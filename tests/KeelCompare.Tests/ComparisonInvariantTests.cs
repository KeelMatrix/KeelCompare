using System.Globalization;
using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class ComparisonInvariantTests
{
    private readonly TextComparer _comparer = new();

    [Fact]
    public void AllFiltersRespectPhysicalRangesAndAnIndependentLineOracle()
    {
        var random = new Random(2701);
        string[] pieces = ["a", "A", "b", " ", "\t", "\u2003", "\r", "\n", "\r\n",
            "\u0085", "\u2028", "\u2029", "e\u0301", "👩🏽‍💻", "\0"];

        for (int trial = 0; trial < 1600; trial++)
        {
            string left = Input(), right = Input();
            // Include correlated documents to exercise common edges and equality under filters.
            if (trial % 3 == 0)
                right = left.Replace("a", "A", StringComparison.Ordinal).Replace("\r\n", "\n", StringComparison.Ordinal);
            var options = Options(trial % 64);
            var a = Parse(left, options);
            var b = Parse(right, options);
            var result = _comparer.Compare(left, right, options);
            bool equal = Equivalent(a, b, options);
            var expected = left == right ? ComparisonStatus.Identical
                : equal ? ComparisonStatus.EqualWithFilters : ComparisonStatus.Different;
            Assert.True(expected == result.Status, Diagnostic(left, right, options, trial));

            int previousLeft = 0, previousRight = 0;
            foreach (var change in result.Changes)
            {
                ValidateRange(change.Left, a, left.Length, previousLeft);
                ValidateRange(change.Right, b, right.Length, previousRight);
                Assert.True(change.Left.Count + change.Right.Count > 0);
                Assert.True(Equivalent(a[previousLeft..change.Left.Start], b[previousRight..change.Right.Start], options),
                    Diagnostic(left, right, options, trial));
                previousLeft = change.Left.Start + change.Left.Count;
                previousRight = change.Right.Start + change.Right.Count;
            }
            Assert.True(Equivalent(a[previousLeft..], b[previousRight..], options), Diagnostic(left, right, options, trial));
        }

        string Input() => string.Concat(Enumerable.Range(0, random.Next(50))
            .Select(_ => pieces[random.Next(pieces.Length)]));
    }

    [Fact]
    public void CopyingAllBlocksUnderAnyFilterProducesAnEquivalentDocument()
    {
        var random = new Random(4837);
        string[] pieces = ["a\r", "A\n", "b\r\n", "c\u0085", "a \n", "\r", "\n", " \t\r",
            "\u2028", "\u2029", "end", " "];
        for (int trial = 0; trial < 2000; trial++)
        {
            string left = Input(), right = Input();
            var options = Options(trial % 64);
            var comparison = _comparer.Compare(left, right, options);
            var alignment = LineAlignment.Create(comparison);
            foreach (var destination in new[] { ComparisonSide.Left, ComparisonSide.Right })
            {
                string target = destination == ComparisonSide.Left ? left : right;
                string source = destination == ComparisonSide.Left ? right : left;
                string merged = target;
                for (int i = comparison.Changes.Length - 1; i >= 0; i--)
                    merged = ChangeTransfer.Create(alignment, i, destination).Apply(merged);
                Assert.True(Equivalent(Parse(source, options), Parse(merged, options), options),
                    System.Text.Json.JsonSerializer.Serialize(new { source, target, merged, options, trial }));
            }
        }

        string Input() => string.Concat(Enumerable.Range(0, random.Next(15))
            .Select(_ => pieces[random.Next(pieces.Length)]));
    }

    [Fact]
    public void RepeatedlyCopyingTheFirstChangeConvergesAfterRecomparison()
    {
        var random = new Random(731);
        string[] pieces = ["a\r", "A\n", "b\r\n", "\n", "\r", " \t\r", "\u2028", "x", " "];
        for (int trial = 0; trial < 400; trial++)
        {
            string source = Input(), target = Input();
            var options = Options(trial % 64);
            int moves = 0;
            while (true)
            {
                var result = _comparer.Compare(source, target, options);
                if (result.Changes.IsEmpty)
                    break;
                string previous = target;
                target = ChangeTransfer.Create(LineAlignment.Create(result), 0, ComparisonSide.Right).Apply(target);
                Assert.NotEqual(previous, target);
                Assert.True(++moves <= 50, Diagnostic(source, target, options, trial));
            }
            Assert.True(Equivalent(Parse(source, options), Parse(target, options), options));
        }

        string Input() => string.Concat(Enumerable.Range(0, random.Next(12))
            .Select(_ => pieces[random.Next(pieces.Length)]));
    }

    [Fact]
    public void FilteredInlineRangesRemainOrderedAndOnOriginalGraphemeBoundaries()
    {
        var random = new Random(816);
        string[] pieces = ["a", "A", "\t", " ", "\r", "\n", "\u0085", "\u2028", "\u2029",
            "👩🏽‍💻", "🇯", "🇵", "e\u0301", "\u0600", "\u06dd", "\u200d", "\u0308", "न",
            "\u094d", "\ud800", "\udc00", "\u2003"];
        for (int trial = 0; trial < 1200; trial++)
        {
            string left = Input(), right = Input();
            var options = Options(trial % 64);
            var result = _comparer.Compare(left, right, options);
            var a = StringInfo.ParseCombiningCharacters(left).Append(left.Length).ToHashSet();
            var b = StringInfo.ParseCombiningCharacters(right).Append(right.Length).ToHashSet();

            for (int index = 0; index < result.Changes.Length; index++)
            {
                var line = result.Changes[index];
                var words = result.CompareWords(index);
                Check(words.Changes, line.Left.Text, line.Right.Text);
                Check(result.CompareWordParts(index).Changes, line.Left.Text, line.Right.Text);
                for (int j = 0; j < words.Changes.Length; j++)
                {
                    var word = words.Changes[j];
                    Check(words.CompareCharacters(j), word.Left, word.Right);
                }
            }

            void Check(IReadOnlyList<TextChange> changes, TextRange leftParent, TextRange rightParent)
            {
                int previousLeft = leftParent.Start, previousRight = rightParent.Start;
                foreach (var change in changes)
                {
                    var x = change.Left;
                    var y = change.Right;
                    Assert.InRange(x.Start, previousLeft, leftParent.End);
                    Assert.InRange(y.Start, previousRight, rightParent.End);
                    Assert.InRange(x.End, x.Start, leftParent.End);
                    Assert.InRange(y.End, y.Start, rightParent.End);
                    Assert.True(x.Length + y.Length > 0);
                    Assert.True(a.Contains(x.Start) && a.Contains(x.End) && b.Contains(y.Start) && b.Contains(y.End),
                        Diagnostic(left, right, options, trial) + $" {change}");
                    previousLeft = x.End;
                    previousRight = y.End;
                }
            }
        }

        string Input() => string.Concat(Enumerable.Range(0, random.Next(40))
            .Select(_ => pieces[random.Next(pieces.Length)]));
    }

    private static ComparisonOptions Options(int bits) =>
        new((bits & 1) != 0, (bits & 2) != 0, (bits & 4) != 0, (bits & 8) != 0, (bits & 16) != 0, (bits & 32) != 0);

    private static string Diagnostic(string left, string right, ComparisonOptions options, int trial) =>
        System.Text.Json.JsonSerializer.Serialize(new { left, right, options, trial });

    private static void ValidateRange(LineRange range, OracleLine[] lines, int length, int previous)
    {
        Assert.InRange(range.Start, previous, lines.Length);
        Assert.InRange(range.Count, 0, lines.Length - range.Start);
        int start = range.Start == lines.Length ? length : lines[range.Start].Start;
        int end = range.Count == 0 ? start : lines[range.Start + range.Count - 1].End;
        Assert.Equal(new TextRange(start, end - start), range.Text);
    }

    private static bool Equivalent(OracleLine[] left, OracleLine[] right, ComparisonOptions options)
    {
        var a = left.Where(line => !options.IgnoreBlankLines || !line.Blank).ToArray();
        var b = right.Where(line => !options.IgnoreBlankLines || !line.Blank).ToArray();
        if (a.Length != b.Length)
            return false;
        var comparison = options.IgnoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        for (int i = 0; i < a.Length; i++)
        {
            if (!string.Equals(a[i].Body, b[i].Body, comparison) || a[i].Ending != b[i].Ending)
                return false;
        }
        return true;
    }

    // Deliberately separate from TextLineIndex and the core line scanner.
    private static OracleLine[] Parse(string text, ComparisonOptions options)
    {
        var lines = new List<OracleLine>();
        int start = 0;
        while (start < text.Length)
        {
            int cursor = start;
            while (cursor < text.Length && text[cursor] is not ('\r' or '\n' or '\u0085' or '\u2028' or '\u2029'))
                cursor++;

            string body = text[start..cursor];
            int end = cursor;
            if (end < text.Length)
            {
                char separator = text[end++];
                if (separator == '\r' && end < text.Length && text[end] == '\n')
                    end++;
            }

            string ending = text[cursor..end];
            bool blank = string.IsNullOrWhiteSpace(body);
            if (options.IgnoreTrailingWhitespace) body = body.TrimEnd();
            if (options.IgnoreAllWhitespace) body = string.Concat(body.Where(c => !char.IsWhiteSpace(c)));
            if (options.NormalizeUnicode) body = body.Normalize(System.Text.NormalizationForm.FormC);
            lines.Add(new OracleLine(start, end, body,
                options.IgnoreLineEndings && ending.Length > 0 ? "\n" : ending, blank));
            start = end;
        }
        return lines.ToArray();
    }

    private sealed record OracleLine(int Start, int End, string Body, string Ending, bool Blank);
}
