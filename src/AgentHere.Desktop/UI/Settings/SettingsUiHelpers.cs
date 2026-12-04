using System.Windows.Controls;

namespace AgentHere.Desktop.UI.Settings;

internal static class SettingsUiHelpers
{
    public static string? GetSelectedComboBoxTag(System.Windows.Controls.ComboBox comboBox) =>
        (comboBox.SelectedItem as ComboBoxItem)?.Tag as string;

    public static void SelectComboBoxByTag(System.Windows.Controls.ComboBox comboBox, string tag)
    {
        foreach (var item in comboBox.Items)
        {
            if (item is ComboBoxItem comboItem &&
                comboItem.Tag is string itemTag &&
                string.Equals(itemTag, tag, StringComparison.OrdinalIgnoreCase))
            {
                comboBox.SelectedItem = comboItem;
                return;
            }
        }

        if (comboBox.Items.Count > 0)
        {
            comboBox.SelectedIndex = 0;
        }
    }

    public static void RefreshSingleComboBox(System.Windows.Controls.ComboBox comboBox, string tag)
    {
        comboBox.SelectedIndex = -1;
        SelectComboBoxByTag(comboBox, tag);
    }

    public static void ApplyProbeBannerStyle(Border banner, TextBlock text, bool isFound)
    {
        if (isFound)
        {
            banner.SetResourceReference(Border.BackgroundProperty, "SuccessBg");
            banner.SetResourceReference(Border.BorderBrushProperty, "SuccessBorder");
            text.SetResourceReference(TextBlock.ForegroundProperty, "SuccessFg");
        }
        else
        {
            banner.SetResourceReference(Border.BackgroundProperty, "NeutralBadgeBg");
            banner.SetResourceReference(Border.BorderBrushProperty, "NeutralBadgeBorder");
            text.SetResourceReference(TextBlock.ForegroundProperty, "NeutralBadgeFg");
        }
    }
}
