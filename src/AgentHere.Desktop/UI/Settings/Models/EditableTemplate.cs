using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Settings.Models;

internal sealed class EditableTemplate : INotifyPropertyChanged
{
    private TemplateSuggestRule? _committedRule;
    public TemplateSuggestRule? DraftRule { get; private set; }
    public string PendingExtensions { get; private set; } = string.Empty;

    private string _committedTrigger = string.Empty;
    private string _committedTitle = string.Empty;
    private string _committedDescription = string.Empty;
    private string _committedBody = string.Empty;

    private string _draftTrigger = string.Empty;
    private string _draftTitle = string.Empty;
    private string _draftDescription = string.Empty;
    private string _draftBody = string.Empty;
    private bool _isNewDraft;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string CommittedTrigger => _committedTrigger;
    public string DraftTrigger => _draftTrigger;
    public string DraftTitle => _draftTitle;
    public string DraftDescription => _draftDescription;
    public string DraftBody => _draftBody;
    public bool IsNewDraft => _isNewDraft;

    public bool IsDirty =>
        !_isNewDraft &&
        (DraftRule != _committedRule || !string.IsNullOrWhiteSpace(PendingExtensions) ||
         !string.Equals(_draftTrigger, _committedTrigger, StringComparison.Ordinal) ||
         !string.Equals(_draftTitle, _committedTitle, StringComparison.Ordinal) ||
         !string.Equals(_draftDescription, _committedDescription, StringComparison.Ordinal) ||
         !string.Equals(NormalizeNewLines(_draftBody), NormalizeNewLines(_committedBody), StringComparison.Ordinal));

    public string DisplayTrigger => string.IsNullOrWhiteSpace(_draftTrigger)
        ? Loc.Get("Str_Settings_Templates_DefaultTrigger")
        : _draftTrigger;
    public string DisplayTitle => string.IsNullOrWhiteSpace(_draftTitle)
        ? Loc.Get("Str_Settings_Templates_Untitled")
        : _draftTitle;
    public string DraftBadgeText => _isNewDraft
        ? Loc.Get("Str_Settings_Templates_Badge_Draft")
        : Loc.Get("Str_Settings_Templates_Badge_Unsaved");
    public Visibility DraftBadgeVisibility => (_isNewDraft || IsDirty) ? Visibility.Visible : Visibility.Collapsed;

    public void RefreshLocalizedStrings()
    {
        OnPropertyChanged(nameof(DisplayTrigger));
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(DraftBadgeText));
    }

    public void UpdateDraft(string trigger, string title, string description, string body,
        TemplateSuggestRule? rule = null, string pendingExtensions = "")
    {
        DraftRule = rule;
        PendingExtensions = pendingExtensions;
        _draftTrigger = trigger;
        _draftTitle = title;
        _draftDescription = description;
        _draftBody = body;
        NotifyDisplayChanged();
    }

    public void CommitDraft(string normalizedTrigger, string normalizedTitle, string normalizedDescription, string normalizedBodyLf)
    {
        var bodyForUi = normalizedBodyLf.Replace("\n", Environment.NewLine, StringComparison.Ordinal);
        _committedRule = DraftRule;
        PendingExtensions = string.Empty;
        _committedTrigger = normalizedTrigger;
        _committedTitle = normalizedTitle;
        _committedDescription = normalizedDescription;
        _committedBody = bodyForUi;

        _draftTrigger = normalizedTrigger;
        _draftTitle = normalizedTitle;
        _draftDescription = normalizedDescription;
        _draftBody = bodyForUi;
        _isNewDraft = false;

        NotifyDisplayChanged();
    }

    public void RevertDraft()
    {
        DraftRule = _committedRule;
        PendingExtensions = string.Empty;
        _draftTrigger = _committedTrigger;
        _draftTitle = _committedTitle;
        _draftDescription = _committedDescription;
        _draftBody = _committedBody;
        NotifyDisplayChanged();
    }

    public PromptTemplate ToCommittedModel() => new()
    {
        SuggestWhen = _committedRule,
        Trigger = _committedTrigger,
        Title = _committedTitle,
        Description = _committedDescription,
        Template = NormalizeNewLines(_committedBody).Trim(),
    };

    public static EditableTemplate FromModel(PromptTemplate model)
    {
        var body = model.Template.ReplaceLineEndings(Environment.NewLine);
        return new EditableTemplate
        {
            _committedRule = model.SuggestWhen,
            DraftRule = model.SuggestWhen,
            _committedTrigger = model.Trigger,
            _committedTitle = model.Title,
            _committedDescription = model.Description,
            _committedBody = body,
            _draftTrigger = model.Trigger,
            _draftTitle = model.Title,
            _draftDescription = model.Description,
            _draftBody = body,
            _isNewDraft = false,
        };
    }

    public static EditableTemplate CreateNewDraft()
    {
        var defaultBody = (Loc.Get("Str_Settings_Templates_DefaultBody") + "\n{{files}}\n{{input}}")
            .Replace("\n", Environment.NewLine, StringComparison.Ordinal);
        return new EditableTemplate
        {
            _draftTrigger = Loc.Get("Str_Settings_Templates_DefaultTrigger"),
            _draftTitle = Loc.Get("Str_Settings_Templates_DefaultTitle"),
            _draftDescription = string.Empty,
            _draftBody = defaultBody,
            _isNewDraft = true,
        };
    }

    private void NotifyDisplayChanged()
    {
        OnPropertyChanged(nameof(DisplayTrigger));
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(IsNewDraft));
        OnPropertyChanged(nameof(DraftBadgeText));
        OnPropertyChanged(nameof(DraftBadgeVisibility));
    }

    private static string NormalizeNewLines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
