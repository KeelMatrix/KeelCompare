using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KeelCompare.Application;

namespace KeelCompare.Windows;

/// <summary>One encrypted, single-use snapshot per closed window.</summary>
internal sealed class DraftStore(string directory)
{
    private static readonly byte[] Purpose = "KeelMatrix.KeelCompare.Draft.v1"u8.ToArray();

    public void Save(WorkspaceDraft draft)
    {
        // JSON would silently substitute replacement characters for malformed UTF-16.
        var strict = new UnicodeEncoding(false, false, true);
        strict.GetByteCount(draft.Inputs.LeftText);
        strict.GetByteCount(draft.Inputs.RightText);
        byte[] content = JsonSerializer.SerializeToUtf8Bytes(draft);
        byte[] encrypted;
        try
        {
            encrypted = ProtectedData.Protect(content, Purpose, DataProtectionScope.CurrentUser);
        }
        finally { CryptographicOperations.ZeroMemory(content); }

        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, $"{Guid.NewGuid():N}.draft");
        string temporary = path + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(encrypted);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, path);
        }
        finally { File.Delete(temporary); }
    }

    public bool Restore(WorkspaceViewModel workspace)
    {
        if (!Directory.Exists(directory))
            return false;

        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*.draft").OrderByDescending(f => f.LastWriteTimeUtc))
        {
            // Deny concurrent readers until this instance has restored both panes.
            using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.Delete);
            byte[] encrypted = new byte[checked((int)stream.Length)];
            stream.ReadExactly(encrypted);
            byte[] content = ProtectedData.Unprotect(encrypted, Purpose, DataProtectionScope.CurrentUser);
            try
            {
                var draft = JsonSerializer.Deserialize<WorkspaceDraft>(content);
                if (draft?.Inputs is not { LeftText: not null, RightText: not null, Options: not null })
                    throw new InvalidDataException("Incomplete draft.");
                workspace.RestoreDraft(draft);
            }
            finally { CryptographicOperations.ZeroMemory(content); }
            file.Delete();
            return true;
        }
        return false;
    }

    public static bool IsStorageError(Exception ex) => ex is IOException or UnauthorizedAccessException
        or CryptographicException or JsonException or ArgumentException or InvalidDataException
        or NotSupportedException or OverflowException;
}
