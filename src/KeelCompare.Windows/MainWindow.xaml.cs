using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using KeelCompare.Application;
using KeelCompare.Core;

namespace KeelCompare.Windows;

public partial class MainWindow : Window
{
    private readonly WorkspaceViewModel _workspace;
    private bool _synchronizingEditors;
    private string _lastStatus = string.Empty;
    private bool _closed;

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
        _synchronizingEditors = true;
        try
        {
            LeftEditor.ReplaceContents(_workspace.Inputs.LeftText);
            RightEditor.ReplaceContents(_workspace.Inputs.RightText);
            LeftEditor.ShowComparison(_workspace.Result, _workspace.SelectedChangeIndex, _workspace.SelectedWords, true);
            RightEditor.ShowComparison(_workspace.Result, _workspace.SelectedChangeIndex, _workspace.SelectedWords, false);
        }
        finally
        {
            _synchronizingEditors = false;
        }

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
    private void OnPrevious(object sender, RoutedEventArgs e) => _ = NavigateAsync(false);
    private void OnNext(object sender, RoutedEventArgs e) => _ = NavigateAsync(true);

    private async Task NavigateAsync(bool forward)
    {
        bool moved = forward ? _workspace.MoveNext() : _workspace.MovePrevious();
        if (!moved || _workspace.SelectedChange is not { } block)
            return;

        LeftEditor.Reveal(block.Left.Text.Start);
        RightEditor.Reveal(block.Right.Text.Start);

        // A long changed line can extend far beyond the horizontal viewport.
        // Reveal its first differing word when the current detail request completes.
        Task pending = _workspace.PendingDetails;
        await pending;
        if (!_closed && pending == _workspace.PendingDetails &&
            _workspace.SelectedWords is { Changes.Length: > 0 } words)
        {
            var first = words.Changes[0];
            LeftEditor.Reveal(first.Left.Start);
            RightEditor.Reveal(first.Right.Start);
        }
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
            _ = NavigateAsync(modifiers == ModifierKeys.None);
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
