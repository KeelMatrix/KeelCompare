using System.Collections;
using System.Collections.Immutable;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KeelCompare.Application;
using KeelCompare.Core;
using TextChange = KeelCompare.Core.TextChange;

namespace KeelCompare.Windows;

/// <summary>A virtualized, read-only review of original lines arranged in matching rows.</summary>
public sealed class AlignedReview : ListBox
{
    public static readonly DependencyProperty DetailsProperty = DependencyProperty.Register(nameof(Details),
        typeof(ImmutableDictionary<int, ImmutableArray<TextChange>>), typeof(AlignedReview),
        new PropertyMetadata(ImmutableDictionary<int, ImmutableArray<TextChange>>.Empty));

    public static readonly DependencyProperty SelectedChangeIndexProperty = DependencyProperty.Register(
        nameof(SelectedChangeIndex), typeof(int), typeof(AlignedReview), new PropertyMetadata(-1));

    public static readonly DependencyProperty AppearanceProperty = DependencyProperty.Register(nameof(Appearance),
        typeof(PreviewAppearance), typeof(AlignedReview), new PropertyMetadata(PreviewAppearance.Default));

    private LineAlignment? _alignment;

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

    internal void Update(LineAlignment? alignment, ImmutableDictionary<int, ImmutableArray<TextChange>> details,
        int selectedIndex)
    {
        if (_alignment != alignment)
        {
            _alignment = alignment;
            ItemsSource = alignment is null ? null : new AlignmentItems(alignment);
        }
        Details = details;
        SelectedChangeIndex = selectedIndex;
    }

    internal void RevealChange(int index)
    {
        if (_alignment is null)
            return;
        int row = _alignment.FirstRowOfChange(index);
        SelectedIndex = row;
        RevealRow(row);
    }

    internal void RevealRow(int row)
    {
        if (Items.Count > 0)
            ScrollIntoView(Items[Math.Clamp(row, 0, Items.Count - 1)]);
    }

    internal IEnumerable<int> VisibleChangeIndices()
    {
        foreach (var container in RealizedRows())
        {
            if (container.Content is ReviewRow item && item.Alignment == _alignment && item.Row.ChangeIndex >= 0 &&
                IsInViewport(container))
                yield return item.Row.ChangeIndex;
        }
    }

    internal int FirstVisibleRow()
    {
        foreach (var container in RealizedRows())
        {
            if (container.Content is ReviewRow item && item.Alignment == _alignment && IsInViewport(container))
                return item.Index;
        }
        return 0;
    }

    private bool IsInViewport(ListBoxItem item)
    {
        double top = item.TranslatePoint(new Point(0, 0), this).Y;
        return item.ActualHeight > 0 && top < ActualHeight && top + item.ActualHeight > 0;
    }

    private IEnumerable<ListBoxItem> RealizedRows()
    {
        if (FindItemsPanel(this) is not { } panel)
            yield break;
        foreach (UIElement child in panel.Children)
        {
            if (child is ListBoxItem item)
                yield return item;
        }
    }

    private static VirtualizingStackPanel? FindItemsPanel(DependencyObject parent)
    {
        if (parent is VirtualizingStackPanel panel)
            return panel;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            if (FindItemsPanel(VisualTreeHelper.GetChild(parent, i)) is { } found)
                return found;
        }
        return null;
    }

    // WPF's collection view can index this list directly. Only realized rows
    // acquire view objects and text substrings, even for a large alignment.
    private sealed class AlignmentItems(LineAlignment alignment) : IList
    {
        public int Count => alignment.Rows.Length;
        public bool IsReadOnly => true;
        public bool IsFixedSize => true;
        public bool IsSynchronized => false;
        public object SyncRoot => this;
        public object? this[int index]
        {
            get
            {
                ArgumentOutOfRangeException.ThrowIfNegative(index);
                ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
                return new ReviewRow(alignment, index);
            }
            set => throw new NotSupportedException();
        }
        public int IndexOf(object? value) => value is ReviewRow row && row.Alignment == alignment ? row.Index : -1;
        public bool Contains(object? value) => IndexOf(value) >= 0;
        public void CopyTo(Array array, int index)
        {
            for (int i = 0; i < Count; i++)
                array.SetValue(this[i], index + i);
        }
        public IEnumerator GetEnumerator()
        {
            for (int i = 0; i < Count; i++)
                yield return this[i];
        }
        public int Add(object? value) => throw new NotSupportedException();
        public void Clear() => throw new NotSupportedException();
        public void Insert(int index, object? value) => throw new NotSupportedException();
        public void Remove(object? value) => throw new NotSupportedException();
        public void RemoveAt(int index) => throw new NotSupportedException();
    }
}

internal sealed record ReviewRow(LineAlignment Alignment, int Index)
{
    public AlignedRow Row => Alignment.Rows[Index];

    public override string ToString() =>
        $"Left {LineName(Row.LeftLine)}, right {LineName(Row.RightLine)}, {Row.Kind}";

    private static string LineName(int index) => index < 0 ? "gap" : $"line {index + 1}";
}
