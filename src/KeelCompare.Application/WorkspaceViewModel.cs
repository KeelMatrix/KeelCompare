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
    private bool _liveComparison = true;
    private bool _disposed;

    public WorkspaceViewModel(ITextComparer comparer, TimeSpan? debounce = null)
    {
        ArgumentNullException.ThrowIfNull(comparer);
        _comparer = comparer;
        _debounce = debounce ?? TimeSpan.FromMilliseconds(300);
        ArgumentOutOfRangeException.ThrowIfLessThan(_debounce, TimeSpan.Zero);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public WorkspaceState Inputs { get; private set; } = new();
    public ComparisonActivity Activity { get; private set; }
    public ComparisonResult? Result { get; private set; }
    public ChangeCounts Counts { get; private set; }
    public int SelectedChangeIndex { get; private set; } = -1;
    public WordComparison? SelectedWords { get; private set; }
    public bool IsLoadingWords { get; private set; }
    public bool WordDetailFailed { get; private set; }
    public Task PendingComparison { get; private set; } = Task.CompletedTask;
    public Task PendingDetails { get; private set; } = Task.CompletedTask;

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
                StartComparison(_debounce);
            }
            else if (!value && IsBusy)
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

    public bool HasFilters => IgnoreCase || IgnoreTrailingWhitespace || IgnoreBlankLines || IgnoreLineEndings;
    public bool IsBusy => Activity is ComparisonActivity.Waiting or ComparisonActivity.Comparing;
    public bool HasResult => Result is not null;
    public int ChangeCount => Result?.Changes.Length ?? 0;
    public LineChange? SelectedChange => SelectedChangeIndex >= 0 ? Result!.Changes[SelectedChangeIndex] : null;
    public bool CanGoPrevious => ChangeCount > 0 && SelectedChangeIndex != 0;
    public bool CanGoNext => SelectedChangeIndex < ChangeCount - 1;

    public string StatusText => Activity switch
    {
        ComparisonActivity.Waiting => "Waiting for edits…",
        ComparisonActivity.Comparing => "Comparing…",
        ComparisonActivity.NeedsComparison => "Ready to compare",
        ComparisonActivity.Failed => "Comparison failed. Try again.",
        ComparisonActivity.Complete => Result!.Status switch
        {
            ComparisonStatus.Identical => "Texts are identical",
            ComparisonStatus.EqualWithFilters => "Equal with active filters",
            _ => ChangeCount == 1 ? "1 changed block" : $"{ChangeCount:N0} changed blocks"
        },
        _ => "Paste or type text to compare"
    };

    public string NavigationText => SelectedChangeIndex >= 0
        ? $"{SelectedChangeIndex + 1:N0} of {ChangeCount:N0}"
        : ChangeCount > 0 ? $"{ChangeCount:N0} total" : "0 changes";

    public string DetailText => SelectedChange is { } change
        ? KindDescription(change) + (IsLoadingWords ? " · Finding word changes…"
            : WordDetailFailed ? " · Word detail unavailable" : " · Word changes highlighted")
        : ChangeCount > 0 ? "Choose Next or Previous to inspect a change" : string.Empty;

    private static string KindDescription(LineChange change) =>
        change.Left.Count == 0 ? "Addition" : change.Right.Count == 0 ? "Removal" : "Replacement";

    public void SetTexts(string left, string right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        SetInputs(Inputs with { LeftText = left, RightText = right });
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

    private void SetInputs(WorkspaceState inputs)
    {
        if (_disposed || inputs == Inputs)
            return;

        Inputs = inputs;
        if (LiveComparison)
        {
            StartComparison(_debounce);
        }
        else
        {
            InvalidateResult(ComparisonActivity.NeedsComparison);
            Notify();
        }
    }

    public Task CompareNowAsync()
    {
        if (!_disposed)
            StartComparison(TimeSpan.Zero);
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

    private bool SelectChange(int index)
    {
        if (_disposed || Result is not { } result)
            return false;

        InvalidateDetail();
        SelectedChangeIndex = index;
        IsLoadingWords = true;
        var cancellation = new CancellationTokenSource();
        _detailCancellation = cancellation;
        Notify();
        PendingDetails = LoadDetailsAsync(result, index, cancellation);
        return true;
    }

    private void StartComparison(TimeSpan delay)
    {
        InvalidateResult(delay > TimeSpan.Zero ? ComparisonActivity.Waiting : ComparisonActivity.Comparing);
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
            var (result, counts) = await Task.Run(() =>
            {
                var comparison = _comparer.Compare(snapshot.LeftText, snapshot.RightText, snapshot.Options, token);
                return (comparison, ChangeCounts.From(comparison, token));
            }, token);

            if (_comparisonCancellation != cancellation)
                return;

            Result = result;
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
                Result = null;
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

    private async Task LoadDetailsAsync(ComparisonResult result, int index, CancellationTokenSource cancellation)
    {
        var token = cancellation.Token;
        try
        {
            var words = await Task.Run(() => result.CompareWords(index, token), token);
            if (_detailCancellation == cancellation)
                SelectedWords = words;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception)
        {
            if (_detailCancellation == cancellation)
                WordDetailFailed = true;
        }
        finally
        {
            if (_detailCancellation == cancellation)
            {
                _detailCancellation = null;
                IsLoadingWords = false;
                Notify();
            }
            cancellation.Dispose();
        }
    }

    private void InvalidateResult(ComparisonActivity activity)
    {
        var cancellation = _comparisonCancellation;
        _comparisonCancellation = null;
        cancellation?.Cancel();
        PendingComparison = Task.CompletedTask;
        InvalidateDetail();
        Result = null;
        Counts = default;
        Activity = activity;
    }

    private void InvalidateDetail()
    {
        var cancellation = _detailCancellation;
        _detailCancellation = null;
        cancellation?.Cancel();
        PendingDetails = Task.CompletedTask;
        SelectedChangeIndex = -1;
        SelectedWords = null;
        IsLoadingWords = false;
        WordDetailFailed = false;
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
