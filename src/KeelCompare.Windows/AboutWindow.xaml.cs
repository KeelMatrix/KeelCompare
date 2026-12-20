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

        VersionText.Text = $"Windows preview · {typeof(AboutWindow).Assembly.GetName().Version?.ToString(3)}";
    }
}
