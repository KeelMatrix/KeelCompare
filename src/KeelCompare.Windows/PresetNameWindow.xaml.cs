using System.Windows;
using System.Windows.Controls;
using KeelCompare.Application;

namespace KeelCompare.Windows;

public partial class PresetNameWindow : Window
{
    private readonly ComparisonPresets _presets;

    internal PresetNameWindow(ComparisonPresets presets, string initial, PreviewPalette palette, ResourceDictionary? theme)
    {
        _presets = presets;
        InitializeComponent();
        if (theme is not null)
            Resources.MergedDictionaries.Add(theme);
        palette.Apply(Resources);
        NameBox.Text = initial;
        ValidateName();
        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    internal string PresetName => NameBox.Text.Trim();

    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        if (SaveButton is not null)
            ValidateName();
    }

    private void ValidateName()
    {
        string? error = ComparisonPresets.NameError(PresetName);
        bool exists = _presets.Custom.Any(p => string.Equals(p.Name, PresetName, StringComparison.OrdinalIgnoreCase));
        SaveButton.IsEnabled = error is null;
        SaveButton.Content = exists ? "Update preset" : "Save preset";
        NameStatus.Text = error ?? (exists ? "This will update the saved filters for this preset." : string.Empty);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (SaveButton.IsEnabled)
            DialogResult = true;
    }
}
