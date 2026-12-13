using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI.Launcher.Controls;

public partial class TemplateParameterBar : System.Windows.Controls.UserControl
{
    private const int SegmentedChoiceThreshold = 4;
    private const int HeaderToolTipBodyMaxLength = 360;
    private const double ParameterRowHeight = 26d;

    private static readonly System.Windows.Media.FontFamily UiFontFamily = new("Segoe UI, Microsoft YaHei UI");
    private static readonly System.Windows.Media.FontFamily MonoFontFamily = new("Cascadia Mono, Consolas, Microsoft YaHei UI");

    private readonly List<ParameterSlot> _slots = [];
    private int _groupGeneration;
    private bool _suppressEvents;

    public TemplateParameterBar()
    {
        InitializeComponent();
    }

    internal PromptTemplate? ActiveTemplate { get; private set; }
    internal bool HasActiveTemplate => ActiveTemplate is not null;
    internal bool HasParameters => _slots.Count > 0;

    internal event Action? ValuesChanged;
    internal event Action? ClearRequested;
    internal event Action? FocusPromptRequested;
    internal event Action<LaunchMode>? SubmitRequested;

    internal void SetActiveTemplate(
        PromptTemplate template,
        IReadOnlyDictionary<string, string>? initialValues = null)
    {
        ArgumentNullException.ThrowIfNull(template);

        _suppressEvents = true;
        try
        {
            ActiveTemplate = template;
            TriggerText.Text = template.Trigger;

            BuildParameterSlots(template, initialValues);
            var hasParameters = _slots.Count > 0;
            var title = template.Title?.Trim() ?? string.Empty;
            var showTitle = !hasParameters && !string.IsNullOrEmpty(title);

            TitleText.Text = showTitle ? title : string.Empty;
            TitleText.Visibility = showTitle ? Visibility.Visible : Visibility.Collapsed;
            ParamDivider.Visibility = hasParameters ? Visibility.Visible : Visibility.Collapsed;
            ParametersPanel.Visibility = hasParameters ? Visibility.Visible : Visibility.Collapsed;

            TriggerAnchor.Height = hasParameters ? ParameterRowHeight : double.NaN;
            TriggerAnchor.VerticalAlignment = hasParameters ? VerticalAlignment.Top : VerticalAlignment.Center;
            ClearButtonHost.Height = hasParameters ? ParameterRowHeight : double.NaN;
            ClearButtonHost.VerticalAlignment = hasParameters ? VerticalAlignment.Top : VerticalAlignment.Center;

            TriggerBadge.ToolTip = BuildTemplateToolTip(template);
            TitleText.ToolTip = showTitle ? BuildTemplateToolTip(template) : null;

            RootBorder.Visibility = Visibility.Visible;
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    internal void Clear()
    {
        if (ActiveTemplate is null && _slots.Count == 0 && RootBorder.Visibility == Visibility.Collapsed)
        {
            return;
        }

        _suppressEvents = true;
        try
        {
            ActiveTemplate = null;
            _slots.Clear();
            ParametersPanel.Children.Clear();
            TriggerText.Text = string.Empty;
            TitleText.Text = string.Empty;
            TitleText.Visibility = Visibility.Collapsed;
            ParamDivider.Visibility = Visibility.Collapsed;
            ParametersPanel.Visibility = Visibility.Collapsed;
            TriggerAnchor.Height = double.NaN;
            TriggerAnchor.VerticalAlignment = VerticalAlignment.Center;
            ClearButtonHost.Height = double.NaN;
            ClearButtonHost.VerticalAlignment = VerticalAlignment.Center;
            TriggerBadge.ToolTip = null;
            TitleText.ToolTip = null;
            RootBorder.Visibility = Visibility.Collapsed;
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    internal IReadOnlyDictionary<string, string> GetParameterValues()
    {
        var values = new Dictionary<string, string>(_slots.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var slot in _slots)
        {
            var value = slot.GetValue();
            if (!string.IsNullOrEmpty(value))
            {
                values[slot.Definition.Name] = value;
            }
        }

        return values;
    }

    internal bool FocusFirstEmptyTextParameter()
    {
        foreach (var slot in _slots)
        {
            if (slot.IsEmptyRequiredText)
            {
                slot.Focus();
                return true;
            }
        }

        foreach (var slot in _slots)
        {
            if (slot.IsEmptyTextWithoutDefault)
            {
                slot.Focus();
                return true;
            }
        }

        return false;
    }

    internal IReadOnlyList<string> ValidateAndHighlightMissing()
    {
        List<string>? missing = null;
        ParameterSlot? firstMissing = null;

        foreach (var slot in _slots)
        {
            var isMissing = slot.IsEmptyRequiredText;
            slot.SetValidationError(isMissing);
            if (isMissing)
            {
                missing ??= [];
                missing.Add(slot.Definition.Name);
                firstMissing ??= slot;
            }
        }

        firstMissing?.Focus();
        return missing is null ? [] : missing;
    }

    internal bool FocusFirstParameter()
    {
        if (_slots.Count == 0)
        {
            return false;
        }

        _slots[0].Focus();
        return true;
    }

    internal bool FocusLastParameter()
    {
        if (_slots.Count == 0)
        {
            return false;
        }

        _slots[^1].Focus();
        return true;
    }

    internal bool TryCloseOpenDropdown()
    {
        foreach (var slot in _slots)
        {
            if (slot.TryCloseDropdown())
            {
                return true;
            }
        }

        return false;
    }

    internal void RefreshLocalizedText()
    {
        var requiredHint = Loc.Get("Str_Launcher_TemplateParamRequiredPlaceholder");
        var optionalHint = Loc.Get("Str_Launcher_TemplateParamOptionalPlaceholder");
        foreach (var slot in _slots)
        {
            slot.RefreshPlaceholder(requiredHint, optionalHint);
        }
    }

    private void BuildParameterSlots(
        PromptTemplate template,
        IReadOnlyDictionary<string, string>? initialValues)
    {
        _slots.Clear();
        ParametersPanel.Children.Clear();
        _groupGeneration++;

        var parameters = TemplateParameterParser.Parse(template.Template).Parameters;
        if (parameters.Count == 0)
        {
            return;
        }

        var requiredHint = Loc.Get("Str_Launcher_TemplateParamRequiredPlaceholder");
        var optionalHint = Loc.Get("Str_Launcher_TemplateParamOptionalPlaceholder");
        for (var i = 0; i < parameters.Count; i++)
        {
            var definition = parameters[i];
            var initialValue = ResolveInitialValue(definition, initialValues);
            var slotIndex = i;

            var container = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                MinHeight = ParameterRowHeight,
                Margin = new Thickness(0, 0, 12, 4),
            };

            var labelPanel = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            };

            var label = new TextBlock
            {
                Text = definition.Name,
                FontFamily = UiFontFamily,
                FontSize = 11.5,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center,
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            labelPanel.Children.Add(label);

            if (definition.IsRequired)
            {
                var requiredMark = new TextBlock
                {
                    Text = "*",
                    FontFamily = UiFontFamily,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 0, 0, 0),
                };
                requiredMark.SetResourceReference(TextBlock.ForegroundProperty, "DangerFg");
                labelPanel.Children.Add(requiredMark);
            }

            container.Children.Add(labelPanel);

            ParameterSlot slot;
            if (definition.IsChoice && definition.Options.Count <= SegmentedChoiceThreshold)
            {
                slot = CreateSegmentedSlot(definition, initialValue, slotIndex, out var control);
                container.Children.Add(control);
            }
            else if (definition.IsChoice)
            {
                slot = CreateComboBoxSlot(definition, initialValue, slotIndex, out var control);
                container.Children.Add(control);
            }
            else
            {
                slot = CreateTextSlot(definition, initialValue, requiredHint, optionalHint, slotIndex, out var control);
                container.Children.Add(control);
            }

            _slots.Add(slot);
            ParametersPanel.Children.Add(container);
        }
    }

    private TextParameterSlot CreateTextSlot(
        TemplateParameterDefinition definition,
        string initialValue,
        string requiredHint,
        string optionalHint,
        int slotIndex,
        out UIElement element)
    {
        var grid = new Grid
        {
            VerticalAlignment = VerticalAlignment.Center,
        };

        var textBox = new System.Windows.Controls.TextBox
        {
            Style = (Style)FindResource("CompactParamTextBoxStyle"),
            FontFamily = UiFontFamily,
            AcceptsReturn = false,
            AcceptsTab = false,
            Text = initialValue,
        };

        var placeholder = new TextBlock
        {
            Text = definition.HasDefault
                ? definition.DefaultValue
                : definition.IsRequired
                    ? requiredHint
                    : optionalHint,
            FontFamily = UiFontFamily,
            FontSize = 12,
            Margin = new Thickness(8, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 200,
            Visibility = string.IsNullOrEmpty(initialValue) ? Visibility.Visible : Visibility.Collapsed,
        };
        placeholder.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

        textBox.TextChanged += (_, _) =>
        {
            placeholder.Visibility = string.IsNullOrEmpty(textBox.Text) ? Visibility.Visible : Visibility.Collapsed;
            if (!string.IsNullOrWhiteSpace(textBox.Text) && textBox.Tag is "Error")
            {
                textBox.Tag = null;
            }

            NotifyValuesChanged();
        };

        textBox.PreviewKeyDown += (_, e) => HandleSlotKeyDown(slotIndex, e, allowEnter: true);

        grid.Children.Add(textBox);
        grid.Children.Add(placeholder);
        element = grid;
        return new TextParameterSlot(definition, textBox, placeholder);
    }

    private SegmentedParameterSlot CreateSegmentedSlot(
        TemplateParameterDefinition definition,
        string initialValue,
        int slotIndex,
        out UIElement element)
    {
        var options = BuildDisplayOptions(definition, initialValue);
        var selectedValue = string.IsNullOrEmpty(initialValue) ? definition.DefaultValue : initialValue;
        var groupName = $"TemplateParam_{_groupGeneration}_{slotIndex}";

        var track = new Border
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(2),
            MinHeight = ParameterRowHeight,
            VerticalAlignment = VerticalAlignment.Center,
        };
        track.SetResourceReference(Border.BackgroundProperty, "BgSegmentTrack");
        track.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");

        var panel = new StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
        };

        var radios = new List<System.Windows.Controls.RadioButton>(options.Count);
        var slot = new SegmentedParameterSlot(definition, radios);

        for (var i = 0; i < options.Count; i++)
        {
            var optionText = options[i];
            var isSelected = string.Equals(optionText, selectedValue, StringComparison.OrdinalIgnoreCase);
            var radio = new System.Windows.Controls.RadioButton
            {
                Style = (Style)FindResource("CompactSegmentedRadioStyle"),
                FontFamily = UiFontFamily,
                Content = optionText,
                Tag = optionText,
                GroupName = groupName,
                IsChecked = isSelected,
                IsTabStop = isSelected,
            };

            radio.Checked += (_, _) =>
            {
                slot.SyncTabStops();
                NotifyValuesChanged();
            };

            radio.PreviewKeyDown += (_, e) =>
            {
                if (Keyboard.Modifiers == ModifierKeys.None && e.Key is Key.Left or Key.Up)
                {
                    e.Handled = true;
                    slot.MoveSelection(-1);
                    return;
                }

                if (Keyboard.Modifiers == ModifierKeys.None && e.Key is Key.Right or Key.Down)
                {
                    e.Handled = true;
                    slot.MoveSelection(1);
                    return;
                }

                HandleSlotKeyDown(slotIndex, e, allowEnter: true);
            };

            radios.Add(radio);
            panel.Children.Add(radio);
        }

        if (radios.Count > 0 && radios.All(r => r.IsChecked != true))
        {
            radios[0].IsChecked = true;
            radios[0].IsTabStop = true;
        }

        track.Child = panel;
        element = track;
        return slot;
    }

    private ComboBoxParameterSlot CreateComboBoxSlot(
        TemplateParameterDefinition definition,
        string initialValue,
        int slotIndex,
        out UIElement element)
    {
        var options = BuildDisplayOptions(definition, initialValue);
        var selectedValue = string.IsNullOrEmpty(initialValue) ? definition.DefaultValue : initialValue;

        var combo = new System.Windows.Controls.ComboBox
        {
            Style = (Style)FindResource("CompactParamComboBoxStyle"),
            FontFamily = UiFontFamily,
            ItemsSource = options,
            SelectedItem = options.FirstOrDefault(o => string.Equals(o, selectedValue, StringComparison.OrdinalIgnoreCase))
                           ?? options[0],
        };

        combo.SelectionChanged += (_, _) => NotifyValuesChanged();
        combo.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Tab)
            {
                if (combo.IsDropDownOpen)
                {
                    combo.IsDropDownOpen = false;
                }

                HandleSlotKeyDown(slotIndex, e, allowEnter: false);
                return;
            }

            if (!combo.IsDropDownOpen)
            {
                HandleSlotKeyDown(slotIndex, e, allowEnter: true);
            }
        };

        element = combo;
        return new ComboBoxParameterSlot(definition, combo);
    }

    private void HandleSlotKeyDown(int slotIndex, System.Windows.Input.KeyEventArgs e, bool allowEnter)
    {
        if (e.Key == Key.Tab && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift)
        {
            e.Handled = true;
            var delta = Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1;
            MoveFocusFromSlot(slotIndex, delta);
            return;
        }

        if (!allowEnter || e.Key != Key.Enter)
        {
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            SubmitRequested?.Invoke(LaunchMode.OpenAgent);
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            e.Handled = true;
            if (_slots[slotIndex].IsEmptyRequiredText)
            {
                _slots[slotIndex].SetValidationError(true);
                return;
            }

            MoveFocusFromSlot(slotIndex, 1);
        }
    }

    private void MoveFocusFromSlot(int slotIndex, int delta)
    {
        var next = slotIndex + delta;
        if (next >= 0 && next < _slots.Count)
        {
            _slots[next].Focus();
            return;
        }

        FocusPromptRequested?.Invoke();
    }

    private void NotifyValuesChanged()
    {
        if (!_suppressEvents)
        {
            ValuesChanged?.Invoke();
        }
    }

    private void OnClearClick(object sender, RoutedEventArgs e) => ClearRequested?.Invoke();

    private static System.Windows.Controls.ToolTip? BuildTemplateToolTip(PromptTemplate template)
    {
        var title = template.Title?.Trim();
        var description = template.Description?.Trim();
        var body = (template.Template ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(description) && string.IsNullOrEmpty(body))
        {
            return null;
        }

        var content = new StackPanel();
        var hasHeader = !string.IsNullOrEmpty(title) || !string.IsNullOrEmpty(description);
        if (hasHeader)
        {
            var headerText = new TextBlock
            {
                FontFamily = UiFontFamily,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
            };

            if (!string.IsNullOrEmpty(title))
            {
                var titleRun = new Run(title)
                {
                    FontWeight = FontWeights.SemiBold,
                };
                titleRun.SetResourceReference(TextElement.ForegroundProperty, "TextPrimary");
                headerText.Inlines.Add(titleRun);
            }

            if (!string.IsNullOrEmpty(description))
            {
                if (!string.IsNullOrEmpty(title))
                {
                    var sepRun = new Run(" · ");
                    sepRun.SetResourceReference(TextElement.ForegroundProperty, "TextMuted");
                    headerText.Inlines.Add(sepRun);
                }

                var descRun = new Run(description);
                descRun.SetResourceReference(
                    TextElement.ForegroundProperty,
                    string.IsNullOrEmpty(title) ? "TextPrimary" : "TextSecondary");
                headerText.Inlines.Add(descRun);
            }

            content.Children.Add(headerText);
        }

        if (!string.IsNullOrEmpty(body))
        {
            var preview = body.Length > HeaderToolTipBodyMaxLength
                ? body[..HeaderToolTipBodyMaxLength].TrimEnd() + "…"
                : body;
            var bodyText = new TextBlock
            {
                Text = preview,
                FontFamily = MonoFontFamily,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = hasHeader ? new Thickness(0, 6, 0, 0) : new Thickness(0),
            };
            bodyText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            content.Children.Add(bodyText);
        }

        return new System.Windows.Controls.ToolTip
        {
            MaxWidth = 420,
            Content = content,
        };
    }

    private static string ResolveInitialValue(
        TemplateParameterDefinition definition,
        IReadOnlyDictionary<string, string>? initialValues)
    {
        if (initialValues is not null && initialValues.TryGetValue(definition.Name, out var raw))
        {
            var trimmed = raw?.Trim() ?? string.Empty;
            if (!definition.IsChoice && string.Equals(trimmed, definition.DefaultValue, StringComparison.Ordinal))
            {
                return string.Empty;
            }

            return trimmed;
        }

        return definition.IsChoice ? definition.DefaultValue : string.Empty;
    }

    private static IReadOnlyList<string> BuildDisplayOptions(
        TemplateParameterDefinition definition,
        string initialValue)
    {
        if (string.IsNullOrWhiteSpace(initialValue) ||
            definition.Options.Any(o => string.Equals(o, initialValue, StringComparison.OrdinalIgnoreCase)))
        {
            return definition.Options;
        }

        // Keep a custom value supplied via history or CLI visible and selectable so nothing is silently lost.
        return [.. definition.Options, initialValue];
    }

    private abstract class ParameterSlot(TemplateParameterDefinition definition)
    {
        public TemplateParameterDefinition Definition { get; } = definition;
        public virtual bool IsEmptyRequiredText => false;
        public virtual bool IsEmptyTextWithoutDefault => false;
        public abstract string GetValue();
        public abstract void Focus();
        public virtual void SetValidationError(bool hasError) { }
        public virtual bool TryCloseDropdown() => false;
        public virtual void RefreshPlaceholder(string requiredHint, string optionalHint) { }
    }

    private sealed class TextParameterSlot(
        TemplateParameterDefinition definition,
        System.Windows.Controls.TextBox textBox,
        TextBlock placeholder) : ParameterSlot(definition)
    {
        public override bool IsEmptyRequiredText =>
            Definition.IsRequired && string.IsNullOrWhiteSpace(textBox.Text);

        public override bool IsEmptyTextWithoutDefault =>
            !Definition.HasDefault && string.IsNullOrWhiteSpace(textBox.Text);

        public override string GetValue() => textBox.Text.Trim();

        public override void Focus()
        {
            _ = Keyboard.Focus(textBox);
            textBox.Focus();
            textBox.CaretIndex = textBox.Text.Length;
        }

        public override void SetValidationError(bool hasError) =>
            textBox.Tag = hasError ? "Error" : null;

        public override void RefreshPlaceholder(string requiredHint, string optionalHint)
        {
            if (!Definition.HasDefault)
            {
                placeholder.Text = Definition.IsRequired ? requiredHint : optionalHint;
            }
        }
    }

    private sealed class SegmentedParameterSlot(
        TemplateParameterDefinition definition,
        List<System.Windows.Controls.RadioButton> radios) : ParameterSlot(definition)
    {
        public override string GetValue()
        {
            var selected = radios.FirstOrDefault(r => r.IsChecked == true);
            return selected?.Tag as string ?? Definition.DefaultValue;
        }

        public override void Focus()
        {
            var target = radios.FirstOrDefault(r => r.IsChecked == true) ?? radios.FirstOrDefault();
            if (target is not null)
            {
                _ = Keyboard.Focus(target);
                target.Focus();
            }
        }

        public void SyncTabStops()
        {
            foreach (var radio in radios)
            {
                radio.IsTabStop = radio.IsChecked == true;
            }
        }

        public void MoveSelection(int delta)
        {
            if (radios.Count == 0)
            {
                return;
            }

            var current = radios.FindIndex(r => r.IsChecked == true);
            if (current < 0)
            {
                current = 0;
            }

            var next = (current + delta + radios.Count) % radios.Count;
            radios[next].IsChecked = true;
            _ = Keyboard.Focus(radios[next]);
            radios[next].Focus();
        }
    }

    private sealed class ComboBoxParameterSlot(
        TemplateParameterDefinition definition,
        System.Windows.Controls.ComboBox comboBox) : ParameterSlot(definition)
    {
        public override string GetValue() => comboBox.SelectedItem as string ?? Definition.DefaultValue;

        public override void Focus()
        {
            _ = Keyboard.Focus(comboBox);
            comboBox.Focus();
        }

        public override bool TryCloseDropdown()
        {
            if (!comboBox.IsDropDownOpen)
            {
                return false;
            }

            comboBox.IsDropDownOpen = false;
            return true;
        }
    }
}
