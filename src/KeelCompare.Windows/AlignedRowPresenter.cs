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

    private static readonly Brush RemovedFill = Brush(255, 235, 237);
    private static readonly Brush AddedFill = Brush(229, 246, 234);
    private static readonly Brush RemovedDetail = Brush(249, 180, 185);
    private static readonly Brush AddedDetail = Brush(166, 227, 184);
    private static readonly Brush GapFill = Brush(242, 245, 249);
    private static readonly Brush SelectedInk = Brush(29, 91, 193);
    private static readonly Brush MutedInk = Brush(82, 100, 122);

    private readonly Cell _left = new();
    private readonly Cell _right = new();
    private readonly Border _selection = new() { IsHitTestVisible = false, BorderThickness = new Thickness(1) };

    public AlignedRowPresenter()
    {
        MinHeight = 25;
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
        ColumnDefinitions.Add(new ColumnDefinition());
        Children.Add(_left.Root);
        SetColumn(_right.Root, 2);
        Children.Add(_right.Root);
        var divider = new Border { Background = GapFill };
        SetColumn(divider, 1);
        Children.Add(divider);
        SetColumnSpan(_selection, 3);
        Children.Add(_selection);
        DataContextChanged += (_, _) => Refresh();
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
        if (DataContext is not ReviewRow item)
        {
            _left.Clear();
            _right.Clear();
            UpdateSelection();
            return;
        }

        var row = item.Row;
        var alignment = item.Alignment;
        var changes = Details.GetValueOrDefault(row.ChangeIndex, []);
        bool showEndings = EndingsDiffer(alignment, row);
        DrawCell(_left, alignment.Left, row.LeftLine, row.Kind, changes, true, showEndings);
        DrawCell(_right, alignment.Right, row.RightLine, row.Kind, changes, false, showEndings);
        UpdateSelection();
    }

    private void UpdateSelection()
    {
        _selection.BorderBrush = DataContext is ReviewRow item && item.Row.ChangeIndex >= 0 &&
            item.Row.ChangeIndex == SelectedChangeIndex
            ? SelectedInk : Brushes.Transparent;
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
        ImmutableArray<TextChange> changes, bool left, bool showEnding)
    {
        cell.Number.Text = lineNumber < 0 ? "—" : (lineNumber + 1).ToString(CultureInfo.InvariantCulture);
        bool changed = kind is AlignedRowKind.Added or AlignedRowKind.Removed or AlignedRowKind.Replaced;
        cell.Root.Background = lineNumber < 0 ? GapFill : changed ? left ? RemovedFill : AddedFill : Brushes.White;
        cell.Marker.Text = kind switch
        {
            AlignedRowKind.Added => "+",
            AlignedRowKind.Removed => "−",
            AlignedRowKind.Replaced => "~",
            _ => string.Empty
        };
        if (lineNumber < 0)
        {
            cell.Text.SetContent(string.Empty, [], null);
            AutomationProperties.SetName(cell.Number, left ? "Left alignment gap" : "Right alignment gap");
            return;
        }

        var line = index.Lines[lineNumber];
        var highlights = new List<TextRange>();
        int position = line.Start;
        int first = FirstDetail(changes, left, position);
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
        string endingLabel = string.Empty;
        if (showEnding)
        {
            var ending = line.Ending;
            string label = index.Text.AsSpan(ending.Start, ending.Length) switch
            {
                "\r\n" => "CRLF", "\n" => "LF", "\r" => "CR", "\u0085" => "NEL",
                "\u2028" => "LS", "\u2029" => "PS", _ => "EOF"
            };
            endingLabel = $"  [{label}]";
        }
        cell.Text.SetContent(index.Text.Substring(line.Start, line.Content.Length), highlights,
            left ? RemovedDetail : AddedDetail, endingLabel);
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

    private static Brush Brush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    private sealed class Cell
    {
        public Grid Root { get; } = new();
        public TextBlock Number { get; } = new()
        {
            Foreground = MutedInk, TextAlignment = TextAlignment.Right, FontSize = 12, Margin = new Thickness(3, 3, 4, 0)
        };
        public TextBlock Marker { get; } = new()
        {
            Foreground = MutedInk, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 2, 0, 0)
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

        public void Clear()
        {
            Number.Text = string.Empty;
            Marker.Text = string.Empty;
            Text.SetContent(string.Empty, [], null);
            Root.Background = Brushes.White;
            AutomationProperties.SetName(Number, string.Empty);
        }
    }
}
