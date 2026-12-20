using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class FileWorkspaceTests
{
    [Fact]
    public async Task PairLoadUpdatesBothAssociationsAndDirtyStateInOneComparison()
    {
        using var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        var version = new FileVersion(2, DateTime.UtcNow, "test");
        workspace.LoadFiles(new LoadedTextFile("left.txt", "a\n", TextFileEncoding.Utf8, version),
            new LoadedTextFile("right.txt", "b\r\n", TextFileEncoding.Utf16LittleEndian, version));
        await workspace.PendingComparison;
        Assert.Equal("left.txt", workspace.LeftDocument.Path);
        Assert.Equal("right.txt", workspace.RightDocument.Path);
        Assert.Equal("CRLF", workspace.RightDocument.LineEndings);
        Assert.Equal(TextFileEncoding.Utf16LittleEndian, workspace.RightDocument.Encoding);
        Assert.False(workspace.HasUnsavedChanges);
        Assert.Equal("a\n", workspace.Result!.Left);

        workspace.SetTexts("changed", workspace.Inputs.RightText);
        Assert.True(workspace.LeftDocument.IsDirty);
        Assert.False(workspace.RightDocument.IsDirty);
        workspace.SetTexts("a\n", workspace.Inputs.RightText);
        Assert.False(workspace.HasUnsavedChanges);
        await workspace.PendingComparison;
    }

    [Fact]
    public async Task SavingASnapshotAndSwappingContentsKeepFileDestinationsStable()
    {
        using var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero) { LiveComparison = false };
        var version = new FileVersion(2, DateTime.UtcNow, "test");
        workspace.SetTexts("draft", "right");
        workspace.MarkSaved(ComparisonSide.Left, "saved.txt", TextFileEncoding.Utf8Bom, version, "draft");
        Assert.False(workspace.LeftDocument.IsDirty);
        workspace.SetTexts("new draft", "right");
        workspace.MarkSaved(ComparisonSide.Left, "saved.txt", TextFileEncoding.Utf8Bom, version, "draft");
        Assert.True(workspace.LeftDocument.IsDirty);
        workspace.SwapTexts();
        Assert.Equal("saved.txt", workspace.LeftDocument.Path);
        Assert.Equal("right", workspace.Inputs.LeftText);
        Assert.Null(workspace.RightDocument.Path);
        await workspace.CompareNowAsync();
    }

    [Fact]
    public async Task OpeningTheSameTextStillUpdatesAssociationAndLoadGeneration()
    {
        using var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero);
        workspace.SetTexts("same", "");
        await workspace.PendingComparison;
        var result = workspace.Result;
        var version = new FileVersion(4, DateTime.UtcNow, "test");
        workspace.LoadFiles(new LoadedTextFile("same.txt", "same", TextFileEncoding.Utf8, version), null);
        Assert.Equal("same.txt", workspace.LeftDocument.Path);
        Assert.Equal(1, workspace.LeftDocument.LoadGeneration);
        Assert.False(workspace.LeftDocument.IsDirty);
        Assert.Same(result, workspace.Result);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OpeningEmptyFilesIsAComparisonRequest(bool live)
    {
        using var workspace = new WorkspaceViewModel(new TextComparer(), TimeSpan.Zero) { LiveComparison = live };
        var version = new FileVersion(0, DateTime.UtcNow, "test");
        workspace.LoadFiles(new LoadedTextFile("left.txt", "", TextFileEncoding.Utf8, version),
            new LoadedTextFile("right.txt", "", TextFileEncoding.Utf8, version));
        if (!live)
        {
            Assert.Equal(ComparisonActivity.NeedsComparison, workspace.Activity);
            await workspace.CompareNowAsync();
        }
        await workspace.PendingComparison;
        Assert.Equal(ComparisonStatus.Identical, workspace.Result!.Status);
    }
}
