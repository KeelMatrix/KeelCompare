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
        var saved = path is null ? null : LocalJsonFile.Load<SavedHistory>(path);
        Remember = saved?.Remember == true;
        var pairs = ImmutableArray.CreateBuilder<RecentComparisonPair>();
        if (Remember)
        {
            foreach (var pair in saved!.Pairs ?? [])
            {
                if (Normalize(pair) is { } valid && !pairs.Any(p => SamePair(p, valid)))
                    pairs.Add(valid);
                if (pairs.Count == Limit)
                    break;
            }
        }
        Pairs = pairs.DrainToImmutable();
    }

    public bool Remember { get; private set; }
    public ImmutableArray<RecentComparisonPair> Pairs { get; private set; }

    public bool TrySetRemember(bool remember, RecentComparisonPair? current = null)
    {
        if (!remember)
            return TryCommit(false, []);
        return TryCommit(true, Normalize(current) is { } pair ? WithPair(pair) : Pairs);
    }

    public bool TryRecord(RecentComparisonPair pair)
    {
        if (!Remember || Normalize(pair) is not { } valid)
            return true;
        if (Pairs.Length > 0 && SamePair(Pairs[0], valid))
            return true;
        return TryCommit(true, WithPair(valid));
    }

    public bool TryClear() => TryCommit(Remember, []);

    private ImmutableArray<RecentComparisonPair> WithPair(RecentComparisonPair pair) =>
        Pairs.Where(p => !SamePair(p, pair)).Prepend(pair).Take(Limit).ToImmutableArray();

    private bool TryCommit(bool remember, ImmutableArray<RecentComparisonPair> pairs)
    {
        if (_path is not null && !LocalJsonFile.TrySave(_path, new SavedHistory(remember, pairs.ToArray())))
            return false;
        Remember = remember;
        Pairs = pairs;
        return true;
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
