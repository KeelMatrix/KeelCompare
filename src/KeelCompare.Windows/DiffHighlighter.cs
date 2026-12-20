using System.Collections.Immutable;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using KeelCompare.Core;

namespace KeelCompare.Windows;

internal sealed class DiffHighlighter : IBackgroundRenderer
{
    private static readonly Brush RemovedFill = FrozenBrush(255, 235, 237);
    private static readonly Brush AddedFill = FrozenBrush(229, 246, 234);
    private static readonly Brush RemovedWord = FrozenBrush(249, 180, 185);
    private static readonly Brush AddedWord = FrozenBrush(166, 227, 184);
    private static readonly Brush RemovedInk = FrozenBrush(167, 42, 54);
    private static readonly Brush AddedInk = FrozenBrush(31, 112, 60);
    private static readonly Brush ReplacedInk = FrozenBrush(147, 93, 19);
    private static readonly Brush SelectedInk = FrozenBrush(29, 91, 193);
    private static readonly Pen SelectedBorder = FrozenPen(SelectedInk);
    private static readonly Typeface MarkerTypeface = new("Segoe UI");

    private readonly TextView _view;
    private ComparisonResult? _comparison;
    private ImmutableDictionary<int, ImmutableArray<TextChange>> _details =
        ImmutableDictionary<int, ImmutableArray<TextChange>>.Empty;
    private int _selectedIndex = -1;
    private bool _isLeft;

    public DiffHighlighter(TextView view)
    {
        _view = view;
        Margin = new MarkerMargin(this);
        view.VisualLinesChanged += (_, _) => Margin.InvalidateVisual();
        view.ScrollOffsetChanged += (_, _) => Margin.InvalidateVisual();
    }

    public FrameworkElement Margin { get; }
    public KnownLayer Layer => KnownLayer.Background;
    public event Action<int>? MarkerSelected;

    internal bool SelectMarkerAt(double y)
    {
        foreach (var marker in VisibleMarkers())
        {
            if (y >= marker.Top && y < marker.Top + marker.Height)
            {
                MarkerSelected?.Invoke(marker.Index);
                return true;
            }
        }
        return false;
    }

    public void Update(ComparisonResult? comparison, int selectedIndex,
        ImmutableDictionary<int, ImmutableArray<TextChange>> details, bool isLeft)
    {
        if (_comparison == comparison && _selectedIndex == selectedIndex && _details == details && _isLeft == isLeft)
            return;

        _comparison = comparison;
        _selectedIndex = selectedIndex;
        _details = details;
        _isLeft = isLeft;
        _view.InvalidateLayer(Layer);
        Margin.InvalidateVisual();
    }

    public void Draw(TextView textView, DrawingContext drawingContext)
    {
        if (_comparison is null || !TryGetViewport(out int first, out int last))
            return;

        foreach (var (index, change, range) in VisibleBlocks(first, last))
        {
            if (range.Length == 0)
            {
                DrawGap(drawingContext, range.Start, index == _selectedIndex ? SelectedInk : Ink(change));
            }
            else
            {
                DrawRange(drawingContext, range, _isLeft ? RemovedFill : AddedFill,
                    index == _selectedIndex ? SelectedBorder : null, true);
            }

            if (_details.TryGetValue(index, out var details))
                DrawDetails(drawingContext, details, first, last);
        }
    }

    private void DrawDetails(DrawingContext context, ImmutableArray<TextChange> changes, int first, int last)
    {
        var viewport = new Rect(0, 0, _view.ActualWidth, _view.ActualHeight);
        var fill = _isLeft ? RemovedWord : AddedWord;
        int startIndex = FirstVisibleIndex(changes.Length, index => WordRange(changes[index]), first);
        for (int index = startIndex; index < changes.Length; index++)
        {
            var range = WordRange(changes[index]);
            if (range.Start > last)
                break;
            if (range.Length == 0 || range.End > _view.Document.TextLength)
                continue;

            // A very long logical line may have thousands of changed spans
            // outside the horizontal viewport. Do not construct or draw paths for them.
            var segment = new TextSegment { StartOffset = range.Start, Length = range.Length };
            foreach (var rectangle in BackgroundGeometryBuilder.GetRectsForSegment(_view, segment))
            {
                if (viewport.IntersectsWith(rectangle))
                    context.DrawRoundedRectangle(fill, null, rectangle, 2, 2);
            }
        }
    }

    public IEnumerable<int> VisibleChangeIndices()
    {
        if (_comparison is null || !TryGetViewport(out int first, out int last))
            yield break;
        foreach (var (index, _, _) in VisibleBlocks(first, last))
            yield return index;
    }

    private bool TryGetViewport(out int first, out int last)
    {
        first = last = 0;
        if (!_view.VisualLinesValid || _view.VisualLines.Count == 0)
            return false;

        first = _view.VisualLines[0].FirstDocumentLine.Offset;
        var finalLine = _view.VisualLines[^1].LastDocumentLine;
        last = finalLine.Offset + finalLine.TotalLength;
        return true;
    }

    private IEnumerable<(int Index, LineChange Change, TextRange Range)> VisibleBlocks(int first, int last)
    {
        var changes = _comparison!.Changes;
        int startIndex = FirstVisibleIndex(changes.Length, index => BlockRange(changes[index]), first);
        for (int index = startIndex; index < changes.Length; index++)
        {
            var change = changes[index];
            var range = BlockRange(change);
            if (range.Start > last || (range.Start == last &&
                (range.Length > 0 || VisibleLineAt(range.Start) is null)))
                yield break;
            yield return (index, change, range);
        }
    }

    // Ranges are in document order. A zero-length edit at the viewport boundary
    // is still visible and represents a missing block.
    private static int FirstVisibleIndex(int count, Func<int, TextRange> rangeAt, int startOffset)
    {
        int first = 0, end = count;
        while (first < end)
        {
            int middle = first + (end - first) / 2;
            var range = rangeAt(middle);
            if (range.End < startOffset || (range.End == startOffset && range.Length != 0))
                first = middle + 1;
            else
                end = middle;
        }
        return first;
    }

    private TextRange BlockRange(LineChange change) => _isLeft ? change.Left.Text : change.Right.Text;
    private TextRange WordRange(TextChange change) => _isLeft ? change.Left : change.Right;

    private void DrawRange(DrawingContext context, TextRange range, Brush fill, Pen? border, bool wholeLine)
    {
        if (range.End > _view.Document.TextLength)
            return;

        var builder = new BackgroundGeometryBuilder
        {
            AlignToWholePixels = true,
            ExtendToFullWidthAtLineEnd = wholeLine,
            CornerRadius = wholeLine ? 0 : 2
        };
        builder.AddSegment(_view, new TextSegment { StartOffset = range.Start, Length = range.Length });
        if (builder.CreateGeometry() is { } geometry)
            context.DrawGeometry(fill, border, geometry);
    }

    private VisualLine? VisibleLineAt(int offset)
    {
        if (offset > _view.Document.TextLength)
            return null;
        var line = _view.Document.GetLineByOffset(offset);
        return _view.GetVisualLine(line.LineNumber);
    }

    private double GapY(VisualLine line, int offset)
    {
        double y = line.VisualTop - _view.VerticalOffset;
        // A missing final block follows an unterminated last line.
        if (offset == _view.Document.TextLength && line.LastDocumentLine.Length > 0)
            y += line.Height - 2;
        return y;
    }

    private void DrawGap(DrawingContext context, int offset, Brush brush)
    {
        if (VisibleLineAt(offset) is { } line)
            context.DrawRectangle(brush, null, new Rect(0, GapY(line, offset), Math.Max(0, _view.ActualWidth), 2));
    }

    private static Brush Ink(LineChange change) =>
        change.Left.Count == 0 ? AddedInk : change.Right.Count == 0 ? RemovedInk : ReplacedInk;

    private static string Symbol(LineChange change) =>
        change.Left.Count == 0 ? "+" : change.Right.Count == 0 ? "−" : "~";

    private void DrawMargin(DrawingContext context, FrameworkElement margin)
    {
        // Transparent space also participates in hit testing, so the entire
        // row of a visible marker can be clicked.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(margin.RenderSize));
        foreach (var marker in VisibleMarkers())
        {
            var text = new FormattedText(Symbol(marker.Change), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MarkerTypeface, 14, Ink(marker.Change), VisualTreeHelper.GetDpi(margin).PixelsPerDip);
            if (marker.Index == _selectedIndex)
                context.DrawRectangle(SelectedInk, null, new Rect(0, marker.Top, 2, marker.Height));

            context.DrawText(text, new Point((margin.ActualWidth - text.Width) / 2,
                marker.Top + (marker.Height - text.Height) / 2));
        }
    }

    private IEnumerable<(int Index, LineChange Change, double Top, double Height)> VisibleMarkers()
    {
        if (_comparison is null || !TryGetViewport(out int first, out int last))
            yield break;
        foreach (var (index, change, range) in VisibleBlocks(first, last))
        {
            var line = VisibleLineAt(Math.Max(range.Start, first));
            if (line is null)
                continue;
            yield return (index, change, line.VisualTop - _view.VerticalOffset, line.Height);
        }
    }

    private static Brush FrozenBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Brush brush)
    {
        var pen = new Pen(brush, 1.5);
        pen.Freeze();
        return pen;
    }

    private sealed class MarkerMargin : FrameworkElement
    {
        private readonly DiffHighlighter _owner;

        public MarkerMargin(DiffHighlighter owner)
        {
            _owner = owner;
            Width = 22;
            ClipToBounds = true;
            ToolTip = "Click a change marker to select its block";
        }

        protected override void OnRender(DrawingContext drawingContext) =>
            _owner.DrawMargin(drawingContext, this);

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (_owner.SelectMarkerAt(e.GetPosition(this).Y))
                e.Handled = true;
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            double y = e.GetPosition(this).Y;
            Cursor = _owner.VisibleMarkers().Any(marker => y >= marker.Top && y < marker.Top + marker.Height)
                ? Cursors.Hand : Cursors.Arrow;
            base.OnMouseMove(e);
        }
    }
}
