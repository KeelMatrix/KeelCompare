using System.Buffers;
using System.Security.Cryptography;
using System.Text;

namespace KeelCompare.Application;

public enum TextFileEncoding
{
    Utf8,
    Utf8Bom,
    Utf16LittleEndian,
    Utf16BigEndian,
    Utf32LittleEndian,
    Utf32BigEndian
}

public static class TextFileEncodings
{
    public static string DisplayName(this TextFileEncoding encoding) => encoding switch
    {
        TextFileEncoding.Utf8 => "UTF-8",
        TextFileEncoding.Utf8Bom => "UTF-8 BOM",
        TextFileEncoding.Utf16LittleEndian => "UTF-16 LE BOM",
        TextFileEncoding.Utf16BigEndian => "UTF-16 BE BOM",
        TextFileEncoding.Utf32LittleEndian => "UTF-32 LE BOM",
        TextFileEncoding.Utf32BigEndian => "UTF-32 BE BOM",
        _ => throw new ArgumentOutOfRangeException(nameof(encoding))
    };

    internal static Encoding Strict(this TextFileEncoding encoding, bool emitBom) => encoding switch
    {
        TextFileEncoding.Utf8 => new UTF8Encoding(false, true),
        TextFileEncoding.Utf8Bom => new UTF8Encoding(emitBom, true),
        TextFileEncoding.Utf16LittleEndian => new UnicodeEncoding(false, emitBom, true),
        TextFileEncoding.Utf16BigEndian => new UnicodeEncoding(true, emitBom, true),
        TextFileEncoding.Utf32LittleEndian => new UTF32Encoding(false, emitBom, true),
        TextFileEncoding.Utf32BigEndian => new UTF32Encoding(true, emitBom, true),
        _ => throw new ArgumentOutOfRangeException(nameof(encoding))
    };

    // A leading U+FEFF in BOM-less UTF-8 is indistinguishable from a BOM
    // on re-open. Emit an actual BOM first to preserve that source character.
    internal static TextFileEncoding ForSaving(this TextFileEncoding encoding, string text) =>
        encoding == TextFileEncoding.Utf8 && text.StartsWith('\uFEFF') ? TextFileEncoding.Utf8Bom : encoding;

    private static readonly SearchValues<char> Breaks = SearchValues.Create("\r\n\u0085\u2028\u2029");

    public static string LineEndings(string text)
    {
        string? style = null;
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            int index = remaining.IndexOfAny(Breaks);
            if (index < 0)
                break;
            bool crlf = remaining[index] == '\r' && index + 1 < remaining.Length && remaining[index + 1] == '\n';
            string next = crlf ? "CRLF" : remaining[index] switch
            {
                '\r' => "CR", '\n' => "LF", '\u0085' => "NEL", '\u2028' => "LS", _ => "PS"
            };
            if (style is not null && style != next)
                return "Mixed endings";
            style = next;
            remaining = remaining[(index + (crlf ? 2 : 1))..];
        }
        return style ?? "No line endings";
    }
}

public readonly record struct FileVersion(long Length, DateTime LastWriteTimeUtc, string Sha256)
{
    internal static (long Length, DateTime LastWriteTimeUtc) Stamp(FileStream stream) =>
        (stream.Length, File.GetLastWriteTimeUtc(stream.SafeFileHandle));

    internal static bool MatchesPathStamp(string path, (long Length, DateTime LastWriteTimeUtc) stamp)
    {
        var info = new FileInfo(path);
        return info.Exists && info.Length == stamp.Length && info.LastWriteTimeUtc == stamp.LastWriteTimeUtc;
    }

    internal static FileVersion FromHash((long Length, DateTime LastWriteTimeUtc) stamp, byte[] hash) =>
        new(stamp.Length, stamp.LastWriteTimeUtc, Convert.ToHexString(hash));

    public static async Task<FileVersion?> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 16 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
            var stamp = Stamp(stream);
            byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            if (Stamp(stream) != stamp || !MatchesPathStamp(path, stamp))
                throw new IOException($"The file changed while checking its contents: {path}");
            return FromHash(stamp, hash);
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }
}

public sealed record LoadedTextFile(string Path, string Text, TextFileEncoding Encoding, FileVersion Version);

public sealed class FileVersionConflictException(string path, FileVersion? actualVersion = null)
    : IOException($"The file changed on disk since it was opened or saved: {path}")
{
    public FileVersion? ActualVersion { get; } = actualVersion;
}

/// <summary>Strict Unicode text I/O, preserving BOM choice and original line terminators.</summary>
public static class TextFileStore
{
    public static async Task<LoadedTextFile> OpenAsync(string path, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string fullPath = Path.GetFullPath(path);
        await using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 16 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var stamp = FileVersion.Stamp(stream);
        byte[] prefix = new byte[(int)Math.Min(4, stream.Length)];
        await stream.ReadExactlyAsync(prefix, cancellationToken).ConfigureAwait(false);
        var (encoding, bomLength) = Detect(prefix);
        stream.Position = 0;
        using var hash = SHA256.Create();
        string text;
        try
        {
            // Hash the same bytes passed to the strict decoder, including any BOM.
            using var hashingStream = new CryptoStream(stream, hash, CryptoStreamMode.Read, leaveOpen: true);
            await hashingStream.ReadExactlyAsync(prefix.AsMemory(0, bomLength), cancellationToken).ConfigureAwait(false);
            using var reader = new StreamReader(hashingStream, encoding.Strict(false), detectEncodingFromByteOrderMarks: false,
                bufferSize: 16 * 1024, leaveOpen: true);
            text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DecoderFallbackException ex)
        {
            throw new InvalidDataException("Unsupported text encoding or invalid Unicode. Use UTF-8 or BOM-marked UTF-16/UTF-32.", ex);
        }

        if (text.AsSpan().Contains('\0'))
            throw new InvalidDataException("The file contains null characters and may be binary.");
        if (FileVersion.Stamp(stream) != stamp || !FileVersion.MatchesPathStamp(fullPath, stamp))
            throw new FileVersionConflictException(fullPath);

        return new LoadedTextFile(fullPath, text, encoding, FileVersion.FromHash(stamp, hash.Hash!));
    }

    public static Task<FileVersion> SaveAsync(string path, string text, TextFileEncoding encoding, bool overwrite,
        FileVersion? expectedVersion = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        cancellationToken.ThrowIfCancellationRequested();
        if (text.AsSpan().Contains('\0'))
            throw new InvalidDataException("The text contains null characters and cannot be saved as a text file.");
        return WriteAsync(path, encoding.ForSaving(text), overwrite, expectedVersion,
            (writer, token) => writer.WriteAsync(text.AsMemory(), token), cancellationToken);
    }

    /// <summary>Writes to a temporary file in the destination directory before committing the replacement.</summary>
    public static async Task<FileVersion> WriteAsync(string path, TextFileEncoding encoding, bool overwrite,
        FileVersion? expectedVersion, Func<TextWriter, CancellationToken, Task> write,
        CancellationToken cancellationToken = default)
    {
        string fullPath = Path.GetFullPath(path);
        string temporary = Path.Combine(Path.GetDirectoryName(fullPath)!, $".keelcompare-{Guid.NewGuid():N}.tmp");
        cancellationToken.ThrowIfCancellationRequested();
        bool created = false;
        bool committed = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 16 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                created = true;
                await using var writer = new StreamWriter(stream, encoding.Strict(true), 16 * 1024, leaveOpen: true);
                await write(writer, cancellationToken).ConfigureAwait(false);
                await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            var written = await FileVersion.ReadAsync(temporary, cancellationToken).ConfigureAwait(false)
                ?? throw new IOException("Could not inspect the temporary file.");
            if (expectedVersion.HasValue)
            {
                var actual = await FileVersion.ReadAsync(fullPath, cancellationToken).ConfigureAwait(false);
                if (actual != expectedVersion)
                    throw new FileVersionConflictException(fullPath, actual);
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, fullPath, overwrite);
            committed = true;
            // Keep the fingerprint of our own write. An external writer may
            // change the destination again immediately after the replacement.
            return written;
        }
        finally
        {
            if (created && !committed)
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static (TextFileEncoding Encoding, int BomLength) Detect(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith<byte>([0xff, 0xfe, 0, 0])) return (TextFileEncoding.Utf32LittleEndian, 4);
        if (bytes.StartsWith<byte>([0, 0, 0xfe, 0xff])) return (TextFileEncoding.Utf32BigEndian, 4);
        if (bytes.StartsWith<byte>([0xef, 0xbb, 0xbf])) return (TextFileEncoding.Utf8Bom, 3);
        if (bytes.StartsWith<byte>([0xff, 0xfe])) return (TextFileEncoding.Utf16LittleEndian, 2);
        if (bytes.StartsWith<byte>([0xfe, 0xff])) return (TextFileEncoding.Utf16BigEndian, 2);
        return (TextFileEncoding.Utf8, 0);
    }
}
