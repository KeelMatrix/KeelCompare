using System.Collections.Immutable;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KeelCompare.Application;
using KeelCompare.Core;
using TextChange = KeelCompare.Core.TextChange;

namespace KeelCompare.Windows;

public sealed class AlignedRowPresenter : Grid
{
    public static readonly DependencyProperty DetailsProperty = DependencyProperty.Register(nameof(Details),
        typeof(ImmutableDictionary<int, ImmutableArray<TextChange>>), typeof(AlignedRowPresenter),
        new PropertyMetadata(ImmutableDictionary<int, ImmutableArray<TextChange>>.Empty, OnDetailsChanged));

    public static readonly DependencyProperty SelectedChangeIndexProperty = DependencyProperty.Register(
        nameof(SelectedChangeIndex), typeof(int), typeof(AlignedRowPresenter), new PropertyMetadata(-1, OnSelectionChanged));

    public static readonly DependencyProperty AppearanceProperty = DependencyProperty.Register(nameof(Appearance),
        typeof(PreviewAppearance), typeof(AlignedRowPresenter),
        new PropertyMetadata(PreviewAppearance.Default, (target, _) => ((AlignedRowPresenter)target).Refresh()));

    private readonly Cell _left = new();
    private readonly Cell _right = new();
    private readonly Border _selection = new() { IsHitTestVisible = false, BorderThickness = new Thickness(1) };
    private readonly Border _divider = new();
    private readonly Button _context = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(8, 2, 8, 2) };

    public AlignedRowPresenter()
    {
        MinHeight = 25;
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        ColumnDefinitions.Add(new ColumnDefinition());
        Children.Add(_left.Root);
        SetColumn(_right.Root, 2);
        Children.Add(_right.Root);
        SetColumn(_divider, 1);
        Children.Add(_divider);
        SetColumnSpan(_selection, 3);
        Children.Add(_selection);
        SetColumnSpan(_context, 3);
        Children.Add(_context);
        _context.Click += OnContextClick;
        DataContextChanged += (_, _) => Refresh();
    }

    private void OnContextClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ReviewRow { HiddenCount: > 0 } gap)
            return;
        for (DependencyObject? parent = this; parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is AlignedReview review)
            {
                review.ExpandContext(gap.Index);
                break;
            }
        }
    }

    public ImmutableDictionary<int, ImmutableArray<TextChange>> Details
    {
        get => (ImmutableDictionary<int, ImmutableArray<TextChange>>)GetValue(DetailsProperty);
        set => SetValue(DetailsProperty, value);
    }

    public int SelectedChangeIndex
    {
        get => (int)GetValue(SelectedChangeIndexProperty);
        set => SetValue(SelectedChangeIndexProperty, value);
    }

    public PreviewAppearance Appearance
    {
        get => (PreviewAppearance)GetValue(AppearanceProperty);
        set => SetValue(AppearanceProperty, value);
    }

    private static void OnDetailsChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        var presenter = (AlignedRowPresenter)target;
        if (presenter.DataContext is not ReviewRow item || item.Row.ChangeIndex < 0)
            return;

        var oldDetails = (ImmutableDictionary<int, ImmutableArray<TextChange>>)args.OldValue;
        var newDetails = (ImmutableDictionary<int, ImmutableArray<TextChange>>)args.NewValue;
        if (oldDetails.GetValueOrDefault(item.Row.ChangeIndex, []) != newDetails.GetValueOrDefault(item.Row.ChangeIndex, []))
            presenter.Refresh();
    }

    private static void OnSelectionChanged(DependencyObject target, DependencyPropertyChangedEventArgs args) =>
        ((AlignedRowPresenter)target).UpdateSelection();

    private void Refresh()
    {
        var appearance = Appearance;
        MinHeight = Math.Max(20, 25 * appearance.Scale);
        _divider.Background = appearance.Palette.Border;
        bool hidden = DataContext is ReviewRow { HiddenCount: > 0 };
        _context.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
        _left.Root.Visibility = _right.Root.Visibility = _divider.Visibility = hidden ? Visibility.Collapsed : Visibility.Visible;
        if (hidden && DataContext is ReviewRow gap)
        {
            _context.Content = $"Show {gap.HiddenCount:N0} hidden context rows";
            _context.FontSize = appearance.FontSize;
            _left.Clear(appearance);
            _right.Clear(appearance);
            UpdateSelection();
            return;
        }
        if (DataContext is not ReviewRow item)
        {
            _left.Clear(appearance);
            _right.Clear(appearance);
            UpdateSelection();
            return;
        }

        var row = item.Row;
        var alignment = item.Alignment;
        var changes = Details.GetValueOrDefault(row.ChangeIndex, []);
        bool showEndings = appearance.ShowWhitespace || EndingsDiffer(alignment, row);
        DrawCell(_left, alignment.Left, row.LeftLine, row.Kind, changes, true, showEndings, appearance);
        DrawCell(_right, alignment.Right, row.RightLine, row.Kind, changes, false, showEndings, appearance);
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        _selection.BorderBrush = DataContext is ReviewRow item && item.Row.ChangeIndex >= 0 &&
            item.Row.ChangeIndex == SelectedChangeIndex
            ? Appearance.Palette.SelectedInk : Brushes.Transparent;
    }

    private static bool EndingsDiffer(LineAlignment alignment, AlignedRow row)
    {
        if (row.Kind != AlignedRowKind.Replaced || row.LeftLine < 0 || row.RightLine < 0)
            return false;
        var left = alignment.Left.Lines[row.LeftLine].Ending;
        var right = alignment.Right.Lines[row.RightLine].Ending;
        if (alignment.Comparison.Options.IgnoreLineEndings)
            return (left.Length == 0) != (right.Length == 0);
        return !alignment.Left.Text.AsSpan(left.Start, left.Length)
            .SequenceEqual(alignment.Right.Text.AsSpan(right.Start, right.Length));
    }

    private static void DrawCell(Cell cell, TextLineIndex index, int lineNumber, AlignedRowKind kind,
        ImmutableArray<TextChange> changes, bool left, bool showEnding, PreviewAppearance appearance)
    {
        var palette = appearance.Palette;
        cell.ApplyAppearance(appearance);
        cell.Number.Text = lineNumber < 0 ? "—" : (lineNumber + 1).ToString(CultureInfo.InvariantCulture);
        cell.Root.Background = lineNumber < 0 ? palette.GapFill : kind switch
        {
            AlignedRowKind.Added => palette.AddedFill,
            AlignedRowKind.Removed => palette.RemovedFill,
            AlignedRowKind.Replaced => palette.Header,
            _ => palette.Surface
        };
        cell.Marker.Foreground = kind switch
        {
            AlignedRowKind.Added => palette.AddedInk,
            AlignedRowKind.Removed => palette.RemovedInk,
            AlignedRowKind.Replaced => palette.ReplacedInk,
            _ => palette.Muted
        };
        cell.Marker.Text = kind switch
        {
            AlignedRowKind.Added => "+",
            AlignedRowKind.Removed => "−",
            AlignedRowKind.Replaced => "~",
            _ => string.Empty
        };
        if (lineNumber < 0)
        {
            cell.Text.SetContent(string.Empty, [], null, appearance);
            AutomationProperties.SetName(cell.Number, left ? "Left alignment gap" : "Right alignment gap");
            return;
        }

        var line = index.Lines[lineNumber];
        var highlights = new List<TextRange>();
        int position = line.Start;
        int first = kind == AlignedRowKind.Replaced ? FirstDetail(changes, left, position) : changes.Length;
        for (int i = first; i < changes.Length; i++)
        {
            var range = left ? changes[i].Left : changes[i].Right;
            if (range.Start >= line.ContentEnd)
                break;

            int start = Math.Max(position, range.Start);
            int end = Math.Min(line.ContentEnd, range.End);
            if (end <= start)
                continue;

            highlights.Add(new TextRange(start - line.Start, end - start));
            position = end;
        }
        string endingLabel = showEnding ? $"  [{ComparisonReport.EndingLabel(index, line)}]" : string.Empty;
        cell.Text.SetContent(index.Text.Substring(line.Start, line.Content.Length), highlights,
            left ? palette.RemovedDetail : palette.AddedDetail, appearance, endingLabel);
        AutomationProperties.SetName(cell.Number, $"{(left ? "Left" : "Right")} line {lineNumber + 1}");
    }

    private static int FirstDetail(ImmutableArray<TextChange> changes, bool left, int offset)
    {
        int a = 0, b = changes.Length;
        while (a < b)
        {
            int middle = a + (b - a) / 2;
            var range = left ? changes[middle].Left : changes[middle].Right;
            if (range.End <= offset)
                a = middle + 1;
            else
                b = middle;
        }
        return a;
    }

    private sealed class Cell
    {
        public Grid Root { get; } = new();
        public TextBlock Number { get; } = new()
        {
            TextAlignment = TextAlignment.Right, Margin = new Thickness(3, 3, 4, 0)
        };
        public TextBlock Marker { get; } = new()
        {
            TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 2, 0, 0)
        };
        public ReviewTextElement Text { get; } = new()
        {
            Margin = new Thickness(3, 2, 6, 3)
        };

        public Cell()
        {
            Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
            Root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            Root.ColumnDefinitions.Add(new ColumnDefinition());
            Root.Children.Add(Number);
            SetColumn(Marker, 1);
            Root.Children.Add(Marker);
            SetColumn(Text, 2);
            Root.Children.Add(Text);
        }

        public void ApplyAppearance(PreviewAppearance appearance)
        {
            Number.Foreground = appearance.Palette.Muted;
            Number.FontSize = appearance.NumberFontSize;
            Marker.FontSize = appearance.FontSize;
            Root.ColumnDefinitions[0].Width = new GridLength(Math.Max(36, 52 * appearance.Scale));
            Root.ColumnDefinitions[1].Width = new GridLength(Math.Max(16, 18 * appearance.Scale));
        }

        public void Clear(PreviewAppearance appearance)
        {
            ApplyAppearance(appearance);
            Number.Text = string.Empty;
            Marker.Text = string.Empty;
            Text.SetContent(string.Empty, [], null, appearance);
            Root.Background = appearance.Palette.Surface;
            AutomationProperties.SetName(Number, string.Empty);
        }
    }
}
