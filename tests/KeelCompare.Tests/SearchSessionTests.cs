using System.Text.RegularExpressions;
using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public sealed class SearchSessionTests
{
    [Fact]
    public void LiteralCountsNavigationAndReplacementOfOverlappingMatches()
    {
        var session = SearchSession.Create("😀banana", new("ANA"));
        Assert.Equal([new TextRange(3, 3), new TextRange(5, 3)], session.Matches.ToArray());
        Assert.Equal(new MatchNavigation(0, false), session.Find(0, true));
        Assert.Equal(new MatchNavigation(1, false), session.Find(4, true));
        Assert.Equal(new MatchNavigation(0, true), session.Find(6, true));
        Assert.Equal(new MatchNavigation(1, true), session.Find(3, false));
        Assert.Equal(1, session.IndexOf(new TextRange(5, 3)));
        Assert.Equal("😀ban$1", session.ReplaceOne(1, "$1").Edit!.Value.Apply(session.Text));
        var all = session.ReplaceAll("X");
        Assert.Equal(1, all.Count);
        Assert.Equal("😀bXna", all.Edit!.Value.Apply(session.Text));
    }

    [Fact]
    public void RegexFindReplaceSupportsCapturesAndMultilineAnchors()
    {
        var session = SearchSession.Create("a1\nB22", new(@"^([a-z])(\d+)$", UseRegex: true));
        Assert.Equal(2, session.Matches.Length);
        Assert.Equal("1:a\nB22", session.ReplaceOne(0, "$2:$1").Edit!.Value.Apply(session.Text));
        var all = session.ReplaceAll("${2}-${1}");
        Assert.Equal(2, all.Count);
        Assert.Equal("1-a\n22-B", all.Edit!.Value.Apply(session.Text));
    }

    [Fact]
    public void ZeroLengthMatchesNavigateAtEofAndReplaceWithoutLooping()
    {
        var session = SearchSession.Create("ab", new(@"(?=a)|$", UseRegex: true));
        Assert.Equal([new TextRange(0, 0), new TextRange(2, 0)], session.Matches.ToArray());
        Assert.Equal(new MatchNavigation(0, true), session.Find(3, true));
        Assert.Equal(new MatchNavigation(0, false), session.Find(2, false));
        Assert.Equal("ab!", session.ReplaceOne(1, "!").Edit!.Value.Apply(session.Text));
        Assert.Equal("!ab!", session.ReplaceAll("!").Edit!.Value.Apply(session.Text));
        Assert.Null(session.ReplaceAll("").Edit);
    }

    [Fact]
    public void StatefulRegexCapturesAreRecreatedInOriginalOrder()
    {
        var session = SearchSession.Create("aa,bb,cc", new(@"\G(\w+),?", UseRegex: true));
        Assert.Equal(3, session.Matches.Length);
        Assert.Equal("aa,[bb]cc", session.ReplaceOne(1, "[$1]").Edit!.Value.Apply(session.Text));
        Assert.Equal("[aa][bb][cc]", session.ReplaceAll("[$1]").Edit!.Value.Apply(session.Text));
    }

    [Fact]
    public void InvalidSlowAndCancelledSearchesFailWithoutChangingText()
    {
        Assert.Throws<RegexParseException>(() => SearchSession.Create("text", new("[", UseRegex: true)));
        Assert.Throws<RegexMatchTimeoutException>(() => SearchSession.Create(new string('a', 10000) + "!",
            new(@"^(a+)+$", MatchCase: true, UseRegex: true)));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => SearchSession.Create("a", new("a"), cancellation.Token));
        var session = SearchSession.Create("a", new("a", MatchCase: true));
        Assert.Null(session.ReplaceOne(0, "a").Edit);
        Assert.Throws<OperationCanceledException>(() => session.ReplaceAll("b", cancellation.Token));
    }

    [Fact]
    public void CountsAndReplacesOneHundredThousandRegexMatches()
    {
        string text = string.Join('\n', Enumerable.Range(0, 100_000).Select(i => $"id:{i}"));
        var session = SearchSession.Create(text, new(@"^id:(\d+)$", UseRegex: true));
        Assert.Equal(100_000, session.Matches.Length);
        var plan = session.ReplaceAll("row:$1");
        Assert.Equal(100_000, plan.Count);
        string updated = plan.Edit!.Value.Apply(text);
        Assert.StartsWith("row:0\nrow:1\n", updated);
        Assert.EndsWith("\nrow:99999", updated);
    }
}
