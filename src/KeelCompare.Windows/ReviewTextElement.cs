using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using KeelCompare.Core;

namespace KeelCompare.Windows;

/// <summary>Formats review text directly from spans, avoiding a WPF Run element for every edit.</summary>
internal sealed class ReviewTextElement : FrameworkElement
{
    private static readonly Typeface Monospace = new(new FontFamily("Cascadia Mono, Consolas"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private string _text = string.Empty;
    private string _accessibleText = string.Empty;
    private PreviewAppearance _appearance = PreviewAppearance.Default;
    private List<StyledSpan> _spans = [];
    private Brush? _highlight;
    private DrawingGroup? _drawing;
    private double _formattedWidth = -1;
    private double _formattedDpi;
    private Size _desired;

    public void SetContent(string text, IReadOnlyList<TextRange> highlights, Brush? highlight,
        PreviewAppearance appearance, string endingLabel = "")
    {
        _appearance = appearance;
        _accessibleText = text + endingLabel;
        // Display substitutions have the same UTF-16 length as the original,
        // so the comparison's highlight ranges still address the correct runs.
        _text = (appearance.ShowWhitespace ? text.Replace(' ', '·').Replace('\t', '→').Replace('\u00A0', '⍽') : text) + endingLabel;
        _highlight = highlight;
        _spans = [];
        int position = 0;
        foreach (var range in highlights)
        {
            if (range.Start > position)
                _spans.Add(new StyledSpan(range.Start, RunStyle.Normal));
            _spans.Add(new StyledSpan(range.End, RunStyle.Highlight));
            position = range.End;
        }
        if (position < text.Length)
            _spans.Add(new StyledSpan(text.Length, RunStyle.Normal));
        if (endingLabel.Length > 0)
            _spans.Add(new StyledSpan(_text.Length, RunStyle.Ending));

        _drawing = null;
        _formattedWidth = -1;
        InvalidateMeasure();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width)
            ? Math.Max(1, availableSize.Width) : Math.Clamp(_text.Length * _appearance.FontSize, 1, 4096);
        Format(width);
        return new Size(Math.Min(width, _desired.Width), _desired.Height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Format(Math.Max(1, finalSize.Width));
        return finalSize;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (_drawing is not null)
            drawingContext.DrawDrawing(_drawing);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ReviewTextPeer(this);

    private void Format(double width)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (Math.Abs(width - _formattedWidth) < 0.01 && dpi == _formattedDpi)
            return;

        _formattedWidth = width;
        _formattedDpi = dpi;
        if (_text.Length == 0)
        {
            _drawing = null;
            _desired = new Size(0, 0);
            return;
        }

        var palette = _appearance.Palette;
        var normal = new RunProperties(palette.Ink, null, _appearance.FontSize) { PixelsPerDip = dpi };
        var highlighted = new RunProperties(palette.IsHighContrast ? palette.SelectionInk : palette.Ink,
            _highlight, _appearance.FontSize) { PixelsPerDip = dpi };
        var ending = new RunProperties(palette.Muted, null, 11 * _appearance.Scale) { PixelsPerDip = dpi };
        var source = new ReviewTextSource(_text, _spans, normal, highlighted, ending) { PixelsPerDip = dpi };
        var firstParagraph = new ParagraphProperties(normal, true);
        var continuation = new ParagraphProperties(normal, false);
        using var formatter = TextFormatter.Create(TextOptions.GetTextFormattingMode(this));
        var cache = new TextRunCache();
        var drawing = new DrawingGroup();
        double height = 0, widest = 0;
        TextLineBreak? previous = null;
        try
        {
            using var context = drawing.Open();
            int position = 0;
            while (position < _text.Length)
            {
                using var line = formatter.FormatLine(source, position, width,
                    position == 0 ? firstParagraph : continuation, previous, cache);
                if (line.Length <= 0)
                    throw new InvalidOperationException("The text formatter returned an empty line.");
                previous?.Dispose();
                previous = line.GetTextLineBreak();
                line.Draw(context, new Point(0, height), InvertAxes.None);
                height += line.Height;
                widest = Math.Max(widest, line.WidthIncludingTrailingWhitespace);
                position += line.Length;
            }
        }
        finally
        {
            previous?.Dispose();
        }

        if (drawing.CanFreeze)
            drawing.Freeze();
        _drawing = drawing;
        _desired = new Size(widest, height);
        InvalidateVisual();
    }

    private enum RunStyle { Normal, Highlight, Ending }
    private readonly record struct StyledSpan(int End, RunStyle Style);

    private sealed class ReviewTextSource(string text, List<StyledSpan> spans,
        RunProperties normal, RunProperties highlight, RunProperties ending) : TextSource
    {
        public override TextRun GetTextRun(int textSourceCharacterIndex)
        {
            if (textSourceCharacterIndex >= text.Length)
                return new TextEndOfParagraph(1, normal);

            int first = 0, end = spans.Count;
            while (first < end)
            {
                int middle = first + (end - first) / 2;
                if (spans[middle].End <= textSourceCharacterIndex)
                    first = middle + 1;
                else
                    end = middle;
            }
            var span = spans[first];
            var properties = span.Style switch { RunStyle.Highlight => highlight, RunStyle.Ending => ending, _ => normal };
            return new TextCharacters(text, textSourceCharacterIndex, span.End - textSourceCharacterIndex, properties);
        }

        public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int textSourceCharacterIndexLimit)
        {
            int length = Math.Min(text.Length, textSourceCharacterIndexLimit);
            return new TextSpan<CultureSpecificCharacterBufferRange>(length,
                new CultureSpecificCharacterBufferRange(CultureInfo.CurrentCulture, new CharacterBufferRange(text, 0, length)));
        }

        public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int textSourceCharacterIndex) =>
            textSourceCharacterIndex;
    }

    private sealed class RunProperties(Brush foreground, Brush? background, double size) : TextRunProperties
    {
        public override Typeface Typeface => Monospace;
        public override double FontRenderingEmSize => size;
        public override double FontHintingEmSize => size;
        public override TextDecorationCollection TextDecorations => null!;
        public override Brush ForegroundBrush => foreground;
        public override Brush BackgroundBrush => background!;
        public override CultureInfo CultureInfo => CultureInfo.CurrentCulture;
        public override TextEffectCollection TextEffects => null!;
    }

    private sealed class ParagraphProperties(RunProperties normal, bool firstLine) : TextParagraphProperties
    {
        public override FlowDirection FlowDirection => FlowDirection.LeftToRight;
        public override TextAlignment TextAlignment => TextAlignment.Left;
        public override double LineHeight => 0;
        public override bool FirstLineInParagraph => firstLine;
        public override TextRunProperties DefaultTextRunProperties => normal;
        public override TextWrapping TextWrapping => TextWrapping.Wrap;
        public override TextMarkerProperties TextMarkerProperties => null!;
        public override double Indent => 0;
    }

    private sealed class ReviewTextPeer(ReviewTextElement owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetNameCore() => owner._accessibleText;
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;
        protected override string GetClassNameCore() => "Review text";
    }

}
