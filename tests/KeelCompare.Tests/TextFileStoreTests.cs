using System.Text;
using KeelCompare.Application;
using Xunit;

namespace KeelCompare.Tests;

public sealed class TextFileStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"KeelCompareTests-{Guid.NewGuid():N}");

    public TextFileStoreTests() => Directory.CreateDirectory(_directory);

    [Theory]
    [InlineData(TextFileEncoding.Utf8)]
    [InlineData(TextFileEncoding.Utf8Bom)]
    [InlineData(TextFileEncoding.Utf16LittleEndian)]
    [InlineData(TextFileEncoding.Utf16BigEndian)]
    [InlineData(TextFileEncoding.Utf32LittleEndian)]
    [InlineData(TextFileEncoding.Utf32BigEndian)]
    public async Task RoundTripsEncodingBomAndExactText(TextFileEncoding encoding)
    {
        const string text = "\uFEFFalpha\r\n日本語\n👩🏽‍💻\rب\u0085word\u2028last ";
        // A BOM-less UTF-8 stream starting with a BOM is indistinguishable
        // from BOM-marked input, so use a non-leading FEFF in that case.
        string original = encoding == TextFileEncoding.Utf8 ? "x" + text : text;
        string path = FilePath("roundtrip.txt");
        var version = await TextFileStore.SaveAsync(path, original, encoding, false);
        var loaded = await TextFileStore.OpenAsync(path);
        Assert.Equal(original, loaded.Text);
        Assert.Equal(encoding, loaded.Encoding);
        Assert.Equal(version, loaded.Version);
        Assert.Equal("Mixed endings", TextFileEncodings.LineEndings(loaded.Text));
    }

    [Fact]
    public async Task EmptyBomFileIsRecognized()
    {
        string path = FilePath("empty.txt");
        await TextFileStore.SaveAsync(path, "", TextFileEncoding.Utf16BigEndian, false);
        Assert.Equal(new byte[] { 0xfe, 0xff }, await File.ReadAllBytesAsync(path));
        var loaded = await TextFileStore.OpenAsync(path);
        Assert.Empty(loaded.Text);
        Assert.Equal(TextFileEncoding.Utf16BigEndian, loaded.Encoding);
    }

    [Fact]
    public async Task SavingLeadingBomCharacterPreservesItWhenReopened()
    {
        string path = FilePath("leading.txt");
        const string text = "\uFEFFfirst character";
        await TextFileStore.SaveAsync(path, text, TextFileEncoding.Utf8, false);
        var loaded = await TextFileStore.OpenAsync(path);
        Assert.Equal(text, loaded.Text);
        Assert.Equal(TextFileEncoding.Utf8Bom, loaded.Encoding);
    }

    [Fact]
    public async Task RejectsBinaryMalformedUnicodeAndMissingFiles()
    {
        string path = FilePath("invalid.txt");
        await Assert.ThrowsAsync<FileNotFoundException>(() => TextFileStore.OpenAsync(path));
        await File.WriteAllBytesAsync(path, [0x61, 0, 0x62]);
        await Assert.ThrowsAsync<InvalidDataException>(() => TextFileStore.OpenAsync(path));
        await File.WriteAllBytesAsync(path, [0xff, 0xfe, 0x00, 0xd8]);
        await Assert.ThrowsAsync<InvalidDataException>(() => TextFileStore.OpenAsync(path));
        await File.WriteAllBytesAsync(path, [0xe2, 0x28, 0xa1]);
        await Assert.ThrowsAsync<InvalidDataException>(() => TextFileStore.OpenAsync(path));
    }

    [Fact]
    public async Task FailedCancelledAndUnconfirmedWritesPreserveExistingBytes()
    {
        string path = FilePath("existing.txt");
        await File.WriteAllTextAsync(path, "original");
        await Assert.ThrowsAsync<IOException>(() => TextFileStore.SaveAsync(path, "replacement", TextFileEncoding.Utf8, false));
        await Assert.ThrowsAsync<EncoderFallbackException>(() =>
            TextFileStore.SaveAsync(path, "\ud800", TextFileEncoding.Utf8, true));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            TextFileStore.SaveAsync(path, "a\0b", TextFileEncoding.Utf8, true));
        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TextFileStore.WriteAsync(path,
            TextFileEncoding.Utf8, true, null, async (writer, token) =>
            {
                await writer.WriteAsync("partial");
                cancellation.Cancel();
                token.ThrowIfCancellationRequested();
            }, cancellation.Token));
        Assert.Equal("original", await File.ReadAllTextAsync(path));
        Assert.Single(Directory.GetFiles(_directory));
    }

    [Fact]
    public async Task VersionGuardPreventsOverwritingExternalChangesUntilExplicitlyAllowed()
    {
        string path = FilePath("external.txt");
        var original = await TextFileStore.SaveAsync(path, "first", TextFileEncoding.Utf8, false);
        await File.WriteAllTextAsync(path, "external edit");
        await Assert.ThrowsAsync<FileVersionConflictException>(() =>
            TextFileStore.SaveAsync(path, "mine", TextFileEncoding.Utf8, true, original));
        Assert.Equal("external edit", await File.ReadAllTextAsync(path));
        await TextFileStore.SaveAsync(path, "mine", TextFileEncoding.Utf8, true);
        Assert.Equal("mine", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task VersionGuardDetectsSameLengthChangesWithRestoredTimestamp()
    {
        string path = FilePath("same-size.txt");
        var original = await TextFileStore.SaveAsync(path, "old", TextFileEncoding.Utf8, false);
        await File.WriteAllTextAsync(path, "new");
        File.SetLastWriteTimeUtc(path, original.LastWriteTimeUtc);
        var actual = (await FileVersion.ReadAsync(path))!.Value;
        Assert.Equal(original.Length, actual.Length);
        Assert.Equal(original.LastWriteTimeUtc, actual.LastWriteTimeUtc);
        Assert.NotEqual(original.Sha256, actual.Sha256);

        var conflict = await Assert.ThrowsAsync<FileVersionConflictException>(() =>
            TextFileStore.SaveAsync(path, "mine", TextFileEncoding.Utf8, true, original));
        Assert.Equal(actual, conflict.ActualVersion);
        Assert.Equal("new", await File.ReadAllTextAsync(path));
    }

    [Theory]
    [InlineData("", "No line endings")]
    [InlineData("a\r\nb\r\n", "CRLF")]
    [InlineData("a\nb", "LF")]
    [InlineData("a\rb", "CR")]
    [InlineData("a\u0085b", "NEL")]
    [InlineData("a\u2028b", "LS")]
    [InlineData("a\u2029b", "PS")]
    [InlineData("a\r\nb\n", "Mixed endings")]
    public void DetectsOriginalLineEndingStyles(string text, string expected) =>
        Assert.Equal(expected, TextFileEncodings.LineEndings(text));

    private string FilePath(string name) => Path.Combine(_directory, name);

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
