using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class TemplatesPage : System.Windows.Controls.UserControl
{
    private readonly ObservableCollection<EditableTemplate> _templates = [];
    private ISettingsPageHost? _host;
    private bool _suppressFormEvents;
    private EditableTemplate? _externalDraft;
    private Action? _onExternalDraftSaved;

    public TemplatesPage()
    {
        InitializeComponent();
        TemplatesListBox.ItemsSource = _templates;
        TemplateBodyBox.TextChanged += OnTemplateBodyChanged;
        RuleEditor.Changed += ApplyTemplateFormEdit;
        RuleEditor.InvalidExtension += () => SetTemplateValidationError(Loc.Get("Str_Rule_Invalid"));
    }

    internal void Initialize(ISettingsPageHost host)
    {
        _host = host;
    }

    internal AppSettings ApplyToSettings(AppSettings settings) =>
        settings with { PrioritizeMatchingTemplates = PrioritizeToggle.IsChecked == true };

    private void OnPrioritizeClick(object sender, RoutedEventArgs e)
    {
        if (_host?.PersistSettings(Loc.Get("Str_Settings_Status_Saved")) == false)
        {
            PrioritizeToggle.IsChecked = PrioritizeToggle.IsChecked != true;
        }
    }

    internal void Load(LauncherConfigSnapshot snapshot)
    {
        PrioritizeToggle.IsChecked = snapshot.Settings.PrioritizeMatchingTemplates;
        ClearExternalDraft();
        _suppressFormEvents = true;
        try
        {
            _templates.Clear();
            foreach (var tpl in snapshot.Templates)
            {
                _templates.Add(EditableTemplate.FromModel(tpl));
            }

            TemplatesListBox.SelectedIndex = _templates.Count > 0 ? 0 : -1;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTemplateEditor();
    }

    internal void RefreshLocalizedText()
    {
        foreach (var tpl in _templates)
        {
            tpl.RefreshLocalizedStrings();
        }

        TemplateBodyBox.RefreshLocalizedText();
        UpdateTemplateEditor();
    }

    /// <summary>
    /// Starts a new template draft with the given body; trigger and title are left for the user to fill in.
    /// <paramref name="onSaved"/> runs once that draft is saved.
    /// </summary>
    internal void OpenDraftWithBody(string body, Action? onSaved)
    {
        var item = _templates.FirstOrDefault(t => t.IsNewDraft);
        if (item is null)
        {
            item = EditableTemplate.CreateNewDraft();
            _templates.Add(item);
        }

        item.UpdateDraft(
            trigger: string.Empty,
            title: string.Empty,
            description: string.Empty,
            body: body.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", Environment.NewLine, StringComparison.Ordinal));
        _externalDraft = item;
        _onExternalDraftSaved = onSaved;

        if (ReferenceEquals(TemplatesListBox.SelectedItem, item))
        {
            UpdateTemplateEditor();
        }
        else
        {
            TemplatesListBox.SelectedItem = item;
        }

        TemplatesListBox.ScrollIntoView(item);
        _ = Dispatcher.BeginInvoke(new Action(() => TemplateTriggerBox.Focus()), System.Windows.Threading.DispatcherPriority.Input);
    }

    internal void TryHandleSaveShortcut()
    {
        if (SaveTemplateButton.IsEnabled)
        {
            OnSaveTemplateClick(this, new RoutedEventArgs());
        }
    }

    private void ClearExternalDraft()
    {
        _externalDraft = null;
        _onExternalDraftSaved = null;
    }

    private bool PersistCommittedTemplates(string successMessage)
    {
        if (_host is null)
        {
            return false;
        }

        return _host.PersistTemplates(GetCommittedTemplates(), successMessage);
    }

    private void SetTemplateValidationError(string? message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            TemplateValidationErrorText.Text = string.Empty;
            TemplateValidationErrorText.Visibility = Visibility.Collapsed;
        }
        else
        {
            TemplateValidationErrorText.Text = message;
            TemplateValidationErrorText.Visibility = Visibility.Visible;
        }
    }

    private void UpdateTemplateEditor()
    {
        ExportButton.IsEnabled = ImportButton.IsEnabled && _templates.Any(t => !t.IsNewDraft);
        var selected = TemplatesListBox.SelectedItem as EditableTemplate;
        TemplateEditorForm.IsEnabled = selected is not null;
        TemplateEditorForm.Opacity = selected is not null ? 1.0 : 0.45;
        DeleteTemplateButton.IsEnabled = selected is not null;

        var isCommittedSelected = selected is not null && !selected.IsNewDraft;
        MoveTemplateUpButton.IsEnabled = isCommittedSelected && TemplatesListBox.SelectedIndex > 0;
        MoveTemplateDownButton.IsEnabled = isCommittedSelected &&
            TemplatesListBox.SelectedIndex >= 0 &&
            TemplatesListBox.SelectedIndex < _templates.Count - 1 &&
            !_templates[TemplatesListBox.SelectedIndex + 1].IsNewDraft;

        _suppressFormEvents = true;
        try
        {
            RuleEditor.LoadRule(selected?.DraftRule, selected?.PendingExtensions ?? string.Empty);
            if (selected is null)
            {
                TemplateTriggerBox.Text = string.Empty;
                TemplateTitleBox.Text = string.Empty;
                TemplateDescriptionBox.Text = string.Empty;
                TemplateBodyBox.SetText(string.Empty);
                DiscardTemplateButton.IsEnabled = false;
                SaveTemplateButton.IsEnabled = false;
                SetTemplateValidationError(null);
                return;
            }

            TemplateTriggerBox.Text = selected.DraftTrigger;
            TemplateTitleBox.Text = selected.DraftTitle;
            TemplateDescriptionBox.Text = selected.DraftDescription;
            TemplateBodyBox.SetText(selected.DraftBody);
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTemplateActionButtons(selected);
        UpdateParameterValidation(TemplateBodyBox.LatestAnalysis.ParseResult);
    }

    private void UpdateTemplateActionButtons(EditableTemplate? selected)
    {
        SetTemplateValidationError(null);
        if (selected is null)
        {
            DiscardTemplateButton.IsEnabled = false;
            SaveTemplateButton.IsEnabled = false;
            return;
        }

        var canSubmit = selected.IsNewDraft || selected.IsDirty;
        DiscardTemplateButton.Content = selected.IsNewDraft
            ? Loc.Get("Str_Settings_Templates_Btn_DiscardDraft")
            : Loc.Get("Str_Settings_Btn_Revert");
        DiscardTemplateButton.IsEnabled = canSubmit;
        SaveTemplateButton.IsEnabled = canSubmit;
    }

    private void UpdateParameterValidation(TemplateParameterParseResult parsed)
    {
        if (parsed.HasErrors)
        {
            SetTemplateValidationError(TemplateParameterErrorFormatter.Format(parsed.Errors[0]));
        }
    }

    private void OnTemplateSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateTemplateEditor();

    private void OnTemplateFieldChanged(object sender, TextChangedEventArgs e) => ApplyTemplateFormEdit();

    private void OnTemplateBodyChanged() => ApplyTemplateFormEdit();

    private void ApplyTemplateFormEdit()
    {
        if (_suppressFormEvents || TemplatesListBox.SelectedItem is not EditableTemplate selected)
        {
            return;
        }

        selected.UpdateDraft(
            TemplateTriggerBox.Text,
            TemplateTitleBox.Text,
            TemplateDescriptionBox.Text,
            TemplateBodyBox.Text, RuleEditor.Rule, RuleEditor.Pending);
        UpdateTemplateActionButtons(selected);
        UpdateParameterValidation(TemplateBodyBox.LatestAnalysis.ParseResult);
    }

    private void OnAddTemplateClick(object sender, RoutedEventArgs e)
    {
        var existingDraft = _templates.FirstOrDefault(t => t.IsNewDraft);
        if (existingDraft is not null)
        {
            TemplatesListBox.SelectedItem = existingDraft;
            TemplateTriggerBox.Focus();
            TemplateTriggerBox.SelectAll();
            return;
        }

        var item = EditableTemplate.CreateNewDraft();
        _templates.Add(item);
        TemplatesListBox.SelectedItem = item;
        TemplateTriggerBox.Focus();
        TemplateTriggerBox.SelectAll();
    }

    private void OnSaveTemplateClick(object sender, RoutedEventArgs e)
    {
        if (TemplatesListBox.SelectedItem is not EditableTemplate selected)
        {
            return;
        }

        if (!RuleEditor.CommitInput())
        {
            return;
        }

        var trigger = ConfigShareBundle.NormalizeTrigger(selected.DraftTrigger);
        if (!ConfigShareBundle.IsValidTrigger(trigger))
        {
            SetTemplateValidationError(Loc.Get("Str_Settings_Templates_Err_InvalidTrigger"));
            TemplateTriggerBox.Focus();
            return;
        }

        var duplicateExists = _templates.Any(other =>
            !ReferenceEquals(other, selected) &&
            !other.IsNewDraft &&
            string.Equals(other.CommittedTrigger, trigger, StringComparison.OrdinalIgnoreCase));
        if (duplicateExists)
        {
            SetTemplateValidationError(Loc.Format("Str_Settings_Templates_Err_DuplicateTrigger", trigger));
            TemplateTriggerBox.Focus();
            return;
        }

        var body = selected.DraftBody.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        if (string.IsNullOrWhiteSpace(body))
        {
            SetTemplateValidationError(Loc.Get("Str_Settings_Templates_Err_EmptyBody"));
            TemplateBodyBox.FocusEditor();
            return;
        }

        var parsedParameters = TemplateParameterParser.Parse(body);
        if (parsedParameters.HasErrors)
        {
            SetTemplateValidationError(TemplateParameterErrorFormatter.Format(parsedParameters.Errors[0]));
            TemplateBodyBox.FocusEditor();
            return;
        }

        var title = string.IsNullOrWhiteSpace(selected.DraftTitle)
            ? trigger[1..]
            : selected.DraftTitle.Trim();
        var description = selected.DraftDescription.Trim();

        var model = new PromptTemplate
        {
            Trigger = trigger, Title = title, Description = description, Template = body, SuggestWhen = selected.DraftRule,
        };
        var templates = _templates.Where(t => !t.IsNewDraft || t == selected)
            .Select(t => t == selected ? model : t.ToCommittedModel()).ToArray();
        if (_host?.PersistTemplates(templates, Loc.Format("Str_Settings_Templates_Status_Saved", trigger)) == true)
        {
            selected.CommitDraft(trigger, title, description, body);
            UpdateTemplateEditor();
            if (ReferenceEquals(selected, _externalDraft))
            {
                var onSaved = _onExternalDraftSaved;
                ClearExternalDraft();
                onSaved?.Invoke();
            }
        }
    }

    private void OnDiscardTemplateClick(object sender, RoutedEventArgs e)
    {
        if (TemplatesListBox.SelectedItem is not EditableTemplate selected)
        {
            return;
        }

        if (selected.IsNewDraft)
        {
            if (ReferenceEquals(selected, _externalDraft))
            {
                ClearExternalDraft();
            }

            var idx = _templates.IndexOf(selected);
            _templates.Remove(selected);
            TemplatesListBox.SelectedIndex = _templates.Count > 0 ? Math.Min(idx, _templates.Count - 1) : -1;
            UpdateTemplateEditor();
            return;
        }

        selected.RevertDraft();
        UpdateTemplateEditor();
    }

    private void OnMoveTemplateUpClick(object sender, RoutedEventArgs e)
    {
        var idx = TemplatesListBox.SelectedIndex;
        if (idx <= 0 || _templates[idx].IsNewDraft)
        {
            return;
        }

        _templates.Move(idx, idx - 1);
        TemplatesListBox.SelectedIndex = idx - 1;
        UpdateTemplateEditor();
        _ = PersistCommittedTemplates(Loc.Get("Str_Settings_Templates_Status_OrderSaved"));
    }

    private void OnMoveTemplateDownClick(object sender, RoutedEventArgs e)
    {
        var idx = TemplatesListBox.SelectedIndex;
        if (idx < 0 || idx >= _templates.Count - 1 || _templates[idx].IsNewDraft || _templates[idx + 1].IsNewDraft)
        {
            return;
        }

        _templates.Move(idx, idx + 1);
        TemplatesListBox.SelectedIndex = idx + 1;
        UpdateTemplateEditor();
        _ = PersistCommittedTemplates(Loc.Get("Str_Settings_Templates_Status_OrderSaved"));
    }

    private void OnDeleteTemplateClick(object sender, RoutedEventArgs e)
    {
        var idx = TemplatesListBox.SelectedIndex;
        if (idx < 0)
        {
            return;
        }

        var target = _templates[idx];
        if (ReferenceEquals(target, _externalDraft))
        {
            ClearExternalDraft();
        }

        _templates.RemoveAt(idx);
        TemplatesListBox.SelectedIndex = _templates.Count > 0 ? Math.Min(idx, _templates.Count - 1) : -1;
        UpdateTemplateEditor();

        if (!target.IsNewDraft)
        {
            _ = PersistCommittedTemplates(Loc.Format("Str_Settings_Templates_Status_Deleted", target.CommittedTrigger));
        }
    }

    private void OnInsertPlaceholderClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button { Tag: string token } || !TemplateEditorForm.IsEnabled)
        {
            return;
        }

        TemplateBodyBox.InsertText(token);
    }

    private void OnInsertParameterClick(object sender, RoutedEventArgs e)
    {
        if (!TemplateEditorForm.IsEnabled)
        {
            return;
        }

        var namePlaceholder = Loc.Get("Str_Settings_Templates_ParamSnippetName");
        var defaultPlaceholder = Loc.Get("Str_Settings_Templates_ParamSnippetDefault");
        var token = "{{" + namePlaceholder + ":" + defaultPlaceholder + "}}";

        TemplateBodyBox.InsertText(token, selectRelativeStart: 2, selectLength: namePlaceholder.Length);
    }

    private void OnResetTemplatesClick(object sender, RoutedEventArgs e)
    {
        _host?.ShowConfirmModal(
            title: Loc.Get("Str_Settings_Templates_ResetConfirmTitle"),
            message: Loc.Get("Str_Settings_Templates_ResetConfirmMessage"),
            actionText: Loc.Get("Str_Settings_Templates_ResetConfirmAction"),
            onConfirm: RestoreDefaultTemplates);
    }

    private void RestoreDefaultTemplates()
    {
        if (_host is null)
        {
            return;
        }

        var defaults = DefaultConfigFactory.CreateDefaultTemplates(_host.LanguageManager.EffectiveLanguage);
        if (!_host.PersistTemplates(defaults, successMessage: null))
        {
            return;
        }

        _suppressFormEvents = true;
        try
        {
            _templates.Clear();
            foreach (var tpl in defaults)
            {
                _templates.Add(EditableTemplate.FromModel(tpl));
            }

            TemplatesListBox.SelectedIndex = _templates.Count > 0 ? 0 : -1;
        }
        finally
        {
            _suppressFormEvents = false;
        }

        UpdateTemplateEditor();
        _host.ShowStatus(Loc.Get("Str_Settings_Templates_Status_Reset"), isError: false);
    }
}
