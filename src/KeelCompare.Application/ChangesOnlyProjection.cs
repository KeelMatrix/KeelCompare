namespace KeelCompare.Application;

/// <summary>Compresses unchanged alignment runs while retaining context and original row indices.</summary>
public sealed class ChangesOnlyProjection
{
    public const int ContextRows = 3;
    public readonly record struct Entry(int Row, int HiddenCount);
    private readonly record struct Span(int Row, int Count, int Index, bool Hidden)
    {
        public int DisplayCount => Hidden ? 1 : Count;
    }

    private readonly List<(int Start, int Count)> _gaps = [];
    private readonly HashSet<int> _expanded = [];
    private readonly List<Span> _spans = [];
    private readonly int _rowCount;

    public ChangesOnlyProjection(LineAlignment alignment)
    {
        _rowCount = alignment.Rows.Length;
        int start = 0;
        while (start < _rowCount)
        {
            if (alignment.Rows[start].ChangeIndex >= 0)
            {
                start++;
                continue;
            }
            int end = start + 1;
            while (end < _rowCount && alignment.Rows[end].ChangeIndex < 0)
                end++;
            int first = start + (start > 0 ? ContextRows : 0);
            int last = end - (end < _rowCount ? ContextRows : 0);
            if (last > first)
                _gaps.Add((first, last - first));
            start = end;
        }
        Rebuild();
    }

    public int Count { get; private set; }
    public bool HasExpandedContext => _expanded.Count != 0;

    public bool Expand(int row)
    {
        if (!_gaps.Any(gap => gap.Start == row) || !_expanded.Add(row))
            return false;
        Rebuild();
        return true;
    }

    public void CollapseAll()
    {
        if (_expanded.Count == 0)
            return;
        _expanded.Clear();
        Rebuild();
    }

    public Entry At(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        var span = Find(index, false);
        return span.Hidden ? new Entry(span.Row, span.Count) : new Entry(span.Row + index - span.Index, 0);
    }

    public int IndexOfRow(int row)
    {
        if (Count == 0)
            return -1;
        row = Math.Clamp(row, 0, _rowCount - 1);
        var span = Find(row, true);
        return span.Hidden ? span.Index : span.Index + row - span.Row;
    }

    private Span Find(int position, bool byRow)
    {
        int low = 0, high = _spans.Count;
        while (low < high)
        {
            int middle = low + (high - low) / 2;
            var span = _spans[middle];
            int end = byRow ? span.Row + span.Count : span.Index + span.DisplayCount;
            if (position < end)
                high = middle;
            else
                low = middle + 1;
        }
        return _spans[low];
    }

    private void Rebuild()
    {
        _spans.Clear();
        Count = 0;
        int row = 0;
        foreach (var gap in _gaps)
        {
            if (_expanded.Contains(gap.Start))
                continue;
            Add(row, gap.Start - row, false);
            Add(gap.Start, gap.Count, true);
            row = gap.Start + gap.Count;
        }
        Add(row, _rowCount - row, false);

        void Add(int start, int count, bool hidden)
        {
            if (count == 0)
                return;
            var span = new Span(start, count, Count, hidden);
            _spans.Add(span);
            Count += span.DisplayCount;
        }
    }
}
