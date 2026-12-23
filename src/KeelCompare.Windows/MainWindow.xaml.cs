using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using KeelCompare.Application;
using KeelCompare.Core;

namespace KeelCompare.Windows;

public partial class MainWindow : Window
{
    private readonly WorkspaceViewModel _workspace;
    private readonly ViewPreferencesStore? _preferencesStore;
    private bool _synchronizingEditors;
    private string _lastStatus = string.Empty;
    private string _lastNavigation = string.Empty;
    private bool _closed;
    private bool _reviewMode;
    private bool _visibleDetailsQueued;
    private bool _followBottom;
    private bool _scrollLinkQueued;
    private bool _scrollSuppressed;
    private int _scrollSuppressionVersion;
    private ComparisonEditor? _linkedTarget;
    private int _linkedTargetVersion;
    private ComparisonEditor? _scrollSource;
    private double _leftVerticalOffset;
    private double _rightVerticalOffset;
    private LineAlignment? _displayedAlignment;
    private int _reviewAnchorRow;
    private (ComparisonResult Result, int Index)? _pendingReveal;
    private InlineDetailLevel _lastDetailLevel = InlineDetailLevel.Words;
    private int _compareInspectionVersion;

    private static string PreferencesPath => Environment.GetEnvironmentVariable("KEELCOMPARE_PREFERENCES_PATH") ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeelMatrix", "KeelCompare", "view-preferences.json");

    private static string? SettingsPath(string name)
    {
        try { return Path.Combine(Path.GetDirectoryName(Path.GetFullPath(PreferencesPath))!, name); }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    public MainWindow() : this(new WorkspaceViewModel(new TextComparer()),
        preferencesStore: new ViewPreferencesStore(PreferencesPath),
        presets: new ComparisonPresets(SettingsPath("comparison-presets.json")),
        recentPairs: new RecentPairs(SettingsPath("recent-pairs.json")),
        drafts: SettingsPath("Drafts") is { } path ? new DraftStore(path) : null)
    {
    }

    internal MainWindow(WorkspaceViewModel workspace, IFileInteraction? fileInteraction = null, ViewPreferencesStore? preferencesStore = null,
        ComparisonPresets? presets = null, RecentPairs? recentPairs = null, DraftStore? drafts = null)
    {
        _workspace = workspace;
        _preferencesStore = preferencesStore;
        _drafts = drafts;
        _presets = presets ?? new ComparisonPresets();
        _recentPairs = recentPairs ?? new RecentPairs();
        InitializeComponent();
        DataContext = workspace;
        InitializeFiles(fileInteraction);
        InitializeViewControls();
        RefreshPresets();
        InitializeRecentPairs();
        AutomationProperties.SetName(LeftEditor.TextArea, "Left text editor");
        AutomationProperties.SetName(RightEditor.TextArea, "Right text editor");

        LeftEditor.TextChanged += OnTextChanged;
        RightEditor.TextChanged += OnTextChanged;
        LeftEditor.ChangeMarkerSelected += OnChangeMarkerSelected;
        RightEditor.ChangeMarkerSelected += OnChangeMarkerSelected;
        LeftEditor.TextArea.TextView.VisualLinesChanged += OnVisibleLinesChanged;
        RightEditor.TextArea.TextView.VisualLinesChanged += OnVisibleLinesChanged;
        LeftEditor.TextArea.TextView.ScrollOffsetChanged += (_, _) => OnEditorScroll(LeftEditor);
        RightEditor.TextArea.TextView.ScrollOffsetChanged += (_, _) => OnEditorScroll(RightEditor);
        LeftEditor.PreviewMouseDown += (_, _) => OnEditorInteraction(LeftEditor);
        RightEditor.PreviewMouseDown += (_, _) => OnEditorInteraction(RightEditor);
        LeftEditor.PreviewMouseWheel += (_, _) => OnEditorInteraction(LeftEditor);
        RightEditor.PreviewMouseWheel += (_, _) => OnEditorInteraction(RightEditor);
        LeftEditor.PreviewKeyDown += (_, _) => OnEditorInteraction(LeftEditor);
        RightEditor.PreviewKeyDown += (_, _) => OnEditorInteraction(RightEditor);
        ReviewList.SelectionChanged += OnReviewSelectionChanged;
        ReviewList.ItemContainerGenerator.StatusChanged += OnVisibleLinesChanged;
        ReviewList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnReviewScrolled));
        _workspace.PropertyChanged += OnWorkspaceChanged;
        Loaded += (_, _) => LeftEditor.TextArea.Focus();
        Closed += OnClosed;
        SynchronizeView();
        RestoreDrafts();
    }

    private void OnTextChanged(object? sender, EventArgs e)
    {
        _followBottom = false;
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

        bool openedFile;
        _synchronizingEditors = true;
        try
        {
            openedFile = SynchronizeFileContents();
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

        if (openedFile && _reviewMode)
            SetAlignedView(false);
        SynchronizePresetSelection();
        AlignedViewCheck.IsEnabled = _reviewMode || _workspace.HasResult;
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
            QueueScrollLink(ActiveEditor);

        AnnounceChange(ComparisonStatusText, _workspace.StatusText, ref _lastStatus);
        AnnounceChange(NavigationStatusText, _workspace.NavigationText, ref _lastNavigation);
    }

    private void AnnounceChange(TextBlock textBlock, string text, ref string previous)
    {
        if (text == previous)
            return;
        previous = text;
        if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(() =>
            {
                if (!_closed && textBlock.Text == text)
                    UIElementAutomationPeer.CreatePeerForElement(textBlock)?
                        .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }));
        }
    }

    private void OnCompare(object sender, RoutedEventArgs e) => _ = CompareAndInspectAsync();

    private void OnAbout(object sender, RoutedEventArgs e)
    {
        var about = new AboutWindow(_appearance.Palette, _controlTheme) { Owner = this };
        about.ShowDialog();
    }

    private async Task CompareAndInspectAsync()
    {
        int request = ++_compareInspectionVersion;
        var snapshot = _workspace.Inputs;
        await _workspace.CompareNowAsync();
        if (_closed || request != _compareInspectionVersion || !ReferenceEquals(snapshot, _workspace.Inputs) ||
            _workspace.Result is not { Changes.Length: > 0 })
            return;

        if (!_workspace.HasSelectedChange)
            _workspace.SelectChange(0);
        RevealSelection();
    }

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
        if (moved)
            RevealSelection();
    }

    private void OnChangeMarkerSelected(int index)
    {
        if (_workspace.SelectChange(index) || _workspace.SelectedChangeIndex == index)
            RevealSelection();
    }

    private void RevealSelection()
    {
        if (_workspace.SelectedChange is not { } block)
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
            if (!_closed)
            {
                RefreshSpacing();
                FollowLinkedBottom();
            }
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

        if (Math.Abs(current - previous) > 0.01 && !_scrollSuppressed && !_synchronizingEditors && editor != _linkedTarget)
        {
            var scroll = (IScrollInfo)editor.TextArea.TextView;
            _followBottom = LinkScrollingCheck.IsChecked == true && current > 0 &&
                current >= scroll.ExtentHeight - scroll.ViewportHeight - 0.5;
            QueueScrollLink(editor);
        }
    }

    // A newly visible wrapped line can increase the extent after a scroll to end.
    // Follow that growth until the initiating pane moves away from the bottom.
    private void FollowLinkedBottom()
    {
        if (!_followBottom || _scrollSuppressed || _reviewMode || LinkScrollingCheck.IsChecked != true ||
            _workspace.Alignment is null)
            return;
        Follow((IScrollInfo)LeftEditor.TextArea.TextView);
        Follow((IScrollInfo)RightEditor.TextArea.TextView);

        static void Follow(IScrollInfo view)
        {
            double bottom = view.ExtentHeight - view.ViewportHeight;
            if (bottom > view.VerticalOffset + 0.5)
            {
                view.SetVerticalOffset(bottom);
                view.ScrollOwner?.InvalidateScrollInfo();
            }
        }
    }

    private void OnEditorInteraction(ComparisonEditor editor)
    {
        _followBottom = false;
        // Explicit user input takes precedence over a pending programmatic
        // reveal or a scroll update being applied to this editor.
        _pendingReveal = null;
        if (_linkedTarget == editor)
        {
            _linkedTarget = null;
            _linkedTargetVersion++;
        }
        if (_scrollSuppressed)
        {
            _scrollSuppressed = false;
            _scrollSuppressionVersion++;
        }
    }

    private void OnLinkScrollingChanged(object sender, RoutedEventArgs e)
    {
        _followBottom = false;
        if (_viewsInitialized)
            QueueVisibleDetails();
        if (_viewsInitialized && LinkScrollingCheck.IsChecked == true)
            QueueScrollLink(ActiveEditor);
    }

    private void QueueScrollLink(ComparisonEditor source)
    {
        if (_closed || _reviewMode || _scrollSuppressed || source == _linkedTarget || LinkScrollingCheck.IsChecked != true)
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
            source is null || source == _linkedTarget || _workspace.Alignment is not { } alignment)
            return;

        bool left = source == LeftEditor;
        var target = left ? RightEditor : LeftEditor;
        int version = ++_linkedTargetVersion;
        _linkedTarget = target;
        try
        {
            var from = (IScrollInfo)source.TextArea.TextView;
            var to = (IScrollInfo)target.TextArea.TextView;
            double limit = Math.Max(0, to.ExtentHeight - to.ViewportHeight);
            if (from.VerticalOffset < 0.5)
                to.SetVerticalOffset(0);
            else if (from.VerticalOffset >= from.ExtentHeight - from.ViewportHeight - 0.5)
                to.SetVerticalOffset(limit);
            else if (Math.Abs(from.ExtentHeight - to.ExtentHeight) < 1)
                to.SetVerticalOffset(Math.Min(from.VerticalOffset, limit));
            else if (source.TryGetTopPosition(out int offset, out double withinLine))
                target.ScrollToTopPosition(alignment.MapOffset(left ? ComparisonSide.Left : ComparisonSide.Right, offset), withinLine);
        }
        finally
        {
            // Suppress feedback from the destination while allowing another
            // scroll from the initiating pane to be coalesced and applied.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (_linkedTargetVersion == version)
                    _linkedTarget = null;
            }));
        }
    }

    private void WithoutScrollLink(Action action)
    {
        _followBottom = false;
        int version = ++_scrollSuppressionVersion;
        _scrollSuppressed = true;
        _scrollSource = null;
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

    private void OnViewModeChanged(object sender, RoutedEventArgs e)
    {
        if (_viewsInitialized) SetAlignedView(AlignedViewCheck.IsChecked == true);
    }

    private void OnChangesOnlyChanged(object sender, RoutedEventArgs e)
    {
        if (!_viewsInitialized)
            return;
        int anchor = ReviewList.FirstVisibleRow();
        _synchronizingEditors = true;
        try
        {
            ReviewList.SetChangesOnly(ChangesOnlyCheck.IsChecked == true);
            if (_workspace.HasSelectedChange)
                ReviewList.RevealChange(_workspace.SelectedChangeIndex);
            else
                ReviewList.RevealRow(anchor);
        }
        finally { _synchronizingEditors = false; }
        QueueVisibleDetails();
    }

    private void OnCollapseContext(object sender, RoutedEventArgs e)
    {
        _synchronizingEditors = true;
        try
        {
            ReviewList.CollapseContext();
            if (_workspace.HasSelectedChange)
                ReviewList.RevealChange(_workspace.SelectedChangeIndex);
        }
        finally { _synchronizingEditors = false; }
        QueueVisibleDetails();
    }

    internal void SetAlignedView(bool review)
    {
        if (review && !_workspace.HasResult)
        {
            AlignedViewCheck.IsChecked = _reviewMode;
            return;
        }
        if (_reviewMode == review)
            return;

        if (review)
        {
            CloseFind(false);
            var source = ActiveEditor;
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
        AlignedViewCheck.IsEnabled = review || _workspace.HasResult;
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
                if (_closed || _reviewMode || IsFindOpen)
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
                ActiveEditor.TextArea.Focus();
            }));
        }
        QueueVisibleDetails();
    }

    private void OnReviewSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_reviewMode || _synchronizingEditors)
            return;
        if (ReviewList.SelectedItem is ReviewRow { HiddenCount: 0 } item && item.Row.ChangeIndex >= 0)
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
        if (_files.IsBusy)
        {
            if (key != Key.Escape)
                return false;
            _files.Cancel();
            return true;
        }
        if (HandleFileShortcut(key, modifiers) || HandleViewShortcut(key, modifiers))
            return true;
        if (key == Key.F7 && modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            Navigate(modifiers == ModifierKeys.None);
        }
        else if (key == Key.Enter && modifiers == ModifierKeys.Control)
        {
            _ = CompareAndInspectAsync();
        }
        else if (key == Key.M && modifiers == ModifierKeys.Control && _workspace.HasSelectedChange)
        {
            _ = MergeSelectedPartAsync();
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
        CancelFindWork();
        SaveViewPreferences();
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
        _files.Changed -= OnFileStateChanged;
        _files.PairAccessed -= OnPairAccessed;
        _workspace.PropertyChanged -= OnWorkspaceChanged;
        LeftEditor.TextChanged -= OnTextChanged;
        RightEditor.TextChanged -= OnTextChanged;
        LeftEditor.ChangeMarkerSelected -= OnChangeMarkerSelected;
        RightEditor.ChangeMarkerSelected -= OnChangeMarkerSelected;
        _workspace.Dispose();
    }
}
