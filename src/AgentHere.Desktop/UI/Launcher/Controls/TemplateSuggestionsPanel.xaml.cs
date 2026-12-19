using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using AgentHere.Core.Config;

namespace AgentHere.Desktop.UI.Launcher.Controls;

public partial class TemplateSuggestionsPanel : System.Windows.Controls.UserControl
{
    private readonly ObservableCollection<PromptTemplate> _filteredTemplates = [];

    public TemplateSuggestionsPanel()
    {
        InitializeComponent();
        TemplateListBox.ItemsSource = _filteredTemplates;
    }

    internal event Action<PromptTemplate>? TemplateSelected;

    internal bool IsOpen => TemplatePanel.Visibility == Visibility.Visible && _filteredTemplates.Count > 0;

    internal bool IsPanelVisible => TemplatePanel.Visibility == Visibility.Visible;

    internal void UpdateSuggestions(IReadOnlyList<PromptTemplate> matches)
    {
        if (matches.Count == 0)
        {
            Close();
            return;
        }

        _filteredTemplates.Clear();
        foreach (var item in matches)
        {
            _filteredTemplates.Add(item);
        }

        TemplateListBox.SelectedIndex = 0;
        TemplateListBox.ScrollIntoView(matches[0]);
        TemplatePanel.Visibility = Visibility.Visible;
    }

    internal void Close()
    {
        TemplatePanel.Visibility = Visibility.Collapsed;
        _filteredTemplates.Clear();
    }

    internal void MoveSelection(int delta)
    {
        if (_filteredTemplates.Count == 0)
        {
            return;
        }

        TemplateListBox.SelectedIndex =
            (TemplateListBox.SelectedIndex + delta + _filteredTemplates.Count) % _filteredTemplates.Count;
        TemplateListBox.ScrollIntoView(TemplateListBox.SelectedItem);
    }

    internal void ApplySelected()
    {
        if (TemplateListBox.SelectedItem is not PromptTemplate selected)
        {
            return;
        }

        TemplateSelected?.Invoke(selected);
    }

    private void OnTemplateListMouseUp(object sender, MouseButtonEventArgs e)
    {
        ApplySelected();
    }
}
