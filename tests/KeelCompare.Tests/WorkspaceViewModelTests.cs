using KeelCompare.Application;
using KeelCompare.Core;
using Xunit;

namespace KeelCompare.Tests;

public class WorkspaceViewModelTests
{
    private static WorkspaceViewModel CreateWorkspace(ITextComparer? comparer = null, TimeSpan? debounce = null) =>
        new(comparer ?? new TextComparer(), debounce ?? TimeSpan.Zero);

    [Fact]
    public async Task LiveComparisonPublishesTheLatestInputs()
    {
        using var workspace = CreateWorkspace(debounce: TimeSpan.FromMilliseconds(15));
        workspace.SetTexts("before\nold", "before\nnew");
        await workspace.PendingComparison;

        Assert.Equal(ComparisonActivity.Complete, workspace.Activity);
        Assert.Equal(ComparisonStatus.Different, workspace.Result!.Status);
        Assert.Equal(new ChangeCounts(0, 0, 1), workspace.Counts);
        Assert.Equal(-1, workspace.SelectedChangeIndex);
    }

    [Fact]
    public async Task RapidEditsDebounceAndCompareNowBypassesTheDelay()
    {
        var comparer = new CountingComparer();
        using var workspace = CreateWorkspace(comparer, TimeSpan.FromMinutes(1));

        workspace.SetTexts("first", "right");
        Task first = workspace.PendingComparison;
        workspace.SetTexts("second", "right");
        Task second = workspace.PendingComparison;
        Assert.Equal(ComparisonActivity.Waiting, workspace.Activity);
        Assert.Null(workspace.Result);
        Assert.Equal(0, comparer.CallCount);

        await workspace.CompareNowAsync();
        await Task.WhenAll(first, second);

        Assert.Equal(1, comparer.CallCount);
        Assert.Equal("second", workspace.Inputs.LeftText);
        Assert.Equal(ComparisonActivity.Complete, workspace.Activity);
    }

    [Fact]
    public async Task ManualModeInvalidatesOldResultsAndOnlyComparesOnRequest()
    {
        var comparer = new CountingComparer();
        using var workspace = CreateWorkspace(comparer);
        workspace.LiveComparison = false;
        workspace.SetTexts("a", "b");

        Assert.Equal(ComparisonActivity.NeedsComparison, workspace.Activity);
        Assert.Null(workspace.Result);
        Assert.Equal(0, comparer.CallCount);

        await workspace.CompareNowAsync();
        Assert.True(workspace.MoveNext());
        await workspace.PendingDetails;
        workspace.SetTexts("b", "b");

        Assert.Null(workspace.Result);
        Assert.Null(workspace.SelectedDetails);
        Assert.Null(workspace.SelectedChange);
        Assert.False(workspace.CanGoNext);
        Assert.False(workspace.CanGoPrevious);
        Assert.Equal(default, workspace.Counts);
        Assert.Equal(1, comparer.CallCount);

        workspace.LiveComparison = true;
        await workspace.PendingComparison;
        Assert.Equal(ComparisonStatus.Identical, workspace.Result!.Status);
        Assert.Equal(2, comparer.CallCount);
    }

    [Fact]
    public async Task DisablingLiveModeCancelsQueuedComparison()
    {
        var comparer = new CountingComparer();
        using var workspace = CreateWorkspace(comparer, TimeSpan.FromMinutes(1));
        workspace.SetTexts("a", "b");
        Task queued = workspace.PendingComparison;
        workspace.LiveComparison = false;
        await queued;

        Assert.Equal(0, comparer.CallCount);
        Assert.Equal(ComparisonActivity.NeedsComparison, workspace.Activity);
        await workspace.CompareNowAsync();
        Assert.Equal(1, comparer.CallCount);
    }

    [Fact]
    public async Task OutOfOrderResultsNeverReplaceTheCurrentComparison()
    {
        var comparer = new GatedComparer();
        using var workspace = CreateWorkspace(comparer);

        workspace.SetTexts("slow", "same");
        Task oldComparison = workspace.PendingComparison;
        await comparer.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        try
        {
            workspace.SetTexts("same", "same");
            await workspace.PendingComparison.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(comparer.OldToken.IsCancellationRequested);
            Assert.Equal(ComparisonStatus.Identical, workspace.Result!.Status);
        }
        finally
        {
            comparer.Release.TrySetResult();
            await oldComparison.WaitAsync(TimeSpan.FromSeconds(10));
        }

        Assert.Equal(ComparisonStatus.Identical, workspace.Result!.Status);
        Assert.Equal("same", workspace.Inputs.LeftText);
        Assert.Empty(workspace.Result.Changes);
    }

    [Fact]
    public async Task CancellingManualWorkLeavesTheInputsAvailableForRetry()
    {
        var comparer = new GatedComparer();
        using var workspace = CreateWorkspace(comparer);
        workspace.LiveComparison = false;
        workspace.SetTexts("slow", "right");
        Task pending = workspace.CompareNowAsync();
        await comparer.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        try
        {
            workspace.CancelComparison();
            Assert.True(comparer.OldToken.IsCancellationRequested);
            Assert.Equal(ComparisonActivity.NeedsComparison, workspace.Activity);
            Assert.Null(workspace.Result);
        }
        finally
        {
            comparer.Release.TrySetResult();
            await pending.WaitAsync(TimeSpan.FromSeconds(10));
        }

        await workspace.CompareNowAsync();
        Assert.Equal(ComparisonStatus.Different, workspace.Result!.Status);
        Assert.Equal("slow", workspace.Inputs.LeftText);
    }

    [Fact]
    public async Task RepeatedCompareRequestsReuseRunningWorkAndTheCurrentResult()
    {
        var comparer = new GatedComparer();
        using var workspace = CreateWorkspace(comparer);
        workspace.LiveComparison = false;
        workspace.SetTexts("slow", "right");
        Task pending = workspace.CompareNowAsync();
        await comparer.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            Assert.Same(pending, workspace.CompareNowAsync());
            Assert.False(comparer.OldToken.IsCancellationRequested);
        }
        finally
        {
            comparer.Release.TrySetResult();
            await pending.WaitAsync(TimeSpan.FromSeconds(10));
        }

        var result = workspace.Result;
        Assert.NotNull(result);
        await workspace.CompareNowAsync();
        Assert.Same(result, workspace.Result);
    }

    [Fact]
    public async Task TurningOffLiveModeDoesNotCancelAnExplicitComparison()
    {
        var comparer = new GatedComparer();
        using var workspace = CreateWorkspace(comparer, TimeSpan.FromMinutes(1));
        workspace.SetTexts("slow", "right");
        Task pending = workspace.CompareNowAsync();
        await comparer.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            workspace.LiveComparison = false;
            Assert.False(comparer.OldToken.IsCancellationRequested);
            Assert.Equal(ComparisonActivity.Comparing, workspace.Activity);
        }
        finally
        {
            comparer.Release.TrySetResult();
            await pending.WaitAsync(TimeSpan.FromSeconds(10));
        }
        Assert.Equal(ComparisonActivity.Complete, workspace.Activity);
        Assert.False(workspace.LiveComparison);
    }

    [Fact]
    public async Task DisposingTheWorkspaceCancelsActiveWorkAndRejectsItsResult()
    {
        var comparer = new GatedComparer();
        using var workspace = CreateWorkspace(comparer);
        workspace.SetTexts("slow", "right");
        Task pending = workspace.PendingComparison;
        await comparer.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            workspace.Dispose();
            Assert.True(comparer.OldToken.IsCancellationRequested);
        }
        finally
        {
            comparer.Release.TrySetResult();
            await pending.WaitAsync(TimeSpan.FromSeconds(10));
        }
        Assert.Null(workspace.Result);
        Assert.Null(workspace.Alignment);
        Assert.Equal(ComparisonActivity.Idle, workspace.Activity);
    }

    [Fact]
    public async Task TransferLabelsExplainDeletionAndNoInlineDetailIsReportedClearly()
    {
        using var workspace = CreateWorkspace();
        workspace.SetTexts("", "added\n");
        await workspace.PendingComparison;
        Assert.False(workspace.CanClearLeft);
        Assert.True(workspace.CanClearRight);
        Assert.True(workspace.MoveNext());
        await workspace.PendingDetails;
        Assert.Equal("Remove right block", workspace.CopyToRightText);
        Assert.Contains("no corresponding lines", workspace.CopyToRightHint);

        workspace.SetTexts(" ", "");
        workspace.IgnoreTrailingWhitespace = true;
        await workspace.PendingComparison;
        Assert.True(workspace.MoveNext());
        await workspace.PendingDetails;
        Assert.Empty(workspace.SelectedDetails!.Value);
        Assert.Contains("Line-level difference", workspace.DetailText);
        Assert.Equal("Remove left block", workspace.CopyToLeftText);
    }

    [Fact]
    public async Task IndividualFiltersAndResetKeepTheOriginalInputs()
    {
        using var workspace = CreateWorkspace();
        const string left = "A  \r\n \r\nb\r\n";
        const string right = "a\nb\n";
        workspace.LiveComparison = false;
        workspace.SetTexts(left, right);
        workspace.IgnoreCase = true;
        workspace.IgnoreTrailingWhitespace = true;
        workspace.IgnoreBlankLines = true;
        workspace.IgnoreLineEndings = true;

        Assert.True(workspace.HasFilters);
        await workspace.CompareNowAsync();
        Assert.Equal(ComparisonStatus.EqualWithFilters, workspace.Result!.Status);
        workspace.ResetFilters();
        Assert.False(workspace.HasFilters);
        Assert.Equal(ComparisonActivity.NeedsComparison, workspace.Activity);
        Assert.Equal(left, workspace.Inputs.LeftText);
        Assert.Equal(right, workspace.Inputs.RightText);

        await workspace.CompareNowAsync();
        Assert.Equal(ComparisonStatus.Different, workspace.Result!.Status);
    }

    [Fact]
    public async Task SwapAndClearPreserveOptionsAndCompareTheNewSides()
    {
        using var workspace = CreateWorkspace();
        workspace.SetTexts("same\r\nleft", "same\r\n");
        workspace.IgnoreCase = true;
        await workspace.PendingComparison;
        Assert.Equal(new ChangeCounts(0, 1, 0), workspace.Counts);

        workspace.SwapTexts();
        await workspace.PendingComparison;
        Assert.Equal("same\r\n", workspace.Inputs.LeftText);
        Assert.Equal("same\r\nleft", workspace.Inputs.RightText);
        Assert.True(workspace.IgnoreCase);
        Assert.Equal(new ChangeCounts(1, 0, 0), workspace.Counts);

        workspace.ClearRight();
        await workspace.PendingComparison;
        Assert.Equal("same\r\n", workspace.Inputs.LeftText);
        Assert.Empty(workspace.Inputs.RightText);
        Assert.Equal(new ChangeCounts(0, 1, 0), workspace.Counts);
        workspace.ClearLeft();
        await workspace.PendingComparison;
        Assert.Equal(ComparisonStatus.Identical, workspace.Result!.Status);
    }

    [Fact]
    public async Task NavigationCountsBlocksAndStopsAtBothEnds()
    {
        using var workspace = CreateWorkspace();
        workspace.SetTexts("start\nremove\nanchor1\nold\nanchor2\nend\n",
            "start\nanchor1\nnew\nanchor2\nadd\nend\n");
        await workspace.PendingComparison;

        Assert.Equal(new ChangeCounts(1, 1, 1), workspace.Counts);
        Assert.True(workspace.MoveNext());
        Assert.Equal(0, workspace.SelectedChangeIndex);
        Assert.False(workspace.MovePrevious());
        Assert.True(workspace.MoveNext());
        Assert.True(workspace.MoveNext());
        Assert.False(workspace.MoveNext());
        Assert.Equal(2, workspace.SelectedChangeIndex);
        Assert.True(workspace.MovePrevious());
        await workspace.PendingDetails;
        Assert.Equal("2 of 3", workspace.NavigationText);
        Assert.NotNull(workspace.SelectedDetails);
    }

    [Fact]
    public async Task PreviousFromNoSelectionFindsTheLastChange()
    {
        using var workspace = CreateWorkspace();
        workspace.SetTexts("a\nanchor\nb", "x\nanchor\ny");
        await workspace.PendingComparison;

        Assert.True(workspace.MovePrevious());
        Assert.Equal(1, workspace.SelectedChangeIndex);
        await workspace.PendingDetails;
        var word = Assert.Single(workspace.SelectedDetails!.Value);
        Assert.Equal("b", workspace.Inputs.LeftText.Substring(word.Left.Start, word.Left.Length));
        Assert.Equal("y", workspace.Inputs.RightText.Substring(word.Right.Start, word.Right.Length));
    }

    [Fact]
    public async Task VisibleDetailsRetainOnlyTheViewportAndSelectedChange()
    {
        using var workspace = CreateWorkspace();
        workspace.SetTexts("colour\none\nold\ntwo\nred\nthree\nleft",
            "color\none\nnew\ntwo\nblue\nthree\nright");
        await workspace.PendingComparison;
        var result = workspace.Result!;
        Assert.Equal(4, workspace.ChangeCount);
        Assert.NotNull(workspace.Alignment);

        workspace.RequestVisibleDetails(result, [2, 0, 2, 99]);
        await workspace.PendingDetails;
        Assert.Equal(new[] { 0, 2 }, workspace.InlineDetails.Keys.Order());
        Assert.True(workspace.SelectChange(1));
        await workspace.PendingDetails;
        Assert.Equal(new[] { 0, 1, 2 }, workspace.InlineDetails.Keys.Order());

        workspace.RequestVisibleDetails(result, [3]);
        await workspace.PendingDetails;
        Assert.Equal(new[] { 1, 3 }, workspace.InlineDetails.Keys.Order());
        workspace.DetailLevel = InlineDetailLevel.Lines;
        Assert.Empty(workspace.InlineDetails);
        Assert.Equal(1, workspace.SelectedChangeIndex);
        workspace.DetailLevel = InlineDetailLevel.Words;
        await workspace.PendingDetails;
        Assert.Equal(new[] { 1, 3 }, workspace.InlineDetails.Keys.Order());
    }

    [Fact]
    public async Task CharacterModeRefinesVisibleWordChangesWithoutSplittingEmoji()
    {
        using var workspace = CreateWorkspace();
        const string left = "prefix\n👩🏽‍💻 colour\n";
        const string right = "prefix\n👨🏽‍💻 color\n";
        workspace.SetTexts(left, right);
        await workspace.PendingComparison;
        workspace.RequestVisibleDetails(workspace.Result!, [0]);
        await workspace.PendingDetails;
        Assert.Contains(workspace.InlineDetails[0], c => left.Substring(c.Left.Start, c.Left.Length) == "👩🏽‍💻 colour");

        workspace.DetailLevel = InlineDetailLevel.Characters;
        await workspace.PendingDetails;
        Assert.Contains(workspace.InlineDetails[0], c => left.Substring(c.Left.Start, c.Left.Length) == "👩🏽‍💻");
        Assert.Contains(workspace.InlineDetails[0], c => left.Substring(c.Left.Start, c.Left.Length) == "u" &&
            c.Right.Length == 0);
    }

    [Fact]
    public async Task WordHighlightsBridgeSpacesButPreserveMatchingWords()
    {
        using var workspace = CreateWorkspace();
        const string left = "old red ship at dark blue pier";
        const string right = "new white boat at bright green dock";
        workspace.SetTexts(left, right);
        await workspace.PendingComparison;
        workspace.RequestVisibleDetails(workspace.Result!, [0]);
        await workspace.PendingDetails;
        var spans = workspace.InlineDetails[0];
        Assert.Equal(["old red ship", "dark blue pier"], spans.Select(c => left.Substring(c.Left.Start, c.Left.Length)));
        Assert.Equal(["new white boat", "bright green dock"], spans.Select(c => right.Substring(c.Right.Start, c.Right.Length)));
    }

    [Fact]
    public async Task StaleVisibleRequestsAndTransfersAreRejectedWhenInputsChange()
    {
        // Model the UI dispatcher: a pending detail continuation cannot run
        // halfway through the synchronous input change that invalidates it.
        var dispatcher = new ConcurrentExclusiveSchedulerPair();
        try
        {
            await Task.Factory.StartNew(CheckStaleDetailsAsync, CancellationToken.None,
                TaskCreationOptions.None, dispatcher.ExclusiveScheduler).Unwrap();
        }
        finally
        {
            dispatcher.Complete();
        }
    }

    private static async Task CheckStaleDetailsAsync()
    {
        using var workspace = CreateWorkspace();
        workspace.SetTexts("old", "new");
        await workspace.PendingComparison;
        var result = workspace.Result!;
        Assert.Null(workspace.PlanSelectedTransfer(ComparisonSide.Right));
        Assert.True(workspace.MoveNext());
        var edit = workspace.PlanSelectedTransfer(ComparisonSide.Right);
        Assert.Equal("old", edit!.Value.Apply(workspace.Inputs.RightText));

        workspace.RequestVisibleDetails(result, [0]);
        var detailWork = workspace.PendingDetails;
        workspace.LiveComparison = false;
        workspace.SetTexts("fresh", "new");
        workspace.RequestVisibleDetails(result, [0]);
        await detailWork;

        Assert.Null(workspace.Alignment);
        Assert.Empty(workspace.InlineDetails);
        Assert.Null(workspace.PlanSelectedTransfer(ComparisonSide.Left));
    }

    [Fact]
    public async Task ComparisonFailureCanBeRetried()
    {
        using var workspace = CreateWorkspace(new FailOnceComparer());
        workspace.SetTexts("left", "right");
        await workspace.PendingComparison;
        Assert.Equal(ComparisonActivity.Failed, workspace.Activity);
        Assert.Null(workspace.Result);

        await workspace.CompareNowAsync();
        Assert.Equal(ComparisonActivity.Complete, workspace.Activity);
        Assert.Equal(ComparisonStatus.Different, workspace.Result!.Status);
    }

    private sealed class CountingComparer : ITextComparer
    {
        private int _calls;
        public int CallCount => Volatile.Read(ref _calls);

        public ComparisonResult Compare(string left, string right, ComparisonOptions options,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);
            return new TextComparer().Compare(left, right, options, cancellationToken);
        }
    }

    private sealed class GatedComparer : ITextComparer
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken OldToken { get; private set; }

        public ComparisonResult Compare(string left, string right, ComparisonOptions options,
            CancellationToken cancellationToken = default)
        {
            if (left == "slow")
            {
                OldToken = cancellationToken;
                Started.TrySetResult();
                Release.Task.Wait(TimeSpan.FromSeconds(10));
            }

            // A comparer that doesn't cooperate with cancellation must still be safely superseded.
            return new TextComparer().Compare(left, right, options);
        }
    }

    private sealed class FailOnceComparer : ITextComparer
    {
        private int _calls;

        public ComparisonResult Compare(string left, string right, ComparisonOptions options,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) == 1)
                throw new InvalidOperationException("Synthetic failure");
            return new TextComparer().Compare(left, right, options, cancellationToken);
        }
    }
}
