using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using KeelCompare.Application;

namespace KeelCompare.Windows;

public partial class MainWindow
{
    private const int MinimumZoom = ViewPreferences.MinimumZoom;
    private const int MaximumZoom = ViewPreferences.MaximumZoom;
    private PreviewAppearance _appearance = PreviewAppearance.Default;
    private ResourceDictionary? _controlTheme;
    private bool _viewsInitialized;
    private bool _appearanceApplied;
    private int _appearanceRevision;
    private ComparisonEditor ActiveEditor => _activeSide == ComparisonSide.Left ? LeftEditor : RightEditor;

    private void InitializeViewControls()
    {
        if (_preferencesStore is not null)
        {
            var preferences = _preferencesStore.Load();
            DarkModeMenu.IsChecked = preferences.DarkMode;
            WordWrapMenu.IsChecked = preferences.WordWrap;
            WhitespaceMenu.IsChecked = preferences.ShowWhitespace;
            LinkScrollingCheck.IsChecked = preferences.LinkScrolling;
            KeepDraftsMenu.IsChecked = preferences.KeepDraftsOnClose;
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
            KeepDraftsOnClose = KeepDraftsMenu.IsChecked,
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
        checkBoxStyle.Setters.Add(new Setter(MarginProperty, new Thickness(0, 0, 12, 0)));
        checkBoxStyle.Setters.Add(new Setter(MinWidthProperty, 0.0));
        checkBoxStyle.Setters.Add(new Setter(MinHeightProperty, 24.0));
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

    private bool HandleViewShortcut(Key key, ModifierKeys modifiers)
    {
        if (HandleFindShortcut(key, modifiers))
            return true;
        if (key is Key.OemPlus or Key.Add && modifiers is ModifierKeys.Control or (ModifierKeys.Control | ModifierKeys.Shift))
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
