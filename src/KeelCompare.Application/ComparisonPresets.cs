using System.Collections.Immutable;
using KeelCompare.Core;

namespace KeelCompare.Application;

public sealed record ComparisonPreset(string Name, ComparisonOptions Options);

/// <summary>Reusable named filter combinations, optionally backed by a local file.</summary>
public sealed class ComparisonPresets
{
    public const string CustomFilters = "Custom filters";
    public static ImmutableArray<ComparisonPreset> BuiltIn { get; } =
    [
        new("Exact comparison", new()),
        new("Ignore formatting", new(IgnoreBlankLines: true, IgnoreLineEndings: true, IgnoreAllWhitespace: true, NormalizeUnicode: true)),
        new("Ignore case and formatting", new(IgnoreCase: true, IgnoreBlankLines: true, IgnoreLineEndings: true,
            IgnoreAllWhitespace: true, NormalizeUnicode: true))
    ];

    private readonly string? _path;
    public ImmutableArray<ComparisonPreset> Custom { get; private set; }

    public ComparisonPresets(string? path = null)
    {
        _path = path;
        Custom = Validate(path is null ? null : LocalJsonFile.Load<ComparisonPreset[]>(path));
    }

    private static ImmutableArray<ComparisonPreset> Validate(ComparisonPreset[]? loaded) =>
        (loaded ?? [])
            .Where(p => p is not null && p.Options is not null && NameError(p.Name) is null)
            .Select(p => p with { Name = p.Name.Trim() })
            .DistinctBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();

    public static string? NameError(string? name)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 60 || name.Any(char.IsControl))
            return "Enter a preset name of 1–60 characters.";
        if (string.Equals(name, CustomFilters, StringComparison.OrdinalIgnoreCase) ||
            BuiltIn.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            return "Choose a name different from the built-in presets.";
        return null;
    }

    public bool TrySave(string name, ComparisonOptions options)
    {
        if (NameError(name) is { } error)
            throw new ArgumentException(error, nameof(name));
        ArgumentNullException.ThrowIfNull(options);
        name = name.Trim();
        var preset = new ComparisonPreset(name, options);
        return TryCommit(current => current.Where(p => !string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
            .Append(preset).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToImmutableArray());
    }

    public bool TryDelete(string name) => TryCommit(current => current
        .Where(p => !string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).ToImmutableArray());

    private bool TryCommit(Func<ImmutableArray<ComparisonPreset>, ImmutableArray<ComparisonPreset>> update)
    {
        if (_path is null)
        {
            Custom = update(Custom);
            return true;
        }
        if (!LocalJsonFile.TryUpdate<ComparisonPreset[]>(_path, loaded => update(Validate(loaded)).ToArray(), out var saved))
            return false;
        Custom = Validate(saved);
        return true;
    }
}
