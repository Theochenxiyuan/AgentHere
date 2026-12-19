using System.ComponentModel;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Settings.Controls;

namespace AgentHere.Desktop.UI.Settings.Models;

internal sealed class TemplateShareRow(TemplateImportItem item, bool selected, Action changed) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public PromptTemplate Template => item.Incoming;
    public bool Selectable => !item.IsIdentical;
    public bool ShowAction => item.IsConflict;
    public bool CanOverwrite => !item.HasDraft;
    public bool Exists => item.Local is not null;
    public string Badge => Loc.Get(item.IsIdentical ? "Str_Share_Same" :
        item.HasDraft ? "Str_Share_Unsaved" : "Str_Share_Exists");

    public string Preview => Template.Template.Split('\n', 2)[0];
    public string Detail => Describe(Template);
    public string? LocalDetail => item.Local is { } local ? $"{local.Trigger}    {local.Title}\n{Describe(local)}" : null;
    public bool Expanded { get; set; }

    public bool Selected
    {
        get;
        set
        {
            if (field == value || !Selectable) return;
            field = value;
            PropertyChanged?.Invoke(this, new(nameof(Selected)));
            changed();
        }
    } = selected;

    public int ActionIndex
    {
        get;
        set
        {
            if (value < 0 || !ShowAction) return;
            var action = value == (int)TemplateConflictAction.Overwrite && !CanOverwrite ? 0 : value;
            if (field == action) return;
            field = action;
            PropertyChanged?.Invoke(this, new(nameof(ActionIndex)));
            changed();
        }
    }

    public string? Renamed
    {
        get;
        set
        {
            if (value == field) return;
            field = value;
            PropertyChanged?.Invoke(this, new(nameof(Renamed)));
        }
    }

    public TemplateImportChoice Choice => new(Selected, (TemplateConflictAction)ActionIndex);

    internal void RefreshLocalizedText() => PropertyChanged?.Invoke(this, new(null));

    private static string Describe(PromptTemplate template) =>
        string.Join("\n", new[] { template.Description, template.Template,
            template.SuggestWhen is null ? null : $"{Loc.Get("Str_Rule_Title")} · {TemplateRuleEditor.Summary(template.SuggestWhen)}" }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
}
