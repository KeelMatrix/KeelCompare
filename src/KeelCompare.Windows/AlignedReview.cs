using System.Collections;
using System.Collections.Immutable;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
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
    private ChangesOnlyProjection? _projection;
    private bool _changesOnly;
    private static readonly DependencyPropertyKey HasExpandedContextPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(HasExpandedContext), typeof(bool), typeof(AlignedReview), new PropertyMetadata(false));
    public static readonly DependencyProperty HasExpandedContextProperty = HasExpandedContextPropertyKey.DependencyProperty;
    public bool HasExpandedContext => (bool)GetValue(HasExpandedContextProperty);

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
            _projection = _changesOnly && alignment is not null ? new ChangesOnlyProjection(alignment) : null;
            RebuildItems();
        }
        Details = details;
        SelectedChangeIndex = selectedIndex;
    }

    internal void SetChangesOnly(bool enabled)
    {
        if (_changesOnly == enabled)
            return;
        _changesOnly = enabled;
        _projection = enabled && _alignment is not null ? new ChangesOnlyProjection(_alignment) : null;
        RebuildItems();
    }

    private void RebuildItems()
    {
        ItemsSource = _alignment is null ? null : new AlignmentItems(_alignment, _projection);
        SetValue(HasExpandedContextPropertyKey, _projection?.HasExpandedContext == true);
    }

    internal void ExpandContext(int row)
    {
        if (_projection is null || _projection.Count == 0 ||
            _projection.At(_projection.IndexOfRow(row)) is not { HiddenCount: > 0 } entry || entry.Row != row)
            return;
        ItemsSource = null;
        _projection.Expand(row);
        RebuildItems();
        RevealRow(row);
        SelectedIndex = _projection.IndexOfRow(row);
        var selected = SelectedItem;
        var focused = Keyboard.FocusedElement;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (IsVisible && Equals(SelectedItem, selected) && Keyboard.FocusedElement == focused &&
                ItemContainerGenerator.ContainerFromIndex(SelectedIndex) is ListBoxItem item)
                item.Focus();
        }));
    }

    internal void CollapseContext()
    {
        if (_projection?.HasExpandedContext != true)
            return;
        int row = FirstVisibleRow();
        ItemsSource = null;
        _projection.CollapseAll();
        RebuildItems();
        RevealRow(row);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && SelectedItem is ReviewRow { HiddenCount: > 0 } gap)
        {
            ExpandContext(gap.Index);
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }

    internal void RevealChange(int index)
    {
        if (_alignment is null)
            return;
        int row = _alignment.FirstRowOfChange(index);
        SelectedIndex = DisplayIndex(row);
        RevealRow(row);
    }

    internal void RevealRow(int row)
    {
        if (Items.Count > 0)
            ScrollIntoView(Items[DisplayIndex(row)]);
    }

    private int DisplayIndex(int row) => _projection?.IndexOfRow(row) ?? Math.Clamp(row, 0, Items.Count - 1);

    internal IEnumerable<int> VisibleChangeIndices()
    {
        foreach (var container in RealizedRows())
        {
            if (container.Content is ReviewRow { HiddenCount: 0 } item && item.Alignment == _alignment && item.Row.ChangeIndex >= 0 &&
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
    private sealed class AlignmentItems(LineAlignment alignment, ChangesOnlyProjection? projection) : IList
    {
        public int Count => projection?.Count ?? alignment.Rows.Length;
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
                var entry = projection?.At(index) ?? new ChangesOnlyProjection.Entry(index, 0);
                return new ReviewRow(alignment, entry.Row, entry.HiddenCount);
            }
            set => throw new NotSupportedException();
        }
        public int IndexOf(object? value)
        {
            if (value is not ReviewRow row || row.Alignment != alignment || row.Index < 0 || row.Index >= alignment.Rows.Length)
                return -1;
            int index = projection?.IndexOfRow(row.Index) ?? row.Index;
            return Equals(this[index], row) ? index : -1;
        }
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

internal sealed record ReviewRow(LineAlignment Alignment, int Index, int HiddenCount = 0)
{
    public AlignedRow Row => Alignment.Rows[Index];

    public override string ToString() =>
        HiddenCount > 0 ? $"Show {HiddenCount:N0} hidden context rows"
            : $"Left {LineName(Row.LeftLine)}, right {LineName(Row.RightLine)}, {Row.Kind}";

    private static string LineName(int index) => index < 0 ? "gap" : $"line {index + 1}";
}
