using System.Globalization;
using System.Text;
using KeelCompare.Core;
using Xunit;
using static KeelCompare.Tests.LineComparisonTests;

namespace KeelCompare.Tests;

public class InlineComparisonTests
{
    private readonly TextComparer _comparer = new();

    [Fact]
    public void RefinesOnlyTheSelectedBlockUsingAbsoluteOffsets()
    {
        const string left = "old\r\ncommon\nThe colour is blue.\n";
        const string right = "much longer\r\ncommon\nThe color is bluish!\n";
        var result = _comparer.Compare(left, right, new ComparisonOptions());
        Assert.Equal(2, result.Changes.Length);
        var words = result.CompareWords(1);

        Assert.Equal(2, words.Changes.Length);
        Assert.Equal("colour", Slice(left, words.Changes[0].Left));
        Assert.Equal("color", Slice(right, words.Changes[0].Right));
        Assert.Equal("blue.", Slice(left, words.Changes[1].Left));
        Assert.Equal("bluish!", Slice(right, words.Changes[1].Right));
        var deletion = Assert.Single(words.CompareCharacters(0));
        Assert.Equal(new TextRange(left.IndexOf("ur", StringComparison.Ordinal), 1), deletion.Left);
        Assert.Equal(new TextRange(right.IndexOf("r is", StringComparison.Ordinal), 0), deletion.Right);
        CheckHierarchy(left, right, result);
    }

    [Fact]
    public void AlignsWordsAcrossInsertedLinesInsideOneReplacement()
    {
        const string left = "Item red\nPrice 18\n";
        const string right = "Item blue\nAvailable today\nPrice 19\n";
        var result = _comparer.Compare(left, right, new ComparisonOptions());
        Assert.Single(result.Changes);
        var words = result.CompareWords(0);
        Assert.Equal("18", Slice(left, words.Changes[^1].Left));
        Assert.Equal("19", Slice(right, words.Changes[^1].Right));
        var digits = Assert.Single(words.CompareCharacters(words.Changes.Length - 1));
        Assert.Equal("8", Slice(left, digits.Left));
        Assert.Equal("9", Slice(right, digits.Right));
        CheckHierarchy(left, right, result);
    }

    [Theory]
    [InlineData("e\u0301", "e\u0300")]
    [InlineData("é", "e\u0301")]
    [InlineData("🚀", "🚁")]
    [InlineData("👩🏽‍💻", "👨🏽‍💻")]
    [InlineData("🇯🇵", "🇯🇲")]
    [InlineData("1️⃣", "2️⃣")]
    [InlineData("a\u0301\u0327", "a")]
    [InlineData("\r\n", "\n")]
    public void CharacterChangesNeverSplitTextElements(string removed, string added)
    {
        string left = "prefix" + removed + "suffix";
        string right = "prefix" + added + "suffix";
        var result = _comparer.Compare(left, right, new ComparisonOptions());
        var words = result.CompareWords(0);

        Assert.Single(words.Changes);
        var character = Assert.Single(words.CompareCharacters(0));
        Assert.Equal(removed, Slice(left, character.Left));
        Assert.Equal(added, Slice(right, character.Right));
        CheckHierarchy(left, right, result);
    }

    [Fact]
    public void WordTokensSeparateWhitespacePunctuationAndIdentifiers()
    {
        const string left = "one, user_id = 41.";
        const string right = "one; user_id = 42.";
        var words = _comparer.Compare(left, right, new ComparisonOptions()).CompareWords(0);
        Assert.Equal(new[] { ",", "41" }, words.Changes.Select(c => Slice(left, c.Left)));
        Assert.Equal(new[] { ";", "42" }, words.Changes.Select(c => Slice(right, c.Right)));
    }

    [Fact]
    public void FiltersPreserveOriginalPositionsWithoutHighlightingHiddenGaps()
    {
        const string left = "\nSame\r\nAlpha red   \r\n\t \nBlue!\t\n";
        const string right = "same\nalpha green\nblue?\r\n";
        var options = new ComparisonOptions(true, true, true, true);
        var result = _comparer.Compare(left, right, options);

        var block = Assert.Single(result.Changes);
        Assert.Equal(2, block.Left.Start);
        Assert.Equal(3, block.Left.Count);
        Assert.Equal(1, block.Right.Start);
        var words = result.CompareWords(0);
        Assert.Equal(new[] { "red", "!" }, words.Changes.Select(c => Slice(left, c.Left)));
        Assert.Equal(new[] { "green", "?" }, words.Changes.Select(c => Slice(right, c.Right)));
    }

    [Fact]
    public void IgnoresCaseAtEveryLevelIncludingSupplementaryLetters()
    {
        const string left = "𝔸 \U00010400abc";
        const string right = "𝔸 \U00010428ABd";
        var words = _comparer.Compare(left, right, new ComparisonOptions(IgnoreCase: true)).CompareWords(0);
        var change = Assert.Single(words.CompareCharacters(0));
        Assert.Equal("c", Slice(left, change.Left));
        Assert.Equal("d", Slice(right, change.Right));
    }

    [Fact]
    public void IgnoringSpacesNeverCutsAUnicodePrependCluster()
    {
        const string left = "\u0600   \n";
        const string right = "X\n";
        var words = _comparer.Compare(left, right,
            new ComparisonOptions(IgnoreTrailingWhitespace: true)).CompareWords(0);
        var change = Assert.Single(words.CompareCharacters(0));
        Assert.Equal("\u0600 ", Slice(left, change.Left));
    }

    [Theory]
    [InlineData("a", "x", "z")]
    [InlineData("e\u0301", "a\u0301", "a\u0300")]
    [InlineData("中", "a\u0301", "a\u0301\u0308")]
    [InlineData("plain text ", "👉🏾", "👉🏻")]
    [InlineData("abc ", "left\r\nright", "left\nright")]
    [InlineData("hello ", "extra ", "")]
    public void LongInputsTrimOnlyWholeTokens(string repeated, string removed, string added)
    {
        string run = string.Concat(Enumerable.Repeat(repeated, 5000));
        string left = run + removed + run + "\r\n";
        string right = run + added + run + "\r\n";
        var result = _comparer.Compare(left, right, new ComparisonOptions());
        CheckHierarchy(left, right, result);
    }

    [Fact]
    public void FilteredUnicodeWhitespaceAndAstralLettersKeepTheirOffsets()
    {
        const string left = "start\u2003\U00010400 \r\n";
        const string right = "start\u2003\U00010401\n";
        var result = _comparer.Compare(left, right,
            new ComparisonOptions(IgnoreTrailingWhitespace: true, IgnoreLineEndings: true));
        var words = result.CompareWords(0);
        Assert.Single(words.Changes);
        var change = Assert.Single(words.CompareCharacters(0));
        Assert.Equal(new TextRange(6, 2), change.Left);
        Assert.Equal(new TextRange(6, 2), change.Right);
    }

    [Fact]
    public void LongUnicodeWordsHandleDifferentPrefixAndSuffixLengths()
    {
        string run = new('語', 5000);
        foreach (var (left, right) in new[]
        {
            (run + "A", run + "B"),
            (run, "extra " + run),
            ("A" + run + "B", "Z" + run + "Y"),
            (run + new string('x', 5000) + run, run + "b" + run)
        })
            CheckHierarchy(left, right, _comparer.Compare(left, right, new ComparisonOptions()));
    }

    [Fact]
    public void InvalidUtf16RemainsLossless()
    {
        const string left = "a\ud83db\ufffd";
        const string right = "a\ud83cb\udc00";
        CheckHierarchy(left, right, _comparer.Compare(left, right, new ComparisonOptions()));
    }

    [Fact]
    public void DetailsRejectUnknownIndicesAndHonorCancellation()
    {
        var result = _comparer.Compare("a", "b", new ComparisonOptions());
        var words = result.CompareWords(0);
        var token = new CancellationToken(canceled: true);
        Assert.Throws<OperationCanceledException>(() => result.CompareWords(0, token));
        Assert.Throws<OperationCanceledException>(() => words.CompareCharacters(0, token));
        Assert.Throws<ArgumentOutOfRangeException>(() => result.CompareWords(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => words.CompareCharacters(1));
    }

    [Fact]
    public void EveryLevelReconstructsRandomUnicodeAndMixedEndings()
    {
        var random = new Random(127);
        string[] pieces = ["a", " ", "_", "!", "\t", "\r", "\n", "\r\n", "\u2028",
            "👩🏾‍🔬", "é", "e\u0301", "🇯🇵", "\u0308", "中", "न", "\u200d", "ع", "ß", "12"];
        string Input() => string.Concat(Enumerable.Range(0, random.Next(35))
            .Select(_ => pieces[random.Next(pieces.Length)]));

        for (int i = 0; i < 600; i++)
        {
            string left = Input(), right = Input();
            CheckHierarchy(left, right, _comparer.Compare(left, right, new ComparisonOptions()));
        }
    }

    private static void CheckHierarchy(string left, string right, ComparisonResult result)
    {
        AssertReconstructs(left, right, result);
        var a = StringInfo.ParseCombiningCharacters(left).Append(left.Length).ToHashSet();
        var b = StringInfo.ParseCombiningCharacters(right).Append(right.Length).ToHashSet();
        for (int i = 0; i < result.Changes.Length; i++)
        {
            var block = result.Changes[i];
            var words = result.CompareWords(i);
            CheckChildren(block.Left.Text, block.Right.Text, words.Changes);
            for (int j = 0; j < words.Changes.Length; j++)
            {
                var word = words.Changes[j];
                CheckChildren(word.Left, word.Right, words.CompareCharacters(j));
            }
        }

        void CheckChildren(TextRange x, TextRange y, IReadOnlyList<TextChange> children)
        {
            var output = new StringBuilder();
            int p = x.Start, q = y.Start;
            Assert.NotEmpty(children);
            foreach (var child in children)
            {
                Assert.InRange(child.Left.Start, p, x.End);
                Assert.InRange(child.Right.Start, q, y.End);
                Assert.Contains(child.Left.Start, a);
                Assert.Contains(child.Left.End, a);
                Assert.Contains(child.Right.Start, b);
                Assert.Contains(child.Right.End, b);
                Assert.Equal(child.Left.Start - p, child.Right.Start - q);
                output.Append(left, p, child.Left.Start - p);
                output.Append(right, child.Right.Start, child.Right.Length);
                p = child.Left.End;
                q = child.Right.End;
            }
            output.Append(left, p, x.End - p);
            Assert.Equal(Slice(right, y), output.ToString());
        }
    }
}
