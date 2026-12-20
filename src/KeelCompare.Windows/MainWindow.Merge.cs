using System.Windows;
using KeelCompare.Application;

namespace KeelCompare.Windows;

public partial class MainWindow
{
    private async void OnMergeParts(object sender, RoutedEventArgs e) => await MergeSelectedPartAsync();

    private async Task MergeSelectedPartAsync()
    {
        if (_files.IsBusy || _workspace.Alignment is not { } alignment || !_workspace.HasSelectedChange)
            return;
        var dialog = new MergePartsWindow(alignment, _workspace.SelectedChangeIndex, _appearance.Palette, _controlTheme) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Selection is { } selection)
            await ApplyMergePartAsync(selection.Plan, selection.PartIndex, selection.Destination);
    }

    internal async Task<bool> ApplyMergePartAsync(MergeParts plan, int partIndex, ComparisonSide destination)
    {
        if (_closed || _files.IsBusy || !ReferenceEquals(plan.Alignment, _workspace.Alignment) ||
            plan.ChangeIndex != _workspace.SelectedChangeIndex)
            return false;
        var editor = destination == ComparisonSide.Left ? LeftEditor : RightEditor;
        var edit = plan.CreateEdit(partIndex, destination);
        editor.ApplyEdit(edit);
        var snapshot = _workspace.Inputs;
        await _workspace.CompareNowAsync();
        if (_closed || !ReferenceEquals(snapshot, _workspace.Inputs))
            return true;

        if (_workspace.Result is { Changes.Length: > 0 } result)
        {
            int index = 0;
            while (index < result.Changes.Length - 1)
            {
                var block = result.Changes[index];
                var range = destination == ComparisonSide.Left ? block.Left.Text : block.Right.Text;
                if (range.End >= edit.Range.Start)
                    break;
                index++;
            }
            _workspace.SelectChange(index);
            RevealSelection();
        }
        if (!_reviewMode)
        {
            editor.TextArea.Focus();
            editor.Reveal(edit.Range.Start);
        }
        return true;
    }
}
