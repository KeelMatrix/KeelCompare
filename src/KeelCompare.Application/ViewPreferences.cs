namespace KeelCompare.Application;

public sealed record ViewPreferences
{
    public const int MinimumZoom = 70;
    public const int MaximumZoom = 200;
    public bool DarkMode { get; init; }
    public bool WordWrap { get; init; }
    public bool ShowWhitespace { get; init; }
    public int ZoomPercent { get; init; } = 100;
    public bool LinkScrolling { get; init; } = true;
    public bool KeepDraftsOnClose { get; init; }
    public bool ChangesOnly { get; init; }
    public InlineDetailLevel DetailLevel { get; init; } = InlineDetailLevel.Words;

    internal ViewPreferences Validated() => this with
    {
        ZoomPercent = Math.Clamp(ZoomPercent, MinimumZoom, MaximumZoom),
        DetailLevel = Enum.IsDefined(DetailLevel) ? DetailLevel : InlineDetailLevel.Words
    };
}

/// <summary>Persists display settings only, independently of workspace documents.</summary>
public sealed class ViewPreferencesStore(string path)
{
    public ViewPreferences Load() => (LocalJsonFile.Load<ViewPreferences>(path) ?? new()).Validated();

    public bool TrySave(ViewPreferences preferences) => LocalJsonFile.TrySave(path, preferences.Validated());
}
