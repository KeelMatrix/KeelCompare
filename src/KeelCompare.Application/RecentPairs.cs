using System.Collections.Immutable;

namespace KeelCompare.Application;

public sealed record RecentComparisonPair(string LeftPath, string RightPath);

/// <summary>Opt-in history of ordered local file paths. No document content is retained.</summary>
public sealed class RecentPairs
{
    public const int Limit = 10;
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly string? _path;

    public RecentPairs(string? path = null)
    {
        _path = path;
        Apply(Validate(path is null ? null : LocalJsonFile.Load<SavedHistory>(path)));
    }

    private static SavedHistory Validate(SavedHistory? saved)
    {
        var pairs = ImmutableArray.CreateBuilder<RecentComparisonPair>();
        bool remember = saved?.Remember == true;
        if (remember)
        {
            foreach (var pair in saved!.Pairs ?? [])
            {
                if (Normalize(pair) is { } valid && !pairs.Any(p => SamePair(p, valid)))
                    pairs.Add(valid);
                if (pairs.Count == Limit)
                    break;
            }
        }
        return new SavedHistory(remember, pairs.ToArray());
    }

    public bool Remember { get; private set; }
    public ImmutableArray<RecentComparisonPair> Pairs { get; private set; }

    public void Reload()
    {
        if (_path is not null)
            Apply(Validate(LocalJsonFile.Load<SavedHistory>(_path)));
    }

    public bool TrySetRemember(bool remember, RecentComparisonPair? current = null)
    {
        return TryCommit(history => !remember ? new SavedHistory(false, [])
            : new SavedHistory(true, Normalize(current) is { } pair ? WithPair(history.Pairs!, pair) : history.Pairs));
    }

    public bool TryRecord(RecentComparisonPair pair)
    {
        if (!Remember || Normalize(pair) is not { } valid)
            return true;
        return TryCommit(history => history.Remember ? new SavedHistory(true, WithPair(history.Pairs!, valid)) : history);
    }

    public bool TryClear() => TryCommit(history => new SavedHistory(history.Remember, []));

    private static RecentComparisonPair[] WithPair(RecentComparisonPair[] pairs, RecentComparisonPair pair) =>
        pairs.Where(p => !SamePair(p, pair)).Prepend(pair).Take(Limit).ToArray();

    private bool TryCommit(Func<SavedHistory, SavedHistory> update)
    {
        if (_path is null)
        {
            Apply(update(new SavedHistory(Remember, Pairs.ToArray())));
            return true;
        }
        if (!LocalJsonFile.TryUpdate<SavedHistory>(_path, loaded => update(Validate(loaded)), out var saved))
            return false;
        Apply(saved!);
        return true;
    }

    private void Apply(SavedHistory history)
    {
        Remember = history.Remember;
        Pairs = (history.Pairs ?? []).ToImmutableArray();
    }

    private static bool SamePair(RecentComparisonPair a, RecentComparisonPair b) =>
        PathComparer.Equals(a.LeftPath, b.LeftPath) && PathComparer.Equals(a.RightPath, b.RightPath);

    private static RecentComparisonPair? Normalize(RecentComparisonPair? pair)
    {
        try
        {
            return pair is not null && Path.IsPathFullyQualified(pair.LeftPath) && Path.IsPathFullyQualified(pair.RightPath)
                ? new(Path.GetFullPath(pair.LeftPath), Path.GetFullPath(pair.RightPath)) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
        {
            return null;
        }
    }

    private sealed record SavedHistory(bool Remember, RecentComparisonPair[]? Pairs);
}
