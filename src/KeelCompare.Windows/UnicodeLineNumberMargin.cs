using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;

namespace KeelCompare.Windows;

internal readonly record struct VisibleLineNumber(int Number, int Offset, double Top, double Height);

/// <summary>Draws original physical line numbers on the first visual row of each line.</summary>
internal sealed class UnicodeLineNumberMargin : FrameworkElement
{
    private static readonly Typeface Typeface = new("Consolas");
    private readonly ComparisonEditor _editor;
    private readonly UnicodeLineBreaks _breaks;
    private PreviewAppearance _appearance = PreviewAppearance.Default;
    private int _digits = 1;

    public UnicodeLineNumberMargin(ComparisonEditor editor, UnicodeLineBreaks breaks)
    {
        _editor = editor;
        _breaks = breaks;
        ClipToBounds = true;
        IsHitTestVisible = false;
        var view = _editor.TextArea.TextView;
        view.VisualLinesChanged += (_, _) => InvalidateVisual();
        view.ScrollOffsetChanged += (_, _) => InvalidateVisual();
        UpdateWidth();
    }

    public void UpdateAppearance(PreviewAppearance appearance)
    {
        _appearance = appearance;
        UpdateWidth();
        InvalidateVisual();
    }

    public void OnDocumentChanged()
    {
        int digits = _editor.PhysicalLineCount.ToString(CultureInfo.InvariantCulture).Length;
        if (_digits != digits)
        {
            _digits = digits;
            UpdateWidth();
        }
        InvalidateVisual();
    }

    private void UpdateWidth() => Width = Math.Max(24, Math.Ceiling(_appearance.NumberFontSize * (_digits * 0.68 + 1)));

    internal IEnumerable<VisibleLineNumber> VisibleNumbers()
    {
        var view = _editor.TextArea.TextView;
        if (!view.VisualLinesValid)
            yield break;

        double viewportTop = view.VerticalOffset;
        double viewportBottom = viewportTop + view.ActualHeight;
        foreach (var visual in view.VisualLines)
        {
            var line = visual.FirstDocumentLine;
            if (visual.VisualTop >= viewportBottom)
                yield break;

            var initial = Position(visual, line.Offset, line.LineNumber + _breaks.CountBefore(line.Offset));
            if (initial.Top < view.ActualHeight && initial.Top + initial.Height > 0)
                yield return initial;

            // Skip Unicode breaks above the first displayed wrapped row.
            int first = line.Offset;
            if (visual.VisualTop < viewportTop)
            {
                var topLine = visual.GetTextLineByVisualYPosition(Math.Min(viewportTop, visual.VisualTop + visual.Height - 0.01));
                int column = visual.GetTextLineVisualStartColumn(topLine);
                first = Math.Max(first, line.Offset + visual.GetRelativeOffset(column) - 1);
            }
            for (int index = _breaks.CountBefore(first); index < _breaks.Count && _breaks[index] < line.EndOffset; index++)
            {
                int offset = _breaks[index] + 1;
                var number = Position(visual, offset, line.LineNumber + index + 1);
                if (number.Top + viewportTop >= viewportBottom)
                    break;
                if (number.Top + number.Height > 0)
                    yield return number;
            }
        }

        VisibleLineNumber Position(VisualLine visual, int offset, int number)
        {
            int column = visual.GetVisualColumn(offset - visual.FirstDocumentLine.Offset);
            double top = visual.GetVisualPosition(column, VisualYPosition.LineTop).Y - viewportTop;
            return new VisibleLineNumber(number, offset, top, visual.GetTextLine(column).Height);
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var number in VisibleNumbers())
        {
            var text = new FormattedText(number.Number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface, _appearance.NumberFontSize, _appearance.Palette.Muted, dpi);
            drawingContext.DrawText(text, new Point(ActualWidth - text.Width - 4 * _appearance.Scale,
                number.Top + (number.Height - text.Height) / 2));
        }
    }
}
