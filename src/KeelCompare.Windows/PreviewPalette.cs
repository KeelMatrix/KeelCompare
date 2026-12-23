using System.Windows;
using System.Windows.Media;

namespace KeelCompare.Windows;

/// <summary>Shared palette for the window controls and the custom text renderers.</summary>
public sealed record PreviewPalette(Brush Page, Brush Surface, Brush Header, Brush Border, Brush ControlBorder,
    Brush Ink, Brush Muted, Brush Accent, Brush ActionFill, Brush ActionInk, Brush Splitter, Brush Neutral,
    Brush RemovedFill, Brush AddedFill, Brush RemovedDetail, Brush AddedDetail, Brush RemovedInk, Brush AddedInk,
    Brush ReplacedInk, Brush GapFill, Brush SelectedInk, Brush SelectionFill, Brush SelectionInk, bool IsHighContrast = false)
{
    public static PreviewPalette Light { get; } = new(
        Page: Hex("#F3F5F8"), Surface: Hex("#FFFFFF"), Header: Hex("#FAFBFD"), Border: Hex("#D4DDE8"),
        ControlBorder: Hex("#C5D0DE"), Ink: Hex("#1C2C40"), Muted: Hex("#52647A"), Accent: Hex("#245AB5"),
        ActionFill: Hex("#245AB5"), ActionInk: Hex("#FFFFFF"), Splitter: Hex("#C1CCDA"), Neutral: Hex("#7D8EA4"),
        RemovedFill: Hex("#FFEBED"), AddedFill: Hex("#E5F6EA"), RemovedDetail: Hex("#F9B4B9"), AddedDetail: Hex("#A6E3B8"),
        RemovedInk: Hex("#A72A36"), AddedInk: Hex("#1F703C"), ReplacedInk: Hex("#935D13"), GapFill: Hex("#F2F5F9"),
        SelectedInk: Hex("#1D5BC1"), SelectionFill: Hex("#B9D6FF"), SelectionInk: Hex("#172B49"));

    public static PreviewPalette Dark { get; } = new(
        Page: Hex("#111720"), Surface: Hex("#171F2B"), Header: Hex("#202A38"), Border: Hex("#3B4859"),
        ControlBorder: Hex("#536579"), Ink: Hex("#E7EDF5"), Muted: Hex("#A9B8CA"), Accent: Hex("#86B5FF"),
        ActionFill: Hex("#2D63B7"), ActionInk: Hex("#FFFFFF"), Splitter: Hex("#526579"), Neutral: Hex("#97AABD"),
        RemovedFill: Hex("#872D40"), AddedFill: Hex("#176343"), RemovedDetail: Hex("#872D40"), AddedDetail: Hex("#176343"),
        RemovedInk: Hex("#FFAAAD"), AddedInk: Hex("#9DE0B2"), ReplacedInk: Hex("#FFD18A"), GapFill: Hex("#232E3D"),
        SelectedInk: Hex("#86B5FF"), SelectionFill: Hex("#375C92"), SelectionInk: Hex("#FFFFFF"));

    public static PreviewPalette HighContrast() => new(
        Page: SystemColors.WindowBrush, Surface: SystemColors.WindowBrush, Header: SystemColors.WindowBrush,
        Border: SystemColors.WindowTextBrush, ControlBorder: SystemColors.WindowTextBrush,
        Ink: SystemColors.WindowTextBrush, Muted: SystemColors.WindowTextBrush, Accent: SystemColors.HighlightBrush,
        ActionFill: SystemColors.HighlightBrush, ActionInk: SystemColors.HighlightTextBrush,
        Splitter: SystemColors.WindowTextBrush, Neutral: SystemColors.WindowTextBrush,
        RemovedFill: SystemColors.WindowBrush, AddedFill: SystemColors.WindowBrush,
        RemovedDetail: SystemColors.HighlightBrush, AddedDetail: SystemColors.HighlightBrush,
        RemovedInk: SystemColors.WindowTextBrush, AddedInk: SystemColors.WindowTextBrush, ReplacedInk: SystemColors.WindowTextBrush,
        GapFill: SystemColors.WindowBrush, SelectedInk: SystemColors.HighlightBrush,
        SelectionFill: SystemColors.HighlightBrush, SelectionInk: SystemColors.HighlightTextBrush, IsHighContrast: true);

    public void Apply(ResourceDictionary resources)
    {
        resources["PageBackground"] = Page;
        resources["SurfaceBrush"] = Surface;
        resources["HeaderBrush"] = Header;
        resources["PanelBorder"] = Border;
        resources["ControlBorder"] = ControlBorder;
        resources["MainInk"] = Ink;
        resources["MutedInk"] = Muted;
        resources["Accent"] = Accent;
        resources["ActionFill"] = ActionFill;
        resources["ActionInk"] = ActionInk;
        resources["SplitterBrush"] = Splitter;
        resources["NeutralInk"] = Neutral;
        resources["AddedInk"] = AddedInk;
        resources["RemovedInk"] = RemovedInk;
        resources["ReplacedInk"] = ReplacedInk;
    }

    private static Brush Hex(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}

public sealed record PreviewAppearance(PreviewPalette Palette, int ZoomPercent = 100,
    bool WordWrap = false, bool ShowWhitespace = false)
{
    public static PreviewAppearance Default { get; } = new(PreviewPalette.Light);
    public double FontSize => 14 * ZoomPercent / 100.0;
    public double Scale => ZoomPercent / 100.0;
    public double NumberFontSize => 12 * Scale;
}
