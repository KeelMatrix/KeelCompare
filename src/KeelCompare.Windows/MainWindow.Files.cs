using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using KeelCompare.Application;

namespace KeelCompare.Windows;

public partial class MainWindow
{
    private WorkspaceFiles _files = null!;
    private IFileInteraction _fileInteraction = null!;
    private ComparisonSide _activeSide = ComparisonSide.Left;
    private long _leftLoadGeneration;
    private long _rightLoadGeneration;
    private bool _closeApproved;
    private bool _checkingClose;
    private readonly DraftStore? _drafts;
    private bool _closeRequested;
    private string _lastFileStatus = string.Empty;
    private UIElement? _fileOperationFocus;

    internal WorkspaceFiles Files => _files;

    private void InitializeFiles(IFileInteraction? interaction)
    {
        _fileInteraction = interaction ?? new WindowsFileInteraction(this);
        _files = new WorkspaceFiles(_workspace, _fileInteraction);
        _files.Changed += OnFileStateChanged;
        LeftEditor.IsKeyboardFocusWithinChanged += (_, _) =>
        {
            if (LeftEditor.IsKeyboardFocusWithin) _activeSide = ComparisonSide.Left;
        };
        RightEditor.IsKeyboardFocusWithinChanged += (_, _) =>
        {
            if (RightEditor.IsKeyboardFocusWithin) _activeSide = ComparisonSide.Right;
        };
        Closing += OnWindowClosing;
    }

    private bool SynchronizeFileContents()
    {
        bool leftOpened = _leftLoadGeneration != _workspace.LeftDocument.LoadGeneration;
        bool rightOpened = _rightLoadGeneration != _workspace.RightDocument.LoadGeneration;
        if (leftOpened)
        {
            _leftLoadGeneration = _workspace.LeftDocument.LoadGeneration;
            LeftEditor.LoadContents(_workspace.Inputs.LeftText);
        }
        else
            LeftEditor.ReplaceContents(_workspace.Inputs.LeftText);
        if (rightOpened)
        {
            _rightLoadGeneration = _workspace.RightDocument.LoadGeneration;
            RightEditor.LoadContents(_workspace.Inputs.RightText);
        }
        else
            RightEditor.ReplaceContents(_workspace.Inputs.RightText);
        return leftOpened || rightOpened;
    }

    private void OnFileStateChanged(object? sender, EventArgs e)
    {
        bool busy = _files.IsBusy;
        if (busy && _replacing)
        {
            CancelFindWork();
            UpdateFindButtons();
            SetFindStatus("Replacement cancelled");
        }
        if (busy)
            _fileOperationFocus = Keyboard.FocusedElement as UIElement;
        WorkspaceRoot.IsEnabled = !busy;
        TopMenu.IsEnabled = !busy;
        FileStatusBar.Visibility = _files.StatusText.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        FileStatusText.Text = _files.StatusText;
        CancelFileButton.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        AnnounceChange(FileStatusText, _files.StatusText, ref _lastFileStatus);
        if (!busy && _closeRequested && !_checkingClose)
        {
            _closeRequested = false;
            Dispatcher.BeginInvoke(new Action(Close));
        }
        else if (!busy && _fileOperationFocus is { IsVisible: true, IsEnabled: true, Focusable: true } focus)
            focus.Focus();
        if (!busy)
            _fileOperationFocus = null;
    }

    private void OnOpenLeft(object sender, RoutedEventArgs e) => OpenFile(ComparisonSide.Left);
    private void OnOpenRight(object sender, RoutedEventArgs e) => OpenFile(ComparisonSide.Right);
    private void OnOpenPair(object sender, RoutedEventArgs e) => _ = OpenPairAsync();
    private void OnOpenActive(object sender, RoutedEventArgs e) => OpenFile(_activeSide);
    private void OnSaveActive(object sender, RoutedEventArgs e) => _ = _files.SaveAsync(_activeSide);
    private void OnSaveActiveAs(object sender, RoutedEventArgs e) => _ = _files.SaveAsync(_activeSide, true);
    private void OnSaveLeft(object sender, RoutedEventArgs e) => _ = _files.SaveAsync(ComparisonSide.Left);
    private void OnSaveRight(object sender, RoutedEventArgs e) => _ = _files.SaveAsync(ComparisonSide.Right);
    private void OnSaveLeftAs(object sender, RoutedEventArgs e) => _ = _files.SaveAsync(ComparisonSide.Left, true);
    private void OnSaveRightAs(object sender, RoutedEventArgs e) => _ = _files.SaveAsync(ComparisonSide.Right, true);
    private void OnExportHtml(object sender, RoutedEventArgs e) => _ = _files.ExportAsync(true);
    private void OnExportText(object sender, RoutedEventArgs e) => _ = _files.ExportAsync(false);
    private void OnCopySummary(object sender, RoutedEventArgs e) => _ = _files.CopySummaryAsync();
    private void OnCancelFile(object sender, RoutedEventArgs e) => _files.Cancel();

    private void OpenFile(ComparisonSide side) => _ = OpenFileAsync(side);

    private async Task OpenFileAsync(ComparisonSide side)
    {
        _activeSide = side;
        if (await _files.OpenAsync(side) && !_closed)
            FocusPane(side);
    }

    private async Task OpenPairAsync()
    {
        var side = _activeSide;
        if (await _files.OpenPairAsync() && !_closed)
            FocusPane(side);
    }

    private void FocusPane(ComparisonSide side)
    {
        _activeSide = side;
        ActiveEditor.TextArea.Focus();
    }

    private void OnFileDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            return;
        e.Effects = !_files.IsBusy && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 or 2 }
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnFileDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            return;
        e.Handled = true;
        if (_files.IsBusy || e.Data.GetData(DataFormats.FileDrop) is not string[] paths)
            return;

        var side = DropSideAt(e.GetPosition(_reviewMode ? ReviewSurface : EditorSurface));
        _activeSide = side;
        if (await _files.DropAsync(paths, side) && !_closed)
            FocusPane(side);
    }

    internal ComparisonSide DropSideAt(Point point)
    {
        FrameworkElement surface = _reviewMode ? ReviewSurface : EditorSurface;
        if (point.X < 0 || point.X > surface.ActualWidth || point.Y < 0 || point.Y > surface.ActualHeight)
            return _activeSide;

        double boundary = _reviewMode ? surface.ActualWidth / 2
            : EditorSurface.ColumnDefinitions[0].ActualWidth + EditorSurface.ColumnDefinitions[1].ActualWidth / 2;
        return point.X < boundary ? ComparisonSide.Left : ComparisonSide.Right;
    }

    private bool HandleFileShortcut(Key key, ModifierKeys modifiers)
    {
        if (modifiers == ModifierKeys.Control && key == Key.O)
            OpenFile(_activeSide);
        else if (modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.O)
            _ = OpenPairAsync();
        else if (key == Key.S && (modifiers == ModifierKeys.Control || modifiers == (ModifierKeys.Control | ModifierKeys.Shift)))
            _ = _files.SaveAsync(_activeSide, modifiers.HasFlag(ModifierKeys.Shift));
        else
            return false;
        return true;
    }

    internal CloseDecision AskAboutDrafts(PaneDocumentInfo left, PaneDocumentInfo right)
    {
        var dialog = new CloseWorkspaceWindow(left, right, _appearance.Palette, _controlTheme) { Owner = this };
        return dialog.ShowDialog() == true ? dialog.Choice : CloseDecision.Cancel;
    }

    private void RestoreDrafts()
    {
        if (_drafts is null)
            return;
        try
        {
            if (!_drafts.Restore(_workspace))
                return;
            FileStatusText.Text = "Drafts restored. Save to write your changes to disk.";
        }
        catch (Exception ex) when (DraftStore.IsStorageError(ex))
        {
            FileStatusText.Text = "Could not finish restoring drafts. The encrypted copy was kept.";
        }
        CancelFileButton.Visibility = Visibility.Collapsed;
        FileStatusBar.Visibility = Visibility.Visible;
    }

    private async Task<bool> ConfirmCloseAsync()
    {
        var decision = KeepDraftsMenu.IsChecked ? CloseDecision.KeepDrafts
            : _fileInteraction.ConfirmClose(_workspace.LeftDocument, _workspace.RightDocument);
        switch (decision)
        {
            case CloseDecision.DiscardAll:
                return true;
            case CloseDecision.SaveAll:
                return await _files.SaveAllAsync();
            case CloseDecision.KeepDrafts:
            case CloseDecision.AlwaysKeepDrafts:
                var draft = _workspace.CaptureDraft();
                try
                {
                    if (_drafts is null)
                        throw new System.IO.IOException("No draft directory.");
                    IsEnabled = false;
                    try { await Task.Run(() => _drafts.Save(draft)); }
                    finally { IsEnabled = true; }
                    if (decision == CloseDecision.AlwaysKeepDrafts)
                        KeepDraftsMenu.IsChecked = true;
                    return true;
                }
                catch (Exception ex) when (DraftStore.IsStorageError(ex))
                {
                    KeepDraftsMenu.IsChecked = false;
                    _fileInteraction.ShowError("Could not keep drafts. Your text is still open. Save it or choose another option when closing.");
                    return false;
                }
            default:
                return false;
        }
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_closeApproved)
            return;
        if (_files.IsBusy)
        {
            e.Cancel = true;
            if (!_checkingClose)
            {
                _closeRequested = true;
                _files.Cancel();
            }
            return;
        }
        if (!_workspace.HasUnsavedChanges)
            return;

        e.Cancel = true;
        if (_checkingClose)
            return;
        _checkingClose = true;
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            try
            {
                if (await ConfirmCloseAsync())
                {
                    _closeApproved = true;
                    Close();
                }
            }
            finally
            {
                _checkingClose = false;
            }
        }));
    }
}
