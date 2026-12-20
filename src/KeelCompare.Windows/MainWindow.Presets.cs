using System.Windows;
using System.Windows.Controls;
using KeelCompare.Application;
using KeelCompare.Core;

namespace KeelCompare.Windows;

public partial class MainWindow
{
    private sealed record PresetChoice(string Name, ComparisonOptions? Options, bool CanDelete = false)
    {
        public bool CanApply => Options is not null;
    }
    private readonly ComparisonPresets _presets;
    private bool _updatingPresets;

    private void RefreshPresets(string? preferredName = null)
    {
        _updatingPresets = true;
        try
        {
            PresetCombo.ItemsSource = ComparisonPresets.BuiltIn.Select(p => new PresetChoice(p.Name, p.Options))
                .Concat(_presets.Custom.Select(p => new PresetChoice(p.Name, p.Options, true)))
                .Append(new PresetChoice(ComparisonPresets.CustomFilters, null)).ToArray();
            PresetCombo.SelectedItem = PresetCombo.Items.Cast<PresetChoice>().FirstOrDefault(
                p => string.Equals(p.Name, preferredName, StringComparison.OrdinalIgnoreCase));
        }
        finally { _updatingPresets = false; }
        SynchronizePresetSelection();
    }

    private void SynchronizePresetSelection()
    {
        if (PresetCombo.ItemsSource is null || _updatingPresets)
            return;
        _updatingPresets = true;
        try
        {
            if (PresetCombo.SelectedItem is not PresetChoice current || current.Options != _workspace.Inputs.Options)
            {
                var choices = PresetCombo.Items.Cast<PresetChoice>();
                PresetCombo.SelectedItem = choices.FirstOrDefault(p => p.Options == _workspace.Inputs.Options) ?? choices.Last();
            }
            DeletePresetButton.IsEnabled = PresetCombo.SelectedItem is PresetChoice { CanDelete: true };
        }
        finally { _updatingPresets = false; }
    }

    private void OnPresetChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_updatingPresets || !_viewsInitialized)
            return;
        if (PresetCombo.SelectedItem is PresetChoice { Options: { } options })
            _workspace.SetOptions(options);
        SynchronizePresetSelection();
    }

    private void OnSavePreset(object sender, RoutedEventArgs e)
    {
        string initial = PresetCombo.SelectedItem is PresetChoice { CanDelete: true } selected ? selected.Name : string.Empty;
        var dialog = new PresetNameWindow(_presets, initial, _appearance.Palette, _controlTheme) { Owner = this };
        if (dialog.ShowDialog() == true)
            SaveCurrentPreset(dialog.PresetName);
    }

    internal bool SaveCurrentPreset(string name)
    {
        if (!_presets.TrySave(name, _workspace.Inputs.Options))
        {
            _fileInteraction.ShowError("Could not save the comparison preset.");
            return false;
        }
        RefreshPresets(name.Trim());
        return true;
    }

    private void OnDeletePreset(object sender, RoutedEventArgs e)
    {
        if (PresetCombo.SelectedItem is PresetChoice { CanDelete: true } selected)
            DeletePreset(selected.Name);
    }

    internal bool DeletePreset(string name)
    {
        if (!_presets.TryDelete(name))
        {
            _fileInteraction.ShowError("Could not delete the comparison preset.");
            return false;
        }
        RefreshPresets();
        return true;
    }
}
