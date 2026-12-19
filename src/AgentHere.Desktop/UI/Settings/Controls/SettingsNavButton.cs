using System.Windows;
using System.Windows.Media;

namespace AgentHere.Desktop.UI.Settings.Controls;

public sealed class SettingsNavButton : System.Windows.Controls.Button
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.Register(nameof(Icon), typeof(Geometry), typeof(SettingsNavButton));

    public Geometry? Icon
    {
        get => (Geometry?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }
}
