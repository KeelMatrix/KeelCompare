using System.Windows;
using KeelCompare.Application;

namespace KeelCompare.Windows;

public partial class CloseWorkspaceWindow : Window
{
    internal CloseWorkspaceWindow(PaneDocumentInfo left, PaneDocumentInfo right, PreviewPalette palette, ResourceDictionary? theme)
    {
        InitializeComponent();
        if (theme is not null)
            Resources.MergedDictionaries.Add(theme);
        palette.Apply(Resources);
        Heading.Text = left.IsDirty && right.IsDirty ? "Both panes have unsaved changes"
            : left.IsDirty ? "The left pane has unsaved changes" : "The right pane has unsaved changes";
    }

    internal CloseDecision Choice { get; private set; } = CloseDecision.Cancel;

    private void OnKeep(object sender, RoutedEventArgs e) =>
        Accept(Remember.IsChecked == true ? CloseDecision.AlwaysKeepDrafts : CloseDecision.KeepDrafts);

    private void OnSave(object sender, RoutedEventArgs e) => Accept(CloseDecision.SaveAll);
    private void OnDiscard(object sender, RoutedEventArgs e) => Accept(CloseDecision.DiscardAll);

    private void Accept(CloseDecision decision)
    {
        Choice = decision;
        DialogResult = true;
    }
}
