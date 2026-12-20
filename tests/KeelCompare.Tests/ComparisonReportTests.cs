using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class ComparisonReportTests
{
    [Fact]
    public void HtmlEscapesBothInputsAndLabelsAndShowsAlignmentAndFilters()
    {
        var comparison = new TextComparer().Compare("same\n<script>alert(1)</script>\r\n",
            "same\nextra\n<tag>&\"value\"\n", new ComparisonOptions(IgnoreCase: true,
                IgnoreAllWhitespace: true, NormalizeUnicode: true));
        var alignment = LineAlignment.Create(comparison);
        using var writer = new StringWriter();
        ComparisonReport.WriteHtml(writer, alignment, "<left>", "right&");
        string html = writer.ToString();
        Assert.Contains("<!doctype html>", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.Contains("&lt;tag&gt;&amp;&quot;value&quot;", html);
        Assert.Contains("&lt;left&gt;", html);
        Assert.Contains("right&amp;", html);
        Assert.Contains("Ignore case", html);
        Assert.Contains("Ignore all whitespace within lines", html);
        Assert.Contains("Normalize Unicode (NFC)", html);
        Assert.Contains("CRLF", html);
        Assert.Contains("Alignment gap", html);
        Assert.DoesNotContain("<script>", html);
    }

    [Fact]
    public void PlainSummaryIncludesOriginalBlockContentsAndEndingLabels()
    {
        var alignment = LineAlignment.Create(new TextComparer().Compare("anchor\nold\r", "anchor\nnew",
            new ComparisonOptions()));
        string summary = ComparisonReport.Summary(alignment, "left", "right");
        Assert.Contains("1 replaced", summary);
        Assert.Contains("Exact comparison", summary);
        Assert.Contains("- old [CR]", summary);
        Assert.Contains("+ new [EOF]", summary);
    }

    [Fact]
    public void HtmlDistinguishesChangesWithoutRelyingOnColor()
    {
        var alignment = LineAlignment.Create(new TextComparer().Compare("old\nanchor\nremoved\nend\n",
            "new\nanchor\nend\nadded\n", new ComparisonOptions()));
        using var writer = new StringWriter();
        ComparisonReport.WriteHtml(writer, alignment, "left", "right");
        string html = writer.ToString();
        Assert.Contains("aria-label=\"Replacement\">~", html);
        Assert.Contains("aria-label=\"Removed from right\">−", html);
        Assert.Contains("aria-label=\"Added on right\">+", html);
    }

    [Fact]
    public void CancelledReportsDoNotWriteEvenWhenTheComparisonIsEmpty()
    {
        var alignment = LineAlignment.Create(new TextComparer().Compare("", "", new ComparisonOptions()));
        using var writer = new StringWriter();
        var token = new CancellationToken(canceled: true);
        Assert.Throws<OperationCanceledException>(() => ComparisonReport.WriteSummary(writer, alignment, "left", "right", token));
        Assert.Throws<OperationCanceledException>(() => ComparisonReport.WriteHtml(writer, alignment, "left", "right", token));
        Assert.Equal(string.Empty, writer.ToString());
    }
}
