using System.Collections.Immutable;
using System.ComponentModel;
using KeelCompare.Core;

namespace KeelCompare.Application;

public enum ComparisonActivity
{
    Idle,
    Waiting,
    Comparing,
    NeedsComparison,
    Complete,
    Failed
}

public enum InlineDetailLevel { Words, Characters, Lines }

/// <summary>Counts changed blocks, each of which may contain several lines.</summary>
public readonly record struct ChangeCounts(int Added, int Removed, int Replaced)
{
    public static ChangeCounts From(ComparisonResult result, CancellationToken cancellationToken)
    {
        int added = 0, removed = 0, replaced = 0;
        foreach (var change in result.Changes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (change.Left.Count == 0)
                added++;
            else if (change.Right.Count == 0)
                removed++;
            else
                replaced++;
        }

        return new ChangeCounts(added, removed, replaced);
    }
}

/// <summary>
/// Owns one workspace on the caller's UI synchronization context.
/// Comparison and inline detail run on background threads against immutable snapshots.
/// </summary>
public sealed class WorkspaceViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly ITextComparer _comparer;
    private readonly TimeSpan _debounce;
    private CancellationTokenSource? _comparisonCancellation;
    private CancellationTokenSource? _detailCancellation;
    private ImmutableArray<int> _visibleChanges = [];
    private ImmutableArray<int> _requestedChanges = [];
    private InlineDetailLevel _detailLevel = InlineDetailLevel.Words;
    private bool _liveComparison = true;
    private bool _automaticComparison;
    private bool _disposed;
    private FileOrigin _leftOrigin = FileOrigin.Untitled;
    private FileOrigin _rightOrigin = FileOrigin.Untitled;

    private sealed record FileOrigin(string? Path, TextFileEncoding Encoding, FileVersion? Version, string SavedText, long LoadGeneration)
    {
        public static FileOrigin Untitled { get; } = new(null, TextFileEncoding.Utf8, null, string.Empty, 0);
        public static FileOrigin Opened(LoadedTextFile file, long generation) =>
            new(file.Path, file.Encoding, file.Version, file.Text, generation);

        public PaneDocumentInfo Describe(string text) => new(Path, Encoding, Version,
            !string.Equals(text, SavedText, StringComparison.Ordinal), TextFileEncodings.LineEndings(text), LoadGeneration);
    }

    public WorkspaceViewModel(ITextComparer comparer, TimeSpan? debounce = null)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        _comparer = comparer;
        _debounce = debounce ?? TimeSpan.FromMilliseconds(300);
        ArgumentOutOfRangeException.ThrowIfLessThan(_debounce, TimeSpan.Zero);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public WorkspaceState Inputs { get; private set; } = new();
    public PaneDocumentInfo LeftDocument { get; private set; } = FileOrigin.Untitled.Describe(string.Empty);
    public PaneDocumentInfo RightDocument { get; private set; } = FileOrigin.Untitled.Describe(string.Empty);
    public bool HasUnsavedChanges => LeftDocument.IsDirty || RightDocument.IsDirty;
    public ComparisonActivity Activity { get; private set; }
    public ComparisonResult? Result { get; private set; }
    public LineAlignment? Alignment { get; private set; }
    public ChangeCounts Counts { get; private set; }
    public int SelectedChangeIndex { get; private set; } = -1;
    public ImmutableDictionary<int, ImmutableArray<TextChange>> InlineDetails { get; private set; } =
        ImmutableDictionary<int, ImmutableArray<TextChange>>.Empty;
    public ImmutableArray<TextChange>? SelectedDetails =>
        InlineDetails.TryGetValue(SelectedChangeIndex, out var details) ? details : null;
    public bool IsLoadingDetails { get; private set; }
    public bool DetailFailed { get; private set; }
    public Task PendingComparison { get; private set; } = Task.CompletedTask;
    public Task PendingDetails { get; private set; } = Task.CompletedTask;

    public InlineDetailLevel DetailLevel
    {
        get => _detailLevel;
        set
        {
            if (_detailLevel == value || _disposed)
                return;

            _detailLevel = value;
            CancelDetailWork();
            _requestedChanges = [];
            InlineDetails = ImmutableDictionary<int, ImmutableArray<TextChange>>.Empty;
            RefreshDetails();
        }
    }

    public IReadOnlyList<InlineDetailLevel> DetailLevels { get; } = Enum.GetValues<InlineDetailLevel>();

    public bool LiveComparison
    {
        get => _liveComparison;
        set
        {
            if (_liveComparison == value || _disposed)
                return;

            _liveComparison = value;
            if (value && Result is null && Activity != ComparisonActivity.Idle)
            {
                StartComparison(_debounce, automatic: true);
            }
            else if (!value && IsBusy && _automaticComparison)
            {
                CancelComparison();
            }
            else
            {
                Notify();
            }
        }
    }

    public bool IgnoreCase
    {
        get => Inputs.Options.IgnoreCase;
        set => SetOptions(Inputs.Options with { IgnoreCase = value });
    }

    public bool IgnoreTrailingWhitespace
    {
        get => Inputs.Options.IgnoreTrailingWhitespace;
        set => SetOptions(Inputs.Options with { IgnoreTrailingWhitespace = value });
    }

    public bool IgnoreBlankLines
    {
        get => Inputs.Options.IgnoreBlankLines;
        set => SetOptions(Inputs.Options with { IgnoreBlankLines = value });
    }

    public bool IgnoreLineEndings
    {
        get => Inputs.Options.IgnoreLineEndings;
        set => SetOptions(Inputs.Options with { IgnoreLineEndings = value });
    }

    public bool IgnoreAllWhitespace
    {
        get => Inputs.Options.IgnoreAllWhitespace;
        set => SetOptions(Inputs.Options with { IgnoreAllWhitespace = value });
    }

    public bool NormalizeUnicode
    {
        get => Inputs.Options.NormalizeUnicode;
        set => SetOptions(Inputs.Options with { NormalizeUnicode = value });
    }

    public bool HasFilters => IgnoreCase || IgnoreTrailingWhitespace || IgnoreBlankLines || IgnoreLineEndings ||
        IgnoreAllWhitespace || NormalizeUnicode;
    public bool CanClearLeft => Inputs.LeftText.Length > 0;
    public bool CanClearRight => Inputs.RightText.Length > 0;
    public bool CanSwap => CanClearLeft || CanClearRight;
    public bool IsBusy => Activity is ComparisonActivity.Waiting or ComparisonActivity.Comparing;
    public bool HasResult => Result is not null;
    public int ChangeCount => Result?.Changes.Length ?? 0;
    public LineChange? SelectedChange => SelectedChangeIndex >= 0 ? Result!.Changes[SelectedChangeIndex] : null;
    public bool HasSelectedChange => SelectedChangeIndex >= 0;
    public bool CanGoPrevious => ChangeCount > 0 && SelectedChangeIndex != 0;
    public bool CanGoNext => SelectedChangeIndex < ChangeCount - 1;
    public string CopyToLeftText => SelectedChange is { Right.Count: 0 } ? "Remove left block" : "← Copy to left";
    public string CopyToRightText => SelectedChange is { Left.Count: 0 } ? "Remove right block" : "Copy to right →";
    public string CopyToLeftHint => !HasSelectedChange ? "Select a change marker or use Previous / Next first"
        : SelectedChange is { Right.Count: 0 }
        ? "Remove the selected left-side difference. The right side has no corresponding lines."
        : "Replace the selected left block with the right block";
    public string CopyToRightHint => !HasSelectedChange ? "Select a change marker or use Previous / Next first"
        : SelectedChange is { Left.Count: 0 }
        ? "Remove the selected right-side difference. The left side has no corresponding lines."
        : "Replace the selected right block with the left block";

    public string StatusText => Activity switch
    {
        ComparisonActivity.Waiting => "Waiting for edits…",
        ComparisonActivity.Comparing => "Comparing…",
        ComparisonActivity.NeedsComparison => "Compare now to update results",
        ComparisonActivity.Failed => "Comparison failed. Try again.",
        ComparisonActivity.Complete => Result!.Status switch
        {
            ComparisonStatus.Identical => "Texts are identical",
            ComparisonStatus.EqualWithFilters => "Equal with active filters",
            _ => ChangeCount == 1 ? "1 changed block" : $"{ChangeCount:N0} changed blocks"
        },
        _ => "Drop two files here to compare them side by side"
    };

    public string NavigationText => SelectedChangeIndex >= 0
        ? $"{SelectedChangeIndex + 1:N0} of {ChangeCount:N0}"
        : ChangeCount > 0 ? $"{ChangeCount:N0} total" : "0 changes";

    public string ReviewStatusText => Result is null &&
        Activity is ComparisonActivity.Idle or ComparisonActivity.NeedsComparison
        ? "Compare now to update aligned review, or return to editing."
        : StatusText;

    public string DetailText
    {
        get
        {
            if (SelectedChange is not { } change)
                return ChangeCount > 0 ? "Click a change marker or use Previous / Next to select a block" : string.Empty;

            string detail = DetailLevel == InlineDetailLevel.Lines ? "Line highlights"
                : SelectedDetails is { Length: 0 } ? "Line-level difference"
                : SelectedDetails.HasValue ? $"{DetailLevel} highlighted"
                : DetailFailed ? "Inline detail unavailable" : "Finding inline changes…";
            return $"{KindDescription(change)} · {detail}";
        }
    }

    private static string KindDescription(LineChange change) =>
        change.Left.Count == 0 ? "Added on right" : change.Right.Count == 0 ? "Removed from right" : "Replacement";

    public void SetTexts(string left, string right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        SetInputs(Inputs with { LeftText = left, RightText = right });
    }

    public PaneDocumentInfo GetDocument(ComparisonSide side) =>
        side == ComparisonSide.Left ? LeftDocument : RightDocument;

    public string GetText(ComparisonSide side) => side == ComparisonSide.Left ? Inputs.LeftText : Inputs.RightText;

    /// <summary>Replaces either or both documents in a single comparison update after successful reads.</summary>
    public void LoadFiles(LoadedTextFile? left, LoadedTextFile? right)
    {
        if (_disposed || (left is null && right is null))
            return;

        if (left is not null)
            _leftOrigin = FileOrigin.Opened(left, _leftOrigin.LoadGeneration + 1);
        if (right is not null)
            _rightOrigin = FileOrigin.Opened(right, _rightOrigin.LoadGeneration + 1);
        var inputs = Inputs with
        {
            LeftText = left?.Text ?? Inputs.LeftText,
            RightText = right?.Text ?? Inputs.RightText
        };
        SetInputs(inputs, left is not null, right is not null);
    }

    public WorkspaceDraft CaptureDraft()
    {
        static LoadedTextFile? Baseline(FileOrigin origin) => origin.Path is { } path && origin.Version is { } version
            ? new LoadedTextFile(path, origin.SavedText, origin.Encoding, version) : null;
        return new WorkspaceDraft(Inputs, Baseline(_leftOrigin), Baseline(_rightOrigin));
    }

    public void RestoreDraft(WorkspaceDraft draft)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        static FileOrigin Restore(LoadedTextFile? file, long generation) => file is null
            ? FileOrigin.Untitled with { LoadGeneration = generation } : FileOrigin.Opened(file, generation);
        _leftOrigin = Restore(draft.LeftBaseline, _leftOrigin.LoadGeneration + 1);
        _rightOrigin = Restore(draft.RightBaseline, _rightOrigin.LoadGeneration + 1);
        SetInputs(draft.Inputs, true, true);
    }

    /// <summary>Updates the saved baseline to the exact snapshot written to disk.</summary>
    public void MarkSaved(ComparisonSide side, string path, TextFileEncoding encoding, FileVersion version, string savedText)
    {
        if (_disposed)
            return;
        if (side == ComparisonSide.Left)
        {
            _leftOrigin = new FileOrigin(path, encoding, version, savedText, _leftOrigin.LoadGeneration);
            LeftDocument = _leftOrigin.Describe(Inputs.LeftText);
        }
        else
        {
            _rightOrigin = new FileOrigin(path, encoding, version, savedText, _rightOrigin.LoadGeneration);
            RightDocument = _rightOrigin.Describe(Inputs.RightText);
        }
        Notify();
    }

    public void SwapTexts() => SetTexts(Inputs.RightText, Inputs.LeftText);
    public void ClearLeft() => SetTexts(string.Empty, Inputs.RightText);
    public void ClearRight() => SetTexts(Inputs.LeftText, string.Empty);
    public void ResetFilters() => SetOptions(new ComparisonOptions());

    public void SetOptions(ComparisonOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        SetInputs(Inputs with { Options = options });
    }

    private void SetInputs(WorkspaceState inputs, bool leftOriginChanged = false, bool rightOriginChanged = false)
    {
        if (_disposed)
            return;

        if (leftOriginChanged || inputs.LeftText != Inputs.LeftText)
            LeftDocument = _leftOrigin.Describe(inputs.LeftText);
        if (rightOriginChanged || inputs.RightText != Inputs.RightText)
            RightDocument = _rightOrigin.Describe(inputs.RightText);
        if (inputs == Inputs)
        {
            if (leftOriginChanged || rightOriginChanged)
            {
                if (LiveComparison && !IsBusy && Result is null)
                    StartComparison(_debounce, automatic: true);
                else
                {
                    if (!LiveComparison && Activity == ComparisonActivity.Idle)
                        Activity = ComparisonActivity.NeedsComparison;
                    Notify();
                }
            }
            return;
        }
        Inputs = inputs;
        if (LiveComparison)
        {
            StartComparison(_debounce, automatic: true);
        }
        else
        {
            InvalidateResult(ComparisonActivity.NeedsComparison);
            Notify();
        }
    }

    public Task CompareNowAsync()
    {
        // An explicit request bypasses the typing delay. A current result or
        // an already running comparison belongs to the same input snapshot.
        if (!_disposed)
        {
            if (Activity == ComparisonActivity.Comparing)
                _automaticComparison = false;
            else if (Activity != ComparisonActivity.Complete)
                StartComparison(TimeSpan.Zero, automatic: false);
        }
        return PendingComparison;
    }

    public void CancelComparison()
    {
        if (!IsBusy)
            return;

        InvalidateResult(ComparisonActivity.NeedsComparison);
        Notify();
    }

    public bool MoveNext() => CanGoNext && SelectChange(SelectedChangeIndex + 1);

    public bool MovePrevious() => CanGoPrevious &&
        SelectChange(SelectedChangeIndex < 0 ? ChangeCount - 1 : SelectedChangeIndex - 1);

    public bool SelectChange(int index)
    {
        if (_disposed || index < 0 || index >= ChangeCount || index == SelectedChangeIndex)
            return false;

        SelectedChangeIndex = index;
        RefreshDetails();
        return true;
    }

    public void ClearSelection()
    {
        if (!HasSelectedChange || _disposed)
            return;
        SelectedChangeIndex = -1;
        RefreshDetails();
    }

    public TextEdit? PlanSelectedTransfer(ComparisonSide destination) =>
        Alignment is { } alignment && HasSelectedChange
            ? ChangeTransfer.Create(alignment, SelectedChangeIndex, destination)
            : null;

    public void RequestVisibleDetails(ComparisonResult comparison, IEnumerable<int> visibleChanges)
    {
        if (_disposed || Result != comparison)
            return;

        var requested = visibleChanges.Where(index => index >= 0 && index < ChangeCount)
            .Distinct().Order().ToImmutableArray();
        if (_visibleChanges.AsSpan().SequenceEqual(requested.AsSpan()))
            return;

        _visibleChanges = requested;
        RefreshDetails();
    }

    private void RefreshDetails()
    {
        var requested = DetailLevel == InlineDetailLevel.Lines || Result is null ? []
            : HasSelectedChange ? _visibleChanges.Add(SelectedChangeIndex).Distinct().Order().ToImmutableArray()
            : _visibleChanges;
        if (_requestedChanges.AsSpan().SequenceEqual(requested.AsSpan()))
        {
            Notify();
            return;
        }

        CancelDetailWork();
        _requestedChanges = requested;
        var wanted = requested.ToHashSet();
        InlineDetails = InlineDetails.RemoveRange(InlineDetails.Keys.Where(index => !wanted.Contains(index)));
        var missing = requested.Where(index => !InlineDetails.ContainsKey(index)).ToImmutableArray();
        if (missing.Length > 0 && Result is { } result)
        {
            IsLoadingDetails = true;
            var cancellation = new CancellationTokenSource();
            _detailCancellation = cancellation;
            PendingDetails = LoadDetailsAsync(result, missing, SelectedChangeIndex, DetailLevel, cancellation);
        }
        Notify();
    }

    private void StartComparison(TimeSpan delay, bool automatic)
    {
        InvalidateResult(delay > TimeSpan.Zero ? ComparisonActivity.Waiting : ComparisonActivity.Comparing);
        _automaticComparison = automatic;
        var cancellation = new CancellationTokenSource();
        _comparisonCancellation = cancellation;
        var snapshot = Inputs;
        Notify();
        PendingComparison = CompareAsync(snapshot, delay, cancellation);
    }

    private async Task CompareAsync(WorkspaceState snapshot, TimeSpan delay, CancellationTokenSource cancellation)
    {
        var token = cancellation.Token;
        try
        {
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay, token);

            if (_comparisonCancellation != cancellation)
                return;

            Activity = ComparisonActivity.Comparing;
            Notify();
            var (result, counts, alignment) = await Task.Run(() =>
            {
                var comparison = _comparer.Compare(snapshot.LeftText, snapshot.RightText, snapshot.Options, token);
                return (comparison, ChangeCounts.From(comparison, token), LineAlignment.Create(comparison, token));
            }, token);

            if (_comparisonCancellation != cancellation)
                return;

            Result = result;
            Alignment = alignment;
            Counts = counts;
            Activity = ComparisonActivity.Complete;
            Notify();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            if (_comparisonCancellation == cancellation)
            {
                InvalidateDetail();
                Result = null;
                Alignment = null;
                Counts = default;
                Activity = ComparisonActivity.Failed;
                Notify();
            }
        }
        finally
        {
            if (_comparisonCancellation == cancellation)
                _comparisonCancellation = null;
            cancellation.Dispose();
        }
    }

    private async Task LoadDetailsAsync(ComparisonResult result, ImmutableArray<int> missing, int selected,
        InlineDetailLevel level, CancellationTokenSource cancellation)
    {
        var token = cancellation.Token;
        try
        {
            if (missing.Contains(selected))
            {
                var detail = await Task.Run(() => CompareInline(result, selected, level, token), token);
                if (_detailCancellation != cancellation)
                    return;
                InlineDetails = InlineDetails.SetItem(selected, detail);
                missing = missing.Remove(selected);
                Notify();
            }

            if (missing.IsEmpty)
                return;

            var visibleDetails = await Task.Run(() =>
            {
                var details = ImmutableDictionary.CreateBuilder<int, ImmutableArray<TextChange>>();
                foreach (int index in missing)
                {
                    token.ThrowIfCancellationRequested();
                    details.Add(index, CompareInline(result, index, level, token));
                }
                return details.ToImmutable();
            }, token);
            if (_detailCancellation == cancellation)
                InlineDetails = InlineDetails.SetItems(visibleDetails);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            if (_detailCancellation == cancellation)
                DetailFailed = true;
        }
        finally
        {
            if (_detailCancellation == cancellation)
            {
                _detailCancellation = null;
                IsLoadingDetails = false;
                Notify();
            }
            cancellation.Dispose();
        }
    }

    // Join word highlights visually. Keep the original token boundaries for
    // character comparison and partial merges.
    private static ImmutableArray<TextChange> WordHighlights(ComparisonResult result,
        ImmutableArray<TextChange> words, CancellationToken token)
    {
        if (words.Length < 2 || result.Options.IgnoreAllWhitespace)
            return words;
        var runs = ImmutableArray.CreateBuilder<TextChange>();
        foreach (var word in words)
        {
            token.ThrowIfCancellationRequested();
            if (runs.Count > 0 && CanJoin(result.Left, runs[^1].Left, word.Left) &&
                CanJoin(result.Right, runs[^1].Right, word.Right))
            {
                var last = runs[^1];
                runs[^1] = new TextChange(new(last.Left.Start, word.Left.End - last.Left.Start),
                    new(last.Right.Start, word.Right.End - last.Right.Start));
            }
            else
                runs.Add(word);
        }
        return runs.DrainToImmutable();

        static bool CanJoin(string text, TextRange a, TextRange b) =>
            a.Length > 0 && b.Length > 0 && a.End < b.Start &&
            !text.AsSpan(a.End, b.Start - a.End).ContainsAnyExcept(' ', '\t') &&
            !char.IsWhiteSpace(text[a.End - 1]) && !char.IsWhiteSpace(text[b.Start]);
    }

    private static ImmutableArray<TextChange> CompareInline(ComparisonResult result, int index,
        InlineDetailLevel level, CancellationToken token)
    {
        var words = result.CompareWords(index, token);
        if (level == InlineDetailLevel.Words)
            return WordHighlights(result, words.Changes, token);

        var characters = ImmutableArray.CreateBuilder<TextChange>();
        for (int i = 0; i < words.Changes.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            characters.AddRange(words.CompareCharacters(i, token));
        }
        return characters.DrainToImmutable();
    }

    private void InvalidateResult(ComparisonActivity activity)
    {
        var cancellation = _comparisonCancellation;
        _comparisonCancellation = null;
        cancellation?.Cancel();
        PendingComparison = Task.CompletedTask;
        _automaticComparison = false;
        InvalidateDetail();
        Result = null;
        Alignment = null;
        Counts = default;
        Activity = activity;
    }

    private void InvalidateDetail()
    {
        CancelDetailWork();
        _visibleChanges = [];
        _requestedChanges = [];
        SelectedChangeIndex = -1;
        InlineDetails = ImmutableDictionary<int, ImmutableArray<TextChange>>.Empty;
    }

    private void CancelDetailWork()
    {
        var cancellation = _detailCancellation;
        _detailCancellation = null;
        cancellation?.Cancel();
        PendingDetails = Task.CompletedTask;
        IsLoadingDetails = false;
        DetailFailed = false;
    }

    private void Notify() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        InvalidateResult(ComparisonActivity.Idle);
    }
}
