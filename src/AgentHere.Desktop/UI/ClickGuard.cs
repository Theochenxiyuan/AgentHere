using System.Windows;
using System.Windows.Controls.Primitives;
using ButtonBase = System.Windows.Controls.Primitives.ButtonBase;

namespace AgentHere.Desktop.UI;

/// <summary>
/// Ignores a repeated click on the same button that arrives shortly after the previous one,
/// so an accidental double click (or a held Enter key) runs the action once.
/// </summary>
public static class ClickGuard
{
    private const long RepeatWindowMs = 400;

    public static readonly DependencyProperty AllowRapidClicksProperty = DependencyProperty.RegisterAttached(
        "AllowRapidClicks",
        typeof(bool),
        typeof(ClickGuard),
        new PropertyMetadata(false));

    private static readonly DependencyProperty LastClickTickProperty = DependencyProperty.RegisterAttached(
        "LastClickTick",
        typeof(long),
        typeof(ClickGuard),
        new PropertyMetadata(0L));

    public static bool GetAllowRapidClicks(DependencyObject element) => (bool)element.GetValue(AllowRapidClicksProperty);

    public static void SetAllowRapidClicks(DependencyObject element, bool value) => element.SetValue(AllowRapidClicksProperty, value);

    /// <summary>Installs the guard for every button in the process; call once at startup.</summary>
    public static void Register() =>
        EventManager.RegisterClassHandler(typeof(ButtonBase), ButtonBase.ClickEvent, new RoutedEventHandler(OnClick));

    private static void OnClick(object sender, RoutedEventArgs e)
    {
        // Toggle buttons have already flipped their state before Click is raised, and repeat
        // buttons click continuously by design, so swallowing their clicks would desync them.
        if (sender is not ButtonBase button ||
            !ReferenceEquals(e.OriginalSource, button) ||
            button is ToggleButton or RepeatButton ||
            GetAllowRapidClicks(button))
        {
            return;
        }

        var now = Environment.TickCount64;
        var last = (long)button.GetValue(LastClickTickProperty);
        button.SetValue(LastClickTickProperty, now);
        if (last != 0 && now - last < RepeatWindowMs)
        {
            e.Handled = true;
        }
    }
}
