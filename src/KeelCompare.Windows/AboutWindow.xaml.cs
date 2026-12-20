using System.Reflection;
using System.Windows;

namespace KeelCompare.Windows;

public partial class AboutWindow : Window
{
    internal AboutWindow(PreviewPalette palette, ResourceDictionary? controlTheme = null)
    {
        InitializeComponent();
        if (controlTheme is not null)
            Resources.MergedDictionaries.Add(controlTheme);
        palette.Apply(Resources);

        var assembly = typeof(AboutWindow).Assembly;
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3) ?? string.Empty;
        VersionText.Text = $"Windows preview · {version.Split('+', 2)[0]}";
    }
}
