using System.Text.Json;

namespace KeelCompare.Application;

internal static class LocalJsonFile
{
    public static T? Load<T>(string path) where T : class
    {
        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize<T>(stream);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public static bool TrySave<T>(string path, T settings)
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
                JsonSerializer.Serialize(stream, settings);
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

    /// <summary>Serializes a read-modify-write operation across app instances.</summary>
    public static bool TryUpdate<T>(string path, Func<T?, T> update, out T? saved) where T : class
    {
        saved = null;
        try
        {
            string fullPath = Path.GetFullPath(path);
            if (Directory.Exists(fullPath))
                return false;
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            // The empty sidecar is intentionally retained so every instance
            // acquires the same exclusive lock even during atomic replacement.
            using var guard = File.Open(fullPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            T value = update(Load<T>(fullPath));
            if (!TrySave(fullPath, value))
                return false;
            saved = value;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}
