using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public sealed class WorkspaceFilesTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"KeelCompareWorkflow-{Guid.NewGuid():N}");

    public WorkspaceFilesTests() => Directory.CreateDirectory(_folder);

    [Fact]
    public async Task CancelledOpenAndFailedPairReadLeaveBothDraftsUntouched()
    {
        using var workspace = Workspace();
        workspace.SetTexts("left draft", "right draft");
        var interaction = new Interaction();
        var files = new WorkspaceFiles(workspace, interaction);
        Assert.False(await files.OpenAsync(ComparisonSide.Left));
        string valid = await Create("valid.txt", "one");
        interaction.OpenPaths = [valid, Path.Combine(_folder, "missing.txt")];
        Assert.False(await files.OpenPairAsync());
        Assert.Single(interaction.Errors);
        Assert.Equal("left draft", workspace.Inputs.LeftText);
        Assert.Equal("right draft", workspace.Inputs.RightText);
        Assert.Equal(0, interaction.UnsavedPrompts);
        Assert.False(files.IsBusy);
    }

    [Fact]
    public async Task TwoFileDropUsesGivenOrderAfterDiscardApproval()
    {
        using var workspace = Workspace();
        workspace.SetTexts("draft", "");
        var interaction = new Interaction { Unsaved = UnsavedDecision.Cancel };
        var files = new WorkspaceFiles(workspace, interaction);
        string left = await Create("left.txt", "left");
        string right = await Create("right.txt", "right\r\n");
        Assert.False(await files.DropAsync([left, right], ComparisonSide.Right));
        Assert.Equal("draft", workspace.Inputs.LeftText);
        interaction.Unsaved = UnsavedDecision.Discard;
        Assert.True(await files.DropAsync([left, right], ComparisonSide.Right));
        Assert.Equal(left, workspace.LeftDocument.Path);
        Assert.Equal(right, workspace.RightDocument.Path);
        Assert.False(workspace.HasUnsavedChanges);
    }

    [Fact]
    public async Task ReopeningRecentPairUsesAtomicReadAndUnsavedPrompts()
    {
        using var workspace = Workspace();
        string left = await Create("recent-left.txt", "left");
        string right = await Create("recent-right.txt", "right");
        var pair = new RecentComparisonPair(left, right);
        var interaction = new Interaction { Unsaved = UnsavedDecision.Cancel };
        var files = new WorkspaceFiles(workspace, interaction);
        var accessed = new List<RecentComparisonPair>();
        files.PairAccessed += accessed.Add;
        workspace.SetTexts("draft", "");
        Assert.False(await files.ReopenPairAsync(pair));
        Assert.Empty(accessed);
        Assert.Equal("draft", workspace.Inputs.LeftText);
        interaction.Unsaved = UnsavedDecision.Discard;
        Assert.True(await files.ReopenPairAsync(pair));
        Assert.Equal(pair, Assert.Single(accessed));
        File.Delete(right);
        Assert.False(await files.ReopenPairAsync(pair));
        Assert.Single(accessed);
        Assert.Equal("right", workspace.Inputs.RightText);
    }

    [Fact]
    public async Task SaveAsRequiresOverwriteApprovalAndSaveDetectsExternalChanges()
    {
        using var workspace = Workspace();
        workspace.SetTexts("mine", "");
        string path = await Create("target.txt", "existing");
        var interaction = new Interaction { SavePath = path };
        var files = new WorkspaceFiles(workspace, interaction);
        Assert.False(await files.SaveAsync(ComparisonSide.Left));
        Assert.Equal("existing", await File.ReadAllTextAsync(path));
        Assert.True(workspace.LeftDocument.IsDirty);

        interaction.Overwrite = true;
        Assert.True(await files.SaveAsync(ComparisonSide.Left));
        Assert.Equal("mine", await File.ReadAllTextAsync(path));
        Assert.False(workspace.LeftDocument.IsDirty);
        await File.WriteAllTextAsync(path, "external change");
        workspace.SetTexts("second", "");
        interaction.Overwrite = false;
        Assert.False(await files.SaveAsync(ComparisonSide.Left));
        Assert.Equal("external change", await File.ReadAllTextAsync(path));
        Assert.True(interaction.ExternalPrompt);
        Assert.True(workspace.LeftDocument.IsDirty);
    }

    [Fact]
    public async Task RestoredDraftChecksExternalChangesAndRetainsTheSavedBaseline()
    {
        using var original = Workspace();
        string path = await Create("left.txt", "saved text");
        original.LoadFiles(await TextFileStore.OpenAsync(path), null);
        original.SetTexts("draft", "second");
        var snapshot = original.CaptureDraft();
        await File.WriteAllTextAsync(path, "another edit");
        using var restored = Workspace();
        restored.RestoreDraft(snapshot);
        var interaction = new Interaction { Overwrite = false };
        var files = new WorkspaceFiles(restored, interaction);
        Assert.False(await files.SaveAllAsync());
        Assert.True(interaction.ExternalPrompt);
        Assert.Equal("another edit", await File.ReadAllTextAsync(path));
        Assert.Equal(snapshot, restored.CaptureDraft());
        restored.SetTexts("saved text", "second");
        Assert.False(restored.LeftDocument.IsDirty);
        Assert.True(restored.RightDocument.IsDirty);
    }

    [Fact]
    public async Task CancelledSaveDuringReplacementDoesNotDiscardTheDraft()
    {
        using var workspace = Workspace();
        workspace.SetTexts("draft", "");
        string path = await Create("new.txt", "file");
        var interaction = new Interaction { OpenPaths = [path], Unsaved = UnsavedDecision.Save };
        var files = new WorkspaceFiles(workspace, interaction);
        Assert.False(await files.OpenAsync(ComparisonSide.Left));
        Assert.Equal("draft", workspace.Inputs.LeftText);
        Assert.True(workspace.LeftDocument.IsDirty);
        Assert.False(await files.SaveAllAsync());
        interaction.SavePath = Path.Combine(Path.GetDirectoryName(path)!, "saved.txt");
        Assert.True(await files.SaveAllAsync());
        Assert.Equal("draft", await File.ReadAllTextAsync(interaction.SavePath));
        Assert.False(workspace.HasUnsavedChanges);
    }

    [Fact]
    public async Task ReopeningPairAfterSavingOnePaneReadsTheSavedContentsInBoth()
    {
        using var workspace = Workspace();
        string path = await Create("reopen.txt", "old");
        workspace.LoadFiles(await TextFileStore.OpenAsync(path), null);
        workspace.SetTexts("new draft", "");
        var interaction = new Interaction { OpenPaths = [path, path], Unsaved = UnsavedDecision.Save };
        var files = new WorkspaceFiles(workspace, interaction);

        Assert.True(await files.OpenPairAsync());
        Assert.Equal("new draft", await File.ReadAllTextAsync(path));
        Assert.Equal("new draft", workspace.Inputs.LeftText);
        Assert.Equal("new draft", workspace.Inputs.RightText);
        Assert.Equal(workspace.LeftDocument.Version, workspace.RightDocument.Version);
        Assert.False(workspace.HasUnsavedChanges);
    }

    [Fact]
    public async Task ConfirmingAnExternalEditDoesNotApproveSubsequentExternalEdits()
    {
        using var workspace = Workspace();
        string path = await Create("conflict.txt", "original");
        workspace.LoadFiles(await TextFileStore.OpenAsync(path), null);
        workspace.SetTexts("my draft", "");
        await File.WriteAllTextAsync(path, "external one");
        int prompts = 0;
        var interaction = new Interaction
        {
            OnOverwrite = (_, external) =>
            {
                Assert.True(external);
                if (++prompts != 1) return false;
                File.WriteAllText(path, "external two");
                return true;
            }
        };
        var files = new WorkspaceFiles(workspace, interaction);
        Assert.False(await files.SaveAsync(ComparisonSide.Left));
        Assert.Equal(2, prompts);
        Assert.Equal("external two", await File.ReadAllTextAsync(path));
        Assert.True(workspace.LeftDocument.IsDirty);
    }

    [Fact]
    public async Task SaveReportsTheEncodingActuallyWrittenAndRejectsUnreopenableText()
    {
        using var workspace = Workspace();
        workspace.SetTexts("\uFEFFvisible", "");
        string path = Path.Combine(_folder, "unicode.txt");
        var interaction = new Interaction { SavePath = path };
        var files = new WorkspaceFiles(workspace, interaction);
        Assert.True(await files.SaveAsync(ComparisonSide.Left));
        Assert.Equal(TextFileEncoding.Utf8Bom, workspace.LeftDocument.Encoding);
        Assert.False(workspace.LeftDocument.IsDirty);
        workspace.SetTexts("contains\0null", "");
        Assert.False(await files.SaveAsync(ComparisonSide.Left));
        Assert.True(workspace.LeftDocument.IsDirty);
        Assert.Single(interaction.Errors);
        Assert.Equal("\uFEFFvisible", (await TextFileStore.OpenAsync(path)).Text);
    }

    [Fact]
    public async Task ExportAndClipboardSummaryUseTheCurrentComparison()
    {
        using var workspace = Workspace();
        workspace.SetTexts("old <tag>", "new & text");
        string path = Path.Combine(_folder, "report.html");
        var interaction = new Interaction { SavePath = path };
        var files = new WorkspaceFiles(workspace, interaction);
        Assert.True(await files.ExportAsync(true));
        Assert.Contains("&lt;tag&gt;", await File.ReadAllTextAsync(path));
        Assert.True(await files.CopySummaryAsync());
        Assert.Contains("old <tag>", interaction.Clipboard);
        Assert.Contains("new & text", interaction.Clipboard);
    }

    private static WorkspaceViewModel Workspace() =>
        new(new TextComparer(), TimeSpan.Zero) { LiveComparison = false };

    private async Task<string> Create(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        await File.WriteAllTextAsync(path, text);
        return path;
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private sealed class Interaction : IFileInteraction
    {
        public string[]? OpenPaths { get; set; }
        public string? SavePath { get; set; }
        public UnsavedDecision Unsaved { get; set; }
        public bool Overwrite { get; set; }
        public Func<string, bool, bool>? OnOverwrite { get; set; }
        public bool ExternalPrompt { get; private set; }
        public int UnsavedPrompts { get; private set; }
        public List<string> Errors { get; } = [];
        public string Clipboard { get; private set; } = string.Empty;
        public string[]? ChooseOpenFiles(bool pair) => OpenPaths;
        public string? ChooseSavePath(string suggestedPath, FileSaveKind kind) => SavePath;
        public CloseDecision ConfirmClose(PaneDocumentInfo left, PaneDocumentInfo right) => throw new NotSupportedException();
        public UnsavedDecision ConfirmUnsaved(PaneDocumentInfo document, ComparisonSide side)
        {
            UnsavedPrompts++;
            return Unsaved;
        }
        public bool ConfirmOverwrite(string path, bool changedExternally)
        {
            ExternalPrompt |= changedExternally;
            return OnOverwrite?.Invoke(path, changedExternally) ?? Overwrite;
        }
        public void ShowError(string message) => Errors.Add(message);
        public void CopyText(string text) => Clipboard = text;
    }
}
