using System.Text.Json;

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
    public ViewPreferences Load()
    {
        try
        {
            using var stream = File.OpenRead(path);
            return (JsonSerializer.Deserialize<ViewPreferences>(stream) ?? new()).Validated();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            return new();
        }
    }

    public bool TrySave(ViewPreferences preferences)
    {
        string? temporary = null;
        bool created = false;
        bool committed = false;
        try
        {
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath)!;
            temporary = Path.Combine(directory, $".preferences-{Guid.NewGuid():N}.tmp");
            Directory.CreateDirectory(directory);
            using (var stream = File.Open(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                created = true;
                JsonSerializer.Serialize(stream, preferences.Validated());
            }
            File.Move(temporary, fullPath, true);
            committed = true;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
        finally
        {
            try { if (created && !committed) File.Delete(temporary!); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
