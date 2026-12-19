using System.Windows;
using System.Windows.Controls;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;

namespace AgentHere.Desktop.UI;

public partial class PromptLauncherWindow
{
    private bool _preferParameterFocusOnShow;

    private void InitializeTemplates()
    {
        TemplateSuggestions.TemplateSelected += ApplyTemplate;
        TemplateParameterBar.ValuesChanged += OnTemplateParameterValuesChanged;
        TemplateParameterBar.ClearRequested += ClearActiveTemplateAndFocusPrompt;
        TemplateParameterBar.FocusPromptRequested += FocusPromptInput;
        TemplateParameterBar.SubmitRequested += SubmitPrompt;
    }

    private void RefreshOpenSuggestions()
    {
        if (TemplateSuggestions.IsOpen)
        {
            UpdateTemplateSuggestions();
        }
    }

    private void UpdateTemplateSuggestions()
    {
        var text = PromptTextBox.Text;
        var attachments = _settings.PrioritizeMatchingTemplates && text.StartsWith('/')
            ? CapsulesBar.GetTemplateAttachments()
            : [];
        TemplateSuggestions.UpdateSuggestions(TemplateSuggestionMatcher.Find(text, _templates, attachments));
    }

    private string GetEffectiveRawPrompt() =>
        TemplateParameterBar.ActiveTemplate is { } activeTemplate
            ? TemplateParameterParser.FormatInvocation(
                activeTemplate,
                TemplateParameterBar.GetParameterValues(),
                PromptTextBox.Text)
            : PromptTextBox.Text;

    private void ApplyTemplate(PromptTemplate selected)
    {
        _isSettingPromptText = true;
        try
        {
            TemplateParameterBar.SetActiveTemplate(selected);
            PromptTextBox.Text = string.Empty;
            PromptTextBox.CaretIndex = 0;
        }
        finally
        {
            _isSettingPromptText = false;
        }

        TemplateSuggestions.Close();
        UpdatePromptPlaceholder();
        OnPromptTextEditedForHistory();
        BottomBar.UpdateActionButtons();

        if (!TemplateParameterBar.FocusFirstEmptyTextParameter())
        {
            FocusPromptInput();
        }
    }

    private bool TryLiftTemplateFromPromptText()
    {
        var match = TemplateParameterParser.TryMatchPrompt(
            PromptTextBox.Text,
            _templates,
            requireTrailingWhitespace: true);
        if (match is null)
        {
            return false;
        }

        var hadEmptyRemainder = string.IsNullOrEmpty(match.Remainder);
        _isSettingPromptText = true;
        try
        {
            TemplateParameterBar.SetActiveTemplate(match.Template, match.Values);
            PromptTextBox.Text = match.Remainder;
            PromptTextBox.CaretIndex = PromptTextBox.Text.Length;
        }
        finally
        {
            _isSettingPromptText = false;
        }

        TemplateSuggestions.Close();
        UpdatePromptPlaceholder();
        BottomBar.UpdateActionButtons();

        if (hadEmptyRemainder)
        {
            _ = TemplateParameterBar.FocusFirstEmptyTextParameter();
        }

        return true;
    }

    private void ApplyPromptWithTemplateParsing(string text)
    {
        var match = TemplateParameterParser.TryMatchPrompt(text, _templates, requireTrailingWhitespace: false);
        if (match is not null)
        {
            TemplateParameterBar.SetActiveTemplate(match.Template, match.Values);
            PromptTextBox.Text = match.Remainder;
        }
        else
        {
            TemplateParameterBar.Clear();
            PromptTextBox.Text = text;
        }

        PromptTextBox.CaretIndex = PromptTextBox.Text.Length;
        TemplateSuggestions.Close();
        UpdatePromptPlaceholder();
    }

    private void ClearActiveTemplate(bool markManualEdit)
    {
        if (!TemplateParameterBar.HasActiveTemplate)
        {
            return;
        }

        TemplateParameterBar.Clear();
        UpdatePromptPlaceholder();
        if (markManualEdit)
        {
            OnPromptTextEditedForHistory();
        }

        BottomBar.UpdateActionButtons();
    }

    private void ClearActiveTemplateAndFocusPrompt()
    {
        ClearActiveTemplate(markManualEdit: true);
        FocusPromptInput();
    }

    private void OnTemplateParameterValuesChanged()
    {
        OnPromptTextEditedForHistory();
        BottomBar.UpdateActionButtons();
    }

    private bool TryValidateActiveTemplateBeforeSubmit() =>
        !TemplateParameterBar.HasActiveTemplate ||
        TemplateParameterBar.ValidateAndHighlightMissing().Count == 0;

    private void UpdatePromptPlaceholder()
    {
        PlaceholderText.SetResourceReference(
            TextBlock.TextProperty,
            TemplateParameterBar.HasActiveTemplate
                ? "Str_Launcher_PromptPlaceholderWithTemplate"
                : "Str_Launcher_PromptPlaceholder");
        PlaceholderText.Visibility = string.IsNullOrEmpty(PromptTextBox.Text)
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ReconcileActiveTemplateWithConfig()
    {
        if (TemplateParameterBar.ActiveTemplate is not { } current)
        {
            return;
        }

        var updated = _templates.FirstOrDefault(t =>
            string.Equals(t.Trigger, current.Trigger, StringComparison.OrdinalIgnoreCase));
        if (updated is not null)
        {
            var currentValues = TemplateParameterBar.GetParameterValues();
            TemplateParameterBar.SetActiveTemplate(updated, currentValues);
            UpdatePromptPlaceholder();
            return;
        }

        // The active template was deleted in Settings; preserve the text in the prompt box.
        var fallback = GetEffectiveRawPrompt();
        _isSettingPromptText = true;
        try
        {
            TemplateParameterBar.Clear();
            PromptTextBox.Text = fallback;
            PromptTextBox.CaretIndex = PromptTextBox.Text.Length;
        }
        finally
        {
            _isSettingPromptText = false;
        }

        UpdatePromptPlaceholder();
        BottomBar.UpdateActionButtons();
    }

    private void FocusInitialComposeInput()
    {
        if (!IsInlineViewActive &&
            _preferParameterFocusOnShow &&
            TemplateParameterBar.HasActiveTemplate &&
            string.IsNullOrEmpty(PromptTextBox.Text) &&
            TemplateParameterBar.FocusFirstEmptyTextParameter())
        {
            return;
        }

        FocusPromptInput();
    }
}
