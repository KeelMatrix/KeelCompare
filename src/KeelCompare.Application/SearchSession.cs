using System.Collections.Immutable;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using KeelCompare.Core;

namespace KeelCompare.Application;

public readonly record struct SearchQuery(string Pattern, bool MatchCase = false, bool UseRegex = false);
public readonly record struct MatchNavigation(int Index, bool Wrapped);
public readonly record struct ReplacementPlan(TextEdit? Edit, int Count);

/// <summary>Matches against a single immutable document snapshot, in original UTF-16 coordinates.</summary>
public sealed class SearchSession
{
    private const int MaximumMatches = 2_000_000;
    private const int MaximumReplacementLength = 64 * 1024 * 1024;
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(5);
    private readonly Regex? _regex;

    private SearchSession(string text, SearchQuery query, ImmutableArray<TextRange> matches, Regex? regex)
    {
        Text = text;
        Query = query;
        Matches = matches;
        _regex = regex;
    }

    public string Text { get; }
    public SearchQuery Query { get; }
    public ImmutableArray<TextRange> Matches { get; }

    public static SearchSession Create(string text, SearchQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(query.Pattern);
        cancellationToken.ThrowIfCancellationRequested();
        if (query.Pattern.Length == 0)
            return new SearchSession(text, query, [], null);

        var clock = Stopwatch.StartNew();
        var matches = ImmutableArray.CreateBuilder<TextRange>();
        Regex? regex = null;
        if (query.UseRegex)
        {
            var options = RegexOptions.CultureInvariant | RegexOptions.Multiline;
            if (!query.MatchCase)
                options |= RegexOptions.IgnoreCase;
            regex = new Regex(query.Pattern, options, MatchTimeout);
            for (var match = regex.Match(text); match.Success; match = match.NextMatch())
                Add(match.Index, match.Length);
        }
        else
        {
            var comparison = query.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            for (int start = 0; start <= text.Length - query.Pattern.Length;)
            {
                int index = text.IndexOf(query.Pattern, start, comparison);
                if (index < 0)
                    break;
                Add(index, query.Pattern.Length);
                start = index + 1;
            }
        }
        CheckBudget(clock, cancellationToken);
        return new SearchSession(text, query, matches.DrainToImmutable(), regex);

        void Add(int index, int length)
        {
            if (regex is not null || (matches.Count & 1023) == 0)
                CheckBudget(clock, cancellationToken);
            if (matches.Count == MaximumMatches)
                throw new InvalidOperationException("Too many matches. Use a more specific search.");
            matches.Add(new TextRange(index, length));
        }
    }

    public MatchNavigation? Find(int boundary, bool forward)
    {
        if (Matches.IsEmpty)
            return null;
        int index = LowerBound(boundary);
        if (forward)
            return index < Matches.Length ? new(index, false) : new(0, true);
        return index > 0 ? new(index - 1, false) : new(Matches.Length - 1, true);
    }

    public int IndexOf(TextRange range)
    {
        int index = LowerBound(range.Start);
        return index < Matches.Length && Matches[index] == range ? index : -1;
    }

    private int LowerBound(int start)
    {
        int first = 0, end = Matches.Length;
        while (first < end)
        {
            int middle = first + (end - first) / 2;
            if (Matches[middle].Start < start)
                first = middle + 1;
            else
                end = middle;
        }
        return first;
    }

    public ReplacementPlan ReplaceOne(int matchIndex, string replacement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        ArgumentOutOfRangeException.ThrowIfNegative(matchIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(matchIndex, Matches.Length);
        cancellationToken.ThrowIfCancellationRequested();
        var range = Matches[matchIndex];
        if (_regex is not null)
        {
            // Re-enumerate in original order to preserve stateful constructs
            // such as \G and the capture context of the selected match.
            var clock = Stopwatch.StartNew();
            var match = _regex.Match(Text);
            for (int i = 0; i < matchIndex; i++)
            {
                CheckBudget(clock, cancellationToken);
                match = match.NextMatch();
            }
            replacement = match.Result(replacement);
            CheckBudget(clock, cancellationToken);
        }
        CheckOutput((long)Text.Length - range.Length + replacement.Length);
        return new ReplacementPlan(Text.AsSpan(range.Start, range.Length).SequenceEqual(replacement) ? null
            : new TextEdit(range, replacement), 1);
    }

    /// <summary>Replaces nonoverlapping matches from left to right in one undoable edit.</summary>
    public ReplacementPlan ReplaceAll(string replacement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(replacement);
        cancellationToken.ThrowIfCancellationRequested();
        if (Matches.IsEmpty)
            return new ReplacementPlan(null, 0);

        var clock = Stopwatch.StartNew();
        var output = new StringBuilder(Math.Min(Text.Length, MaximumReplacementLength));
        int cursor = 0, count = 0;
        if (_regex is not null)
        {
            for (var match = _regex.Match(Text); match.Success; match = match.NextMatch())
            {
                CheckBudget(clock, cancellationToken);
                Append(new TextRange(match.Index, match.Length), match.Result(replacement));
            }
        }
        else
        {
            foreach (var range in Matches)
            {
                CheckBudget(clock, cancellationToken);
                if (range.Start >= cursor)
                    Append(range, replacement);
            }
        }
        CheckOutput((long)output.Length + Text.Length - cursor);
        output.Append(Text, cursor, Text.Length - cursor);
        CheckBudget(clock, cancellationToken);
        string updated = output.ToString();
        return new ReplacementPlan(updated == Text ? null : new TextEdit(new TextRange(0, Text.Length), updated), count);

        void Append(TextRange range, string value)
        {
            CheckOutput((long)output.Length + range.Start - cursor + value.Length);
            output.Append(Text, cursor, range.Start - cursor);
            output.Append(value);
            cursor = range.End;
            count++;
        }
    }

    private void CheckOutput(long length)
    {
        if (length > Math.Max(Text.Length, MaximumReplacementLength))
            throw new InvalidOperationException("The replacement would produce too much text. Replace smaller groups of matches.");
    }

    private static void CheckBudget(Stopwatch clock, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (clock.Elapsed > OperationTimeout)
            throw new TimeoutException("Search timed out. Use a simpler or more specific pattern.");
    }
}
