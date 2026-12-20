using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public sealed class LocalWorkspacePreferencesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"KeelCompareLocal-{Guid.NewGuid():N}");

    public LocalWorkspacePreferencesTests() => Directory.CreateDirectory(_folder);

    [Fact]
    public void NamedPresetsSaveUpdateReloadAndDelete()
    {
        string path = Path.Combine(_folder, "presets.json");
        var presets = new ComparisonPresets(path);
        Assert.Empty(presets.Custom);
        Assert.NotNull(ComparisonPresets.NameError(" exact comparison "));
        Assert.NotNull(ComparisonPresets.NameError(" "));
        Assert.True(presets.TrySave("My preset", new(IgnoreAllWhitespace: true)));
        Assert.True(presets.TrySave("my preset", new(NormalizeUnicode: true)));
        var restored = new ComparisonPresets(path);
        var preset = Assert.Single(restored.Custom);
        Assert.Equal("my preset", preset.Name);
        Assert.Equal(new ComparisonOptions(NormalizeUnicode: true), preset.Options);
        Assert.True(restored.TryDelete("MY PRESET"));
        Assert.Empty(new ComparisonPresets(path).Custom);
        Assert.Equal(3, ComparisonPresets.BuiltIn.Length);
    }

    [Fact]
    public void RecentPairsAreOptInBoundedOrderedAndClearable()
    {
        string path = Path.Combine(_folder, "pairs.json");
        var history = new RecentPairs(path);
        var pair = Pair(0);
        Assert.False(history.Remember);
        Assert.True(history.TryRecord(pair));
        Assert.False(File.Exists(path));
        Assert.True(history.TrySetRemember(true, pair));
        for (int i = 1; i <= 12; i++)
            Assert.True(history.TryRecord(Pair(i)));
        Assert.Equal(RecentPairs.Limit, history.Pairs.Length);
        Assert.Equal(Pair(12), history.Pairs[0]);
        Assert.Equal(Pair(3), history.Pairs[^1]);
        Assert.True(history.TryRecord(Pair(5)));
        Assert.Equal(Pair(5), history.Pairs[0]);
        Assert.Single(history.Pairs.Where(p => p == Pair(5)));
        var reversed = new RecentComparisonPair(pair.RightPath, pair.LeftPath);
        Assert.True(history.TryRecord(reversed));
        var restored = new RecentPairs(path);
        Assert.Equal(reversed, restored.Pairs[0]);
        Assert.Equal(history.Pairs.ToArray(), restored.Pairs.ToArray());
        Assert.True(restored.TryClear());
        Assert.Empty(new RecentPairs(path).Pairs);
        Assert.True(restored.TryRecord(pair));
        Assert.True(restored.TrySetRemember(false));
        var disabled = new RecentPairs(path);
        Assert.False(disabled.Remember);
        Assert.Empty(disabled.Pairs);
        Assert.DoesNotContain(pair.LeftPath, File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void FailedOrCorruptPersistenceLeavesValidInMemoryState()
    {
        string path = Path.Combine(_folder, "invalid.json");
        File.WriteAllText(path, "{");
        Assert.Empty(new ComparisonPresets(path).Custom);
        Assert.False(new RecentPairs(path).Remember);
        var presets = new ComparisonPresets(_folder);
        Assert.False(presets.TrySave("new", new(IgnoreCase: true)));
        Assert.Empty(presets.Custom);
        var history = new RecentPairs(_folder);
        Assert.False(history.TrySetRemember(true, Pair(0)));
        Assert.False(history.Remember);
    }

    [Fact]
    public void ConcurrentInstancesPreservePresetsAndRespectDisabledHistory()
    {
        string presetsPath = Path.Combine(_folder, "presets.json");
        var first = new ComparisonPresets(presetsPath);
        var second = new ComparisonPresets(presetsPath);
        Assert.True(first.TrySave("First", new(IgnoreCase: true)));
        Assert.True(second.TrySave("Second", new(NormalizeUnicode: true)));
        Assert.Equal(2, new ComparisonPresets(presetsPath).Custom.Length);
        Assert.True(first.TryDelete("First"));
        Assert.Equal("Second", Assert.Single(new ComparisonPresets(presetsPath).Custom).Name);

        string pairsPath = Path.Combine(_folder, "pairs.json");
        var history = new RecentPairs(pairsPath);
        Assert.True(history.TrySetRemember(true, Pair(0)));
        var other = new RecentPairs(pairsPath);
        Assert.True(history.TrySetRemember(false));
        Assert.True(other.TryRecord(Pair(1)));
        Assert.False(other.Remember);
        Assert.Empty(other.Pairs);
        Assert.Empty(new RecentPairs(pairsPath).Pairs);
    }

    private RecentComparisonPair Pair(int i) =>
        new(Path.Combine(_folder, $"left-{i}.txt"), Path.Combine(_folder, $"right-{i}.txt"));

    public void Dispose() => Directory.Delete(_folder, true);
}
