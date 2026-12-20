using System.Globalization;
using System.Text.Encodings.Web;
using KeelCompare.Core;

namespace KeelCompare.Application;

public static class ComparisonReport
{
    public static string Summary(LineAlignment alignment, string leftName, string rightName,
        CancellationToken cancellationToken = default)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        WriteSummary(writer, alignment, leftName, rightName, cancellationToken);
        return writer.ToString();
    }

    public static void WriteSummary(TextWriter writer, LineAlignment alignment, string leftName, string rightName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = alignment.Comparison;
        var counts = ChangeCounts.From(result, cancellationToken);
        writer.WriteLine("KeelCompare comparison");
        writer.WriteLine($"Left — {leftName}");
        writer.WriteLine($"Right — {rightName}");
        writer.WriteLine(Status(result));
        writer.WriteLine($"Filters — {Filters(result.Options)}");
        writer.WriteLine($"{counts.Added} added, {counts.Removed} removed, {counts.Replaced} replaced blocks");
        for (int i = 0; i < result.Changes.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var change = result.Changes[i];
            writer.WriteLine();
            writer.WriteLine($"Change {i + 1} — {Kind(change)}");
            WriteSide(alignment.Left, change.Left, "Left", "-");
            WriteSide(alignment.Right, change.Right, "Right", "+");
        }

        void WriteSide(TextLineIndex index, LineRange range, string label, string prefix)
        {
            writer.WriteLine($"{label} — {RangeLabel(range)}");
            for (int lineNumber = range.Start; lineNumber < range.Start + range.Count; lineNumber++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var line = index.Lines[lineNumber];
                writer.Write(prefix);
                writer.Write(' ');
                writer.Write(index.Text.AsSpan(line.Start, line.Content.Length));
                writer.WriteLine($" [{EndingLabel(index, line)}]");
            }
        }
    }

    public static void WriteHtml(TextWriter writer, LineAlignment alignment, string leftName, string rightName,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = alignment.Comparison;
        var counts = ChangeCounts.From(result, cancellationToken);
        writer.Write("""
            <!doctype html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>KeelCompare comparison</title>
            <style>
            body{font:15px system-ui,sans-serif;margin:24px;color:#1c2c40;background:#fff}
            h1{font-size:22px;margin:0 0 12px} p{margin:6px 0} table{border-collapse:collapse;width:100%;table-layout:fixed;margin-top:18px}
            caption{text-align:left;font-weight:600;padding-bottom:8px}
            th,td{border-bottom:1px solid #d4dde8;padding:5px 8px;vertical-align:top}
            thead th{text-align:left;background:#f3f5f8} .number{width:4.8em;text-align:right;color:#52647a;font-size:12px}
            pre{font:14px ui-monospace,Consolas,monospace;white-space:pre-wrap;overflow-wrap:anywhere;margin:0}
            .ending{font-size:11px;color:#52647a} .removed{background:#ffebed} .added{background:#e5f6ea}
            .gap{background:#f3f5f8} .marker{font-weight:600;color:#52647a}
            @media(prefers-color-scheme:dark){body{background:#161b22;color:#e6edf3}thead th,.gap{background:#242b35}
            th,td{border-color:#394554}.number,.ending,.marker{color:#aebdce}.removed{background:#492a32}.added{background:#204133}}
            @media print{body{margin:0}thead{display:table-header-group}tr{break-inside:avoid}}
            </style>
            </head>
            <body><h1>KeelCompare comparison</h1>
            """);
        writer.Write("<p><strong>");
        Encode(Status(result));
        writer.Write("</strong> · ");
        Encode($"{counts.Added} added, {counts.Removed} removed, {counts.Replaced} replaced blocks");
        writer.Write("</p><p>Filters — ");
        Encode(Filters(result.Options));
        writer.Write("</p><table><caption>Aligned text comparison</caption><colgroup><col class=\"number\"><col><col class=\"number\"><col></colgroup>");
        writer.Write("<thead><tr><th scope=\"col\" colspan=\"2\">Left — ");
        Encode(leftName);
        writer.Write("</th><th scope=\"col\" colspan=\"2\">Right — ");
        Encode(rightName);
        writer.Write("</th></tr></thead><tbody>");

        foreach (var row in alignment.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.Write("<tr>");
            WriteCell(alignment.Left, row.LeftLine, row.Kind, true);
            WriteCell(alignment.Right, row.RightLine, row.Kind, false);
            writer.Write("</tr>");
        }
        writer.Write("</tbody></table></body></html>");

        void WriteCell(TextLineIndex index, int number, AlignedRowKind kind, bool left)
        {
            string style = number < 0 ? "gap" : kind is AlignedRowKind.Added or AlignedRowKind.Removed or AlignedRowKind.Replaced
                ? left ? "removed" : "added" : string.Empty;
            writer.Write($"<th scope=\"row\" class=\"number {style}\">");
            writer.Write(kind switch
            {
                AlignedRowKind.Added => "<span class=\"marker\" aria-label=\"Added on right\">+</span> ",
                AlignedRowKind.Removed => "<span class=\"marker\" aria-label=\"Removed from right\">−</span> ",
                AlignedRowKind.Replaced => "<span class=\"marker\" aria-label=\"Replacement\">~</span> ",
                _ => string.Empty
            });
            writer.Write(number < 0 ? "—" : (number + 1).ToString(CultureInfo.InvariantCulture));
            writer.Write($"</th><td class=\"{style}\">");
            if (number >= 0)
            {
                var line = index.Lines[number];
                writer.Write("<pre>");
                Encode(index.Text.Substring(line.Start, line.Content.Length));
                writer.Write("</pre><span class=\"ending\">");
                Encode(EndingLabel(index, line));
                writer.Write("</span>");
            }
            else
            {
                writer.Write("<span class=\"marker\" aria-label=\"Alignment gap\">—</span>");
            }
            writer.Write("</td>");
        }

        void Encode(string value) => HtmlEncoder.Default.Encode(writer, value);
    }

    private static string RangeLabel(LineRange range) => range.Count switch
    {
        0 => $"Insertion point before line {range.Start + 1}",
        1 => $"Line {range.Start + 1}",
        _ => $"Lines {range.Start + 1}–{range.Start + range.Count}"
    };

    private static string Kind(LineChange change) =>
        change.Left.Count == 0 ? "Added on right" : change.Right.Count == 0 ? "Removed from right" : "Replacement";

    private static string Status(ComparisonResult result) => result.Status switch
    {
        ComparisonStatus.Identical => "Texts are identical",
        ComparisonStatus.EqualWithFilters => "Equal with active filters",
        _ => "Texts differ"
    };

    private static string Filters(ComparisonOptions options)
    {
        var active = new List<string>();
        if (options.IgnoreCase) active.Add("Ignore case");
        if (options.IgnoreTrailingWhitespace) active.Add("Ignore trailing whitespace");
        if (options.IgnoreBlankLines) active.Add("Ignore blank lines");
        if (options.IgnoreLineEndings) active.Add("Ignore line endings");
        if (options.IgnoreAllWhitespace) active.Add("Ignore all whitespace within lines");
        if (options.NormalizeUnicode) active.Add("Normalize Unicode (NFC)");
        return active.Count == 0 ? "Exact comparison" : string.Join(", ", active);
    }

    public static string EndingLabel(TextLineIndex index, TextLine line) =>
        index.Text.AsSpan(line.ContentEnd, line.End - line.ContentEnd) switch
        {
            "\r\n" => "CRLF", "\r" => "CR", "\n" => "LF", "\u0085" => "NEL",
            "\u2028" => "LS", "\u2029" => "PS", _ => "EOF"
        };
}
