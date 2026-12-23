namespace KeelCompare.Application;

public enum UnsavedDecision { Save, Discard, Cancel }
public enum CloseDecision { Cancel, SaveAll, DiscardAll, KeepDrafts, AlwaysKeepDrafts }
public enum FileSaveKind { Text, HtmlReport, TextReport }

/// <summary>Platform dialogs and clipboard access used by the portable file workflow.</summary>
public interface IFileInteraction
{
    string[]? ChooseOpenFiles(bool pair);
    string? ChooseSavePath(string suggestedPath, FileSaveKind kind);
    UnsavedDecision ConfirmUnsaved(PaneDocumentInfo document, ComparisonSide side);
    CloseDecision ConfirmClose(PaneDocumentInfo left, PaneDocumentInfo right);
    bool ConfirmOverwrite(string path, bool changedExternally);
    void ShowError(string message);
    void CopyText(string text);
}

public sealed class WorkspaceFiles
{
    private readonly WorkspaceViewModel _workspace;
    private readonly IFileInteraction _interaction;
    private CancellationTokenSource? _operation;
    private bool _preparingReport;

    public WorkspaceFiles(WorkspaceViewModel workspace, IFileInteraction interaction)
    {
        _workspace = workspace;
        _interaction = interaction;
    }

    public event EventHandler? Changed;
    public event Action<RecentComparisonPair>? PairAccessed;
    public bool IsBusy => _operation is not null;
    public string StatusText { get; private set; } = string.Empty;

    public Task<bool> OpenAsync(ComparisonSide side) => RunAsync("Opening text…", async token =>
    {
        var paths = _interaction.ChooseOpenFiles(false);
        if (paths is not { Length: 1 })
            return false;
        return await OpenPathsAsync(side == ComparisonSide.Left ? paths[0] : null,
            side == ComparisonSide.Right ? paths[0] : null, token);
    });

    public Task<bool> OpenPairAsync() => RunAsync("Opening two texts…", async token =>
    {
        var paths = _interaction.ChooseOpenFiles(true);
        if (paths is null)
            return false;
        if (paths.Length != 2)
            throw new InvalidDataException("Select exactly two text files for Open pair.");
        return await OpenPathsAsync(paths[0], paths[1], token);
    });

    public Task<bool> ReopenPairAsync(RecentComparisonPair pair) =>
        RunAsync("Opening recent pair…", token => OpenPathsAsync(pair.LeftPath, pair.RightPath, token));

    public Task<bool> DropAsync(string[] paths, ComparisonSide side) => RunAsync("Opening dropped files…", token =>
        paths.Length switch
        {
            1 => OpenPathsAsync(side == ComparisonSide.Left ? paths[0] : null,
                side == ComparisonSide.Right ? paths[0] : null, token),
            2 => OpenPathsAsync(paths[0], paths[1], token),
            _ => throw new InvalidDataException("Drop one text file into a pane, or two files to fill both panes.")
        });

    private async Task<bool> OpenPathsAsync(string? leftPath, string? rightPath, CancellationToken token)
    {
        // Read both before changing either pane. Failed reads leave the workspace intact.
        var left = leftPath is null ? null : await TextFileStore.OpenAsync(leftPath, token);
        var right = rightPath is null ? null : await TextFileStore.OpenAsync(rightPath, token);
        bool replacingDirty = (left is not null && _workspace.LeftDocument.IsDirty) ||
            (right is not null && _workspace.RightDocument.IsDirty);
        if (left is not null && !await ConfirmDiscardAsync(ComparisonSide.Left, token))
            return false;
        if (right is not null && !await ConfirmDiscardAsync(ComparisonSide.Right, token))
            return false;

        // A Save decision may have updated either requested path, or the files
        // may have changed while the user was deciding. Read the current bytes.
        if (replacingDirty)
        {
            left = left is null ? null : await TextFileStore.OpenAsync(left.Path, token);
            right = right is null ? null : await TextFileStore.OpenAsync(right.Path, token);
        }
        token.ThrowIfCancellationRequested();
        _workspace.LoadFiles(left, right);
        StatusText = left is not null && right is not null ? "Opened both files"
            : $"Opened {Path.GetFileName((left ?? right)!.Path)}";
        NotifyPairAccessed();
        return true;
    }

    public Task<bool> SaveAsync(ComparisonSide side, bool saveAs = false) =>
        RunAsync("Saving text…", async token =>
        {
            bool saved = await SaveCoreAsync(side, saveAs, token);
            if (saved)
                NotifyPairAccessed();
            return saved;
        });

    private void NotifyPairAccessed()
    {
        if (_workspace.LeftDocument.Path is { } left && _workspace.RightDocument.Path is { } right)
            PairAccessed?.Invoke(new RecentComparisonPair(left, right));
    }

    private async Task<bool> SaveCoreAsync(ComparisonSide side, bool saveAs, CancellationToken token)
    {
        var document = _workspace.GetDocument(side);
        string snapshot = _workspace.GetText(side);
        var encoding = document.Encoding.ForSaving(snapshot);
        string? path = document.Path;
        bool choosePath = saveAs || path is null;
        if (choosePath)
        {
            string suggested = path ?? (side == ComparisonSide.Left ? "left.txt" : "right.txt");
            path = _interaction.ChooseSavePath(suggested, FileSaveKind.Text);
            if (path is null)
                return false;
        }
        path = Path.GetFullPath(path!);

        FileVersion? expected = choosePath ? await FileVersion.ReadAsync(path, token) : document.Version;
        if (choosePath && expected.HasValue && !_interaction.ConfirmOverwrite(path, false))
            return false;

        if (await WriteWithConfirmationAsync(path, expected,
            (overwrite, expectedVersion) => TextFileStore.SaveAsync(path, snapshot, encoding, overwrite, expectedVersion, token), token) is not { } version)
            return false;
        _workspace.MarkSaved(side, path, encoding, version, snapshot);
        StatusText = $"Saved {Path.GetFileName(path)}";
        return true;
    }

    public Task<bool> SaveAllAsync() => RunAsync("Saving changes…", async token =>
    {
        foreach (var side in new[] { ComparisonSide.Left, ComparisonSide.Right })
        {
            if (_workspace.GetDocument(side).IsDirty && !await SaveCoreAsync(side, false, token))
                return false;
        }
        token.ThrowIfCancellationRequested();
        if (!_workspace.HasUnsavedChanges)
            NotifyPairAccessed();
        return !_workspace.HasUnsavedChanges;
    });

    private async Task<bool> ConfirmDiscardAsync(ComparisonSide side, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var document = _workspace.GetDocument(side);
        if (!document.IsDirty)
            return true;

        return _interaction.ConfirmUnsaved(document, side) switch
        {
            UnsavedDecision.Discard => true,
            UnsavedDecision.Save => await SaveCoreAsync(side, false, token),
            _ => false
        };
    }

    public Task<bool> CopySummaryAsync() => RunAsync("Preparing comparison summary…", async token =>
    {
        var alignment = await CurrentAlignmentAsync(token);
        var (left, right) = ReportNames();
        string summary = await Task.Run(() => ComparisonReport.Summary(alignment, left, right, token), token);
        token.ThrowIfCancellationRequested();
        _interaction.CopyText(summary);
        StatusText = "Copied comparison summary";
        return true;
    });

    public Task<bool> ExportAsync(bool html) => RunAsync("Preparing export…", async token =>
    {
        string? path = _interaction.ChooseSavePath(html ? "KeelCompare-report.html" : "KeelCompare-report.txt",
            html ? FileSaveKind.HtmlReport : FileSaveKind.TextReport);
        if (path is null)
            return false;
        path = Path.GetFullPath(path);
        var expected = await FileVersion.ReadAsync(path, token);
        if (expected.HasValue && !_interaction.ConfirmOverwrite(path, false))
            return false;

        var alignment = await CurrentAlignmentAsync(token);
        var (left, right) = ReportNames();
        Task Write(TextWriter writer, CancellationToken ct) => Task.Run(() =>
        {
            if (html)
                ComparisonReport.WriteHtml(writer, alignment, left, right, ct);
            else
                ComparisonReport.WriteSummary(writer, alignment, left, right, ct);
        }, ct);

        if (await WriteWithConfirmationAsync(path, expected,
            (overwrite, version) => TextFileStore.WriteAsync(path, TextFileEncoding.Utf8, overwrite, version, Write, token), token) is null)
            return false;
        StatusText = $"Exported {Path.GetFileName(path)}";
        return true;
    });

    private async Task<FileVersion?> WriteWithConfirmationAsync(string path, FileVersion? expected,
        Func<bool, FileVersion?, Task<FileVersion>> write, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return await write(expected.HasValue, expected);
            }
            catch (FileVersionConflictException conflict)
            {
                if (!_interaction.ConfirmOverwrite(path, true))
                    return null;
                expected = conflict.ActualVersion;
            }
        }
    }

    private async Task<LineAlignment> CurrentAlignmentAsync(CancellationToken token)
    {
        _preparingReport = true;
        try
        {
            await _workspace.CompareNowAsync();
        }
        finally
        {
            _preparingReport = false;
        }
        token.ThrowIfCancellationRequested();
        return _workspace.Alignment ?? throw new InvalidDataException("Could not create a current comparison. Compare the texts and try again.");
    }

    private (string Left, string Right) ReportNames() =>
        (_workspace.LeftDocument.Path is { } left ? Path.GetFileName(left) : "Left text",
            _workspace.RightDocument.Path is { } right ? Path.GetFileName(right) : "Right text");

    public void Cancel()
    {
        _operation?.Cancel();
        if (_preparingReport)
            _workspace.CancelComparison();
    }

    private async Task<bool> RunAsync(string status, Func<CancellationToken, Task<bool>> action)
    {
        if (IsBusy)
            return false;

        using var cancellation = new CancellationTokenSource();
        _operation = cancellation;
        StatusText = status;
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            bool success = await action(cancellation.Token);
            if (!success)
                StatusText = "Operation cancelled";
            return success;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            StatusText = "Operation cancelled";
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
            InvalidDataException or ArgumentException or NotSupportedException or System.Runtime.InteropServices.ExternalException)
        {
            StatusText = "File operation could not be completed";
            _interaction.ShowError(exception.Message);
            return false;
        }
        finally
        {
            _operation = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
