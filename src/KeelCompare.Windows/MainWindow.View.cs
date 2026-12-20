using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KeelCompare.Application;
using TextSearch = KeelCompare.Application.TextSearch;

namespace KeelCompare.Windows;

public partial class MainWindow
{
    private const int MinimumZoom = ViewPreferences.MinimumZoom;
    private const int MaximumZoom = ViewPreferences.MaximumZoom;
    private PreviewAppearance _appearance = PreviewAppearance.Default;
    private ResourceDictionary? _controlTheme;
    private bool _viewsInitialized;
    private bool _appearanceApplied;
    private bool _updatingFind;
    private string _lastFindStatus = string.Empty;
    private int _appearanceRevision;
    private (ComparisonEditor Editor, int Start, int Length)? _lastFindMatch;

    private ComparisonEditor FindEditor => FindSideCombo.SelectedIndex == 1 ? RightEditor : LeftEditor;
    private ComparisonEditor ActiveEditor => _activeSide == ComparisonSide.Left ? LeftEditor : RightEditor;
    private bool IsFindOpen => FindBar.Visibility == Visibility.Visible;

    private void InitializeViewControls()
    {
        if (_preferencesStore is not null)
        {
            var preferences = _preferencesStore.Load();
            DarkModeMenu.IsChecked = preferences.DarkMode;
            WordWrapMenu.IsChecked = preferences.WordWrap;
            WhitespaceMenu.IsChecked = preferences.ShowWhitespace;
            LinkScrollingCheck.IsChecked = preferences.LinkScrolling;
            ChangesOnlyCheck.IsChecked = preferences.ChangesOnly;
            ReviewList.SetChangesOnly(preferences.ChangesOnly);
            _workspace.DetailLevel = preferences.DetailLevel;
            _appearance = _appearance with
            {
                ZoomPercent = preferences.ZoomPercent,
                WordWrap = preferences.WordWrap,
                ShowWhitespace = preferences.ShowWhitespace
            };
        }
        _viewsInitialized = true;
        UpdateTheme();
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        PreviewMouseWheel += OnZoomWheel;
        LeftEditor.TextChanged += OnFindDocumentChanged;
        RightEditor.TextChanged += OnFindDocumentChanged;
    }

    private void SaveViewPreferences()
    {
        if (_preferencesStore is null)
            return;
        var preferences = new ViewPreferences
        {
            DarkMode = DarkModeMenu.IsChecked,
            WordWrap = _appearance.WordWrap,
            ShowWhitespace = _appearance.ShowWhitespace,
            ZoomPercent = _appearance.ZoomPercent,
            LinkScrolling = LinkScrollingCheck.IsChecked == true,
            ChangesOnly = ChangesOnlyCheck.IsChecked == true,
            DetailLevel = _workspace.DetailLevel
        };
        if (!_preferencesStore.TrySave(preferences))
            System.Diagnostics.Trace.TraceWarning("KeelCompare could not save view preferences.");
    }

    private void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SystemParameters.HighContrast) or null or "")
            Dispatcher.BeginInvoke(new Action(() => { if (!_closed) UpdateTheme(); }));
    }

    private void UpdateTheme()
    {
        bool highContrast = SystemParameters.HighContrast;
        bool dark = DarkModeMenu.IsChecked;
        string resourceName = highContrast ? "Fluent.xaml" : dark ? "Fluent.Dark.xaml" : "Fluent.Light.xaml";
        var theme = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/PresentationFramework.Fluent;component/Themes/{resourceName}")
        };
        if (_controlTheme is not null)
        {
            Resources.MergedDictionaries.Remove(_controlTheme);
            LeftEditor.ContextMenu.Resources.MergedDictionaries.Remove(_controlTheme);
            RightEditor.ContextMenu.Resources.MergedDictionaries.Remove(_controlTheme);
        }
        Resources.MergedDictionaries.Add(theme);
        LeftEditor.ContextMenu.Resources.MergedDictionaries.Add(theme);
        RightEditor.ContextMenu.Resources.MergedDictionaries.Add(theme);
        _controlTheme = theme;

        var checkBoxStyle = new Style(typeof(CheckBox), theme[typeof(CheckBox)] as Style);
        checkBoxStyle.Setters.Add(new Setter(VerticalContentAlignmentProperty, VerticalAlignment.Center));
        checkBoxStyle.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
        checkBoxStyle.Setters.Add(new Setter(MarginProperty, new Thickness(0, 0, 17, 0)));
        checkBoxStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(5, 1, 0, 0)));
        checkBoxStyle.Setters.Add(new Setter(ForegroundProperty, new DynamicResourceExtension("MainInk")));
        Resources[typeof(CheckBox)] = checkBoxStyle;

        DarkModeMenu.IsEnabled = !highContrast;
        DarkModeMenu.ToolTip = highContrast ? "Windows high contrast is in use" : "Use the dark window and text colors";
        var palette = highContrast ? PreviewPalette.HighContrast() : dark ? PreviewPalette.Dark : PreviewPalette.Light;
        palette.Apply(Resources);
        ApplyAppearance(_appearance with { Palette = palette });
    }

    private void ApplyAppearance(PreviewAppearance appearance)
    {
        if (_appearanceApplied && _appearance == appearance)
            return;

        bool layoutChanged = _appearanceApplied && (_appearance.ZoomPercent != appearance.ZoomPercent ||
            _appearance.WordWrap != appearance.WordWrap || _appearance.ShowWhitespace != appearance.ShowWhitespace);
        var left = layoutChanged ? CaptureAnchor(LeftEditor) : null;
        var right = layoutChanged ? CaptureAnchor(RightEditor) : null;
        int reviewRow = layoutChanged && _reviewMode ? ReviewList.FirstVisibleRow() : -1;
        int revision = ++_appearanceRevision;
        _appearanceApplied = true;
        _appearance = appearance;
        WithoutScrollLink(() =>
        {
            LeftEditor.ApplyAppearance(appearance);
            RightEditor.ApplyAppearance(appearance);
            ReviewList.Appearance = appearance;
        });
        if (left.HasValue || right.HasValue || reviewRow >= 0)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (_closed || revision != _appearanceRevision)
                    return;
                WithoutScrollLink(() =>
                {
                    if (_reviewMode && reviewRow >= 0)
                        ReviewList.RevealRow(reviewRow);
                    else if (!_reviewMode)
                    {
                        if (left is { } l) LeftEditor.ScrollToTopPosition(l.Offset, l.WithinLine);
                        if (right is { } r) RightEditor.ScrollToTopPosition(r.Offset, r.WithinLine);
                    }
                });
            }));
        }
        ZoomLevelButton.Content = $"{appearance.ZoomPercent}%";
        AutomationProperties.SetName(ZoomLevelButton, $"Reset zoom, current zoom {appearance.ZoomPercent} percent");
        ZoomInButton.IsEnabled = appearance.ZoomPercent < MaximumZoom;
        ZoomOutButton.IsEnabled = appearance.ZoomPercent > MinimumZoom;
        ZoomInMenu.IsEnabled = ZoomInButton.IsEnabled;
        ZoomOutMenu.IsEnabled = ZoomOutButton.IsEnabled;
    }

    private static (int Offset, double WithinLine)? CaptureAnchor(ComparisonEditor editor) =>
        editor.TryGetTopPosition(out int offset, out double withinLine) ? (offset, withinLine) : null;

    private void OnWordWrap(object sender, RoutedEventArgs e)
    {
        if (_viewsInitialized) ApplyAppearance(_appearance with { WordWrap = WordWrapMenu.IsChecked });
    }
    private void OnWhitespace(object sender, RoutedEventArgs e)
    {
        if (_viewsInitialized) ApplyAppearance(_appearance with { ShowWhitespace = WhitespaceMenu.IsChecked });
    }
    private void OnDarkMode(object sender, RoutedEventArgs e)
    {
        if (_viewsInitialized) UpdateTheme();
    }
    private void OnZoomIn(object sender, RoutedEventArgs e) => ChangeZoom(10);
    private void OnZoomOut(object sender, RoutedEventArgs e) => ChangeZoom(-10);
    private void OnZoomReset(object sender, RoutedEventArgs e) => SetZoom(100);

    private void ChangeZoom(int delta) => SetZoom(_appearance.ZoomPercent + delta);
    private void SetZoom(int percent) => ApplyAppearance(_appearance with { ZoomPercent = Math.Clamp(percent, MinimumZoom, MaximumZoom) });

    private void OnZoomWheel(object sender, MouseWheelEventArgs e)
    {
        if (_files.IsBusy || Keyboard.Modifiers != ModifierKeys.Control || e.Delta == 0)
            return;
        if (!LeftEditor.IsMouseOver && !RightEditor.IsMouseOver && !ReviewSurface.IsMouseOver)
            return;
        ChangeZoom(e.Delta > 0 ? 10 : -10);
        e.Handled = true;
    }

    private void OnFind(object sender, RoutedEventArgs e) => OpenFind(_activeSide);
    private void OnFindLeft(object sender, RoutedEventArgs e) => OpenFind(ComparisonSide.Left);
    private void OnFindRight(object sender, RoutedEventArgs e) => OpenFind(ComparisonSide.Right);
    private void OnFindNext(object sender, RoutedEventArgs e) => ContinueFind(true);
    private void OnFindPrevious(object sender, RoutedEventArgs e) => ContinueFind(false);
    private void OnCloseFind(object sender, RoutedEventArgs e) => CloseFind(true);

    private void OpenFind(ComparisonSide side, bool selectQuery = true)
    {
        bool wasOpen = IsFindOpen;
        bool changedSide = FindSideCombo.SelectedIndex != (side == ComparisonSide.Left ? 0 : 1);
        if (changedSide)
            ClearFindSelection();
        if (_reviewMode)
            SetAlignedView(false);
        _updatingFind = true;
        try
        {
            FindSideCombo.SelectedIndex = side == ComparisonSide.Left ? 0 : 1;
            _activeSide = side;
            var editor = FindEditor;
            if (selectQuery && !wasOpen && editor.SelectionLength is > 0 and <= 1024 &&
                editor.SelectedText.IndexOfAny(['\r', '\n', '\u0085', '\u2028', '\u2029']) < 0)
                FindTextBox.Text = editor.SelectedText;
            FindBar.Visibility = Visibility.Visible;
        }
        finally
        {
            _updatingFind = false;
        }

        if (selectQuery)
        {
            if (!wasOpen || changedSide)
                FindMatch(true, false);
            FindTextBox.Focus();
            FindTextBox.SelectAll();
        }
    }

    private void CloseFind(bool restoreFocus)
    {
        if (!IsFindOpen)
            return;
        FindBar.Visibility = Visibility.Collapsed;
        if (restoreFocus)
            FindEditor.TextArea.Focus();
    }

    private void OnFindSideChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_viewsInitialized || _updatingFind || !IsFindOpen)
            return;
        ClearFindSelection();
        _activeSide = FindSideCombo.SelectedIndex == 1 ? ComparisonSide.Right : ComparisonSide.Left;
        FindMatch(true, false);
    }

    private void OnFindQueryChanged(object sender, RoutedEventArgs e)
    {
        if (_viewsInitialized && !_updatingFind && IsFindOpen)
            FindMatch(true, false);
    }

    private void OnFindDocumentChanged(object? sender, EventArgs e)
    {
        if (_lastFindMatch is { } match && ReferenceEquals(sender, match.Editor))
            _lastFindMatch = null;
        if (IsFindOpen && ReferenceEquals(sender, FindEditor))
            SetFindStatus(FindTextBox.Text.Length == 0 ? "Enter search text" : "Press F3 to find");
    }

    private void ContinueFind(bool forward)
    {
        if (!IsFindOpen)
        {
            OpenFind(_activeSide, false);
            if (FindTextBox.Text.Length == 0)
            {
                SetFindStatus("Enter search text");
                FindTextBox.Focus();
                return;
            }
        }
        FindMatch(forward, true);
    }

    private void FindMatch(bool forward, bool advance)
    {
        string query = FindTextBox.Text;
        if (query.Length == 0)
        {
            ClearFindSelection();
            SetFindStatus("Enter search text");
            return;
        }

        var editor = FindEditor;
        bool matchCase = FindCaseCheck.IsChecked == true;
        int start = editor.SelectionStart;
        // Follow the current caret or selection. An existing match advances
        // by one source position, so overlapping matches work in both directions.
        if (advance && forward && editor.SelectionLength == query.Length &&
            string.Equals(editor.SelectedText, query, matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
            start++;

        if (TextSearch.Find(editor.Text, query, start, forward, matchCase) is not { } match)
        {
            ClearFindSelection();
            SetFindStatus("No matches");
            return;
        }
        _pendingReveal = null;
        WithoutScrollLink(() => editor.SelectMatch(match.Range));
        _lastFindMatch = (editor, match.Range.Start, match.Range.Length);
        SetFindStatus(match.Wrapped ? "Match (wrapped)" : "Match found");
    }

    private void ClearFindSelection()
    {
        if (_lastFindMatch is { } match && match.Editor.SelectionStart == match.Start && match.Editor.SelectionLength == match.Length)
            match.Editor.TextArea.ClearSelection();
        _lastFindMatch = null;
    }

    private void SetFindStatus(string text)
    {
        FindStatus.Text = text;
        AnnounceChange(FindStatus, text, ref _lastFindStatus);
    }

    private bool HandleViewShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.F && modifiers == ModifierKeys.Control)
            OpenFind(_activeSide);
        else if (key == Key.F3 && modifiers is ModifierKeys.None or ModifierKeys.Shift)
            ContinueFind(modifiers == ModifierKeys.None);
        else if (IsFindOpen && key == Key.Escape && modifiers == ModifierKeys.None)
            CloseFind(true);
        else if (IsFindOpen && FindTextBox.IsKeyboardFocusWithin && key == Key.Enter && modifiers is ModifierKeys.None or ModifierKeys.Shift)
            ContinueFind(modifiers == ModifierKeys.None);
        else if (key is Key.OemPlus or Key.Add && modifiers is ModifierKeys.Control or (ModifierKeys.Control | ModifierKeys.Shift))
            ChangeZoom(10);
        else if (key is Key.OemMinus or Key.Subtract && modifiers == ModifierKeys.Control)
            ChangeZoom(-10);
        else if (key is Key.D0 or Key.NumPad0 && modifiers == ModifierKeys.Control)
            SetZoom(100);
        else
            return false;
        return true;
    }
}
