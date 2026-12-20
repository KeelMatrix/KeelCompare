using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KeelCompare.Application;
using KeelCompare.Core;

namespace KeelCompare.Windows;

public partial class MainWindow : Window
{
    private readonly WorkspaceViewModel _workspace;
    private bool _synchronizingEditors;
    private string _lastStatus = string.Empty;
    private bool _closed;
    private bool _reviewMode;
    private bool _visibleDetailsQueued;
    private bool _scrollLinkQueued;
    private bool _scrollSuppressed;
    private int _scrollSuppressionVersion;
    private ComparisonEditor? _scrollSource;
    private double _leftVerticalOffset;
    private double _rightVerticalOffset;
    private LineAlignment? _displayedAlignment;
    private int _reviewAnchorRow;
    private (ComparisonResult Result, int Index)? _pendingReveal;
    private InlineDetailLevel _lastDetailLevel = InlineDetailLevel.Words;

    public MainWindow() : this(new WorkspaceViewModel(new TextComparer()))
    {
    }

    internal MainWindow(WorkspaceViewModel workspace)
    {
        _workspace = workspace;
        InitializeComponent();
        DataContext = workspace;
        AutomationProperties.SetName(LeftEditor.TextArea, "Left text editor");
        AutomationProperties.SetName(RightEditor.TextArea, "Right text editor");

        LeftEditor.TextChanged += OnTextChanged;
        RightEditor.TextChanged += OnTextChanged;
        LeftEditor.TextArea.TextView.VisualLinesChanged += OnVisibleLinesChanged;
        RightEditor.TextArea.TextView.VisualLinesChanged += OnVisibleLinesChanged;
        LeftEditor.TextArea.TextView.ScrollOffsetChanged += (_, _) => OnEditorScroll(LeftEditor);
        RightEditor.TextArea.TextView.ScrollOffsetChanged += (_, _) => OnEditorScroll(RightEditor);
        ReviewList.SelectionChanged += OnReviewSelectionChanged;
        ReviewList.ItemContainerGenerator.StatusChanged += OnVisibleLinesChanged;
        ReviewList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnReviewScrolled));
        _workspace.PropertyChanged += OnWorkspaceChanged;
        Loaded += (_, _) => LeftEditor.TextArea.Focus();
        Closed += OnClosed;
        SynchronizeView();
    }

    private void OnTextChanged(object? sender, EventArgs e)
    {
        CommandManager.InvalidateRequerySuggested();
        if (!_synchronizingEditors && !_closed)
            _workspace.SetTexts(LeftEditor.Text, RightEditor.Text);
    }

    private void OnWorkspaceChanged(object? sender, PropertyChangedEventArgs e) => SynchronizeView();

    private void SynchronizeView()
    {
        bool alignmentChanged = _displayedAlignment != _workspace.Alignment;
        if (alignmentChanged && _reviewMode && ReviewList.Items.Count > 0)
            _reviewAnchorRow = ReviewList.FirstVisibleRow();

        _synchronizingEditors = true;
        try
        {
            LeftEditor.ReplaceContents(_workspace.Inputs.LeftText);
            RightEditor.ReplaceContents(_workspace.Inputs.RightText);
            LeftEditor.ShowComparison(_workspace.Result, _workspace.SelectedChangeIndex, _workspace.InlineDetails, true);
            RightEditor.ShowComparison(_workspace.Result, _workspace.SelectedChangeIndex, _workspace.InlineDetails, false);
            ReviewList.Update(_workspace.Alignment, _workspace.InlineDetails, _workspace.SelectedChangeIndex);
            _displayedAlignment = _workspace.Alignment;
            if (alignmentChanged && _reviewMode && _displayedAlignment is not null)
                ReviewList.RevealRow(_reviewAnchorRow);
        }
        finally
        {
            _synchronizingEditors = false;
        }

        QueueVisibleDetails();
        if (_lastDetailLevel != _workspace.DetailLevel)
        {
            _lastDetailLevel = _workspace.DetailLevel;
            if (!_reviewMode && _lastDetailLevel != InlineDetailLevel.Lines &&
                _workspace.Result is { } result && _workspace.HasSelectedChange)
                _pendingReveal = (result, _workspace.SelectedChangeIndex);
        }
        TryRevealInline();
        if (alignmentChanged && !_reviewMode && _displayedAlignment is not null && LinkScrollingCheck.IsChecked == true)
            QueueScrollLink(RightEditor.IsKeyboardFocusWithin ? RightEditor : LeftEditor);

        if (_lastStatus != _workspace.StatusText)
        {
            _lastStatus = _workspace.StatusText;
            if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
                UIElementAutomationPeer.CreatePeerForElement(ComparisonStatusText)?
                    .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    private void OnCompare(object sender, RoutedEventArgs e) => _ = _workspace.CompareNowAsync();
    private void OnCancel(object sender, RoutedEventArgs e) => _workspace.CancelComparison();
    private void OnSwap(object sender, RoutedEventArgs e) => _workspace.SwapTexts();
    private void OnClearLeft(object sender, RoutedEventArgs e)
    {
        _workspace.ClearLeft();
        LeftEditor.TextArea.Focus();
    }

    private void OnClearRight(object sender, RoutedEventArgs e)
    {
        _workspace.ClearRight();
        RightEditor.TextArea.Focus();
    }
    private void OnResetFilters(object sender, RoutedEventArgs e) => _workspace.ResetFilters();
    private void OnPrevious(object sender, RoutedEventArgs e) => Navigate(false);
    private void OnNext(object sender, RoutedEventArgs e) => Navigate(true);

    private void Navigate(bool forward)
    {
        bool moved = forward ? _workspace.MoveNext() : _workspace.MovePrevious();
        if (!moved || _workspace.SelectedChange is not { } block)
            return;

        if (_reviewMode)
        {
            _synchronizingEditors = true;
            try { ReviewList.RevealChange(_workspace.SelectedChangeIndex); }
            finally { _synchronizingEditors = false; }
            QueueVisibleDetails();
            return;
        }

        RevealPair(block.Left.Text.Start, block.Right.Text.Start);
        _pendingReveal = (_workspace.Result!, _workspace.SelectedChangeIndex);
        TryRevealInline();
    }

    private void TryRevealInline()
    {
        if (_pendingReveal is not { } pending)
            return;
        if (_closed || _reviewMode || pending.Result != _workspace.Result || pending.Index != _workspace.SelectedChangeIndex ||
            _workspace.DetailLevel == InlineDetailLevel.Lines || _workspace.DetailFailed)
        {
            _pendingReveal = null;
            return;
        }
        if (_workspace.SelectedDetails is not { } details)
            return;

        _pendingReveal = null;
        if (details.Length > 0)
            RevealPair(details[0].Left.Start, details[0].Right.Start);
    }

    private void RevealPair(int left, int right) => WithoutScrollLink(() =>
    {
        LeftEditor.Reveal(left);
        RightEditor.Reveal(right);
    });

    private void OnCopyToLeft(object sender, RoutedEventArgs e) => Transfer(ComparisonSide.Left);
    private void OnCopyToRight(object sender, RoutedEventArgs e) => Transfer(ComparisonSide.Right);

    private void Transfer(ComparisonSide destination)
    {
        if (_workspace.PlanSelectedTransfer(destination) is not { } edit)
            return;
        var editor = destination == ComparisonSide.Left ? LeftEditor : RightEditor;
        editor.ApplyEdit(edit);
        _ = _workspace.CompareNowAsync();
        if (!_reviewMode)
        {
            editor.Reveal(edit.Range.Start);
            editor.TextArea.Focus();
        }
    }

    private void OnVisibleLinesChanged(object? sender, EventArgs e) => QueueVisibleDetails();
    private void OnReviewScrolled(object sender, ScrollChangedEventArgs e) => QueueVisibleDetails();

    private void QueueVisibleDetails()
    {
        if (_visibleDetailsQueued || _closed)
            return;
        _visibleDetailsQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            _visibleDetailsQueued = false;
            if (_closed || _workspace.Result is not { } result)
                return;
            var visible = _reviewMode ? ReviewList.VisibleChangeIndices()
                : LeftEditor.VisibleChangeIndices().Concat(RightEditor.VisibleChangeIndices());
            _workspace.RequestVisibleDetails(result, visible);
        }));
    }

    private void OnEditorScroll(ComparisonEditor editor)
    {
        QueueVisibleDetails();
        double current = editor.TextArea.TextView.VerticalOffset;
        bool left = editor == LeftEditor;
        double previous = left ? _leftVerticalOffset : _rightVerticalOffset;
        if (left)
            _leftVerticalOffset = current;
        else
            _rightVerticalOffset = current;

        if (Math.Abs(current - previous) > 0.01 && !_scrollSuppressed && !_synchronizingEditors)
            QueueScrollLink(editor);
    }

    private void OnLinkScrollingChanged(object sender, RoutedEventArgs e)
    {
        if (LinkScrollingCheck.IsChecked == true)
            QueueScrollLink(RightEditor.IsKeyboardFocusWithin ? RightEditor : LeftEditor);
    }

    private void QueueScrollLink(ComparisonEditor source)
    {
        if (_closed || _reviewMode || _scrollSuppressed || LinkScrollingCheck.IsChecked != true)
            return;
        _scrollSource = source;
        if (_scrollLinkQueued)
            return;
        _scrollLinkQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(SynchronizeScroll));
    }

    private void SynchronizeScroll()
    {
        _scrollLinkQueued = false;
        var source = _scrollSource;
        _scrollSource = null;
        if (_closed || _reviewMode || _scrollSuppressed || LinkScrollingCheck.IsChecked != true ||
            source is null || _workspace.Alignment is not { } alignment ||
            !source.TryGetTopPosition(out int offset, out double withinLine))
            return;

        bool left = source == LeftEditor;
        int targetOffset = alignment.MapOffset(left ? ComparisonSide.Left : ComparisonSide.Right, offset);
        WithoutScrollLink(() => (left ? RightEditor : LeftEditor).ScrollToTopPosition(targetOffset, withinLine));
    }

    private void WithoutScrollLink(Action action)
    {
        int version = ++_scrollSuppressionVersion;
        _scrollSuppressed = true;
        try { action(); }
        finally
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                if (_scrollSuppressionVersion == version)
                    _scrollSuppressed = false;
            }));
        }
    }

    private void OnViewModeChanged(object sender, RoutedEventArgs e) => SetAlignedView(AlignedViewCheck.IsChecked == true);

    internal void SetAlignedView(bool review)
    {
        if (_reviewMode == review)
            return;

        if (review)
        {
            var source = RightEditor.IsKeyboardFocusWithin ? RightEditor : LeftEditor;
            if (_workspace.Alignment is { } alignment && source.TryGetTopPosition(out int offset, out _))
                _reviewAnchorRow = alignment.RowAtOffset(source == LeftEditor ? ComparisonSide.Left : ComparisonSide.Right, offset);
        }
        else
        {
            _reviewAnchorRow = ReviewList.FirstVisibleRow();
        }

        _reviewMode = review;
        AlignedViewCheck.IsChecked = review;
        EditorSurface.Visibility = review ? Visibility.Collapsed : Visibility.Visible;
        ReviewSurface.Visibility = review ? Visibility.Visible : Visibility.Collapsed;
        LinkScrollingCheck.IsEnabled = !review;
        _pendingReveal = null;
        if (review)
        {
            if (_workspace.HasSelectedChange)
            {
                _synchronizingEditors = true;
                try { ReviewList.RevealChange(_workspace.SelectedChangeIndex); }
                finally { _synchronizingEditors = false; }
            }
            else
                ReviewList.RevealRow(_reviewAnchorRow);
            ReviewList.Focus();
        }
        else
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (_closed || _reviewMode)
                    return;
                if (_workspace.SelectedChange is { } change)
                    RevealPair(change.Left.Text.Start, change.Right.Text.Start);
                else if (_workspace.Alignment is { } alignment)
                {
                    int row = Math.Min(_reviewAnchorRow, alignment.Rows.Length);
                    WithoutScrollLink(() =>
                    {
                        LeftEditor.ScrollToTopPosition(alignment.OffsetAtRow(ComparisonSide.Left, row));
                        RightEditor.ScrollToTopPosition(alignment.OffsetAtRow(ComparisonSide.Right, row));
                    });
                }
                LeftEditor.TextArea.Focus();
            }));
        }
        QueueVisibleDetails();
    }

    private void OnReviewSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_reviewMode || _synchronizingEditors)
            return;
        if (ReviewList.SelectedItem is ReviewRow item && item.Row.ChangeIndex >= 0)
            _workspace.SelectChange(item.Row.ChangeIndex);
        else
            _workspace.ClearSelection();
    }

    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (HandleShortcut(e.Key, Keyboard.Modifiers))
            e.Handled = true;
    }

    internal bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.F7 && modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            Navigate(modifiers == ModifierKeys.None);
        }
        else if (key == Key.Enter && modifiers == ModifierKeys.Control)
        {
            _ = _workspace.CompareNowAsync();
        }
        else if (key == Key.F6 && modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            CycleFocus(modifiers == ModifierKeys.None);
        }
        else
        {
            return false;
        }

        return true;
    }

    private void CycleFocus(bool forward)
    {
        if (_reviewMode)
        {
            if (ReviewList.IsKeyboardFocusWithin)
                CompareButton.Focus();
            else
                ReviewList.Focus();
            return;
        }
        int current = LeftEditor.IsKeyboardFocusWithin ? 1 : RightEditor.IsKeyboardFocusWithin ? 2 : 0;
        int next = (current + (forward ? 1 : 2)) % 3;
        switch (next)
        {
            case 0: CompareButton.Focus(); break;
            case 1: LeftEditor.TextArea.Focus(); break;
            case 2: RightEditor.TextArea.Focus(); break;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closed = true;
        _workspace.PropertyChanged -= OnWorkspaceChanged;
        LeftEditor.TextChanged -= OnTextChanged;
        RightEditor.TextChanged -= OnTextChanged;
        _workspace.Dispose();
    }
}
