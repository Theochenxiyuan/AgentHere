using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AgentHere.Core.Activation;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using CheckBox = System.Windows.Controls.CheckBox;
using Button = System.Windows.Controls.Button;

namespace AgentHere.Desktop.UI.Settings.Controls;

public partial class TemplateRuleEditor : System.Windows.Controls.UserControl
{
    private readonly Dictionary<string, CheckBox> _kinds = [];
    private readonly List<string> _extensions = [];
    private bool _loading;

    public TemplateRuleEditor()
    {
        InitializeComponent();
        foreach (var kind in FileKinds.All)
        {
            var chip = new CheckBox { Style = (Style)FindResource("RuleChip") };
            chip.SetResourceReference(ContentProperty, "Str_Rule_" + kind);
            if (kind != "folder")
            {
                chip.ToolTip = new TextBlock
                {
                    Text = string.Join("  ", FileKinds.ExtensionsFor(kind)),
                    MaxWidth = 320,
                    TextWrapping = TextWrapping.Wrap,
                };
            }

            chip.Click += OnKindClick;
            _kinds.Add(kind, chip);
            KindPanel.Children.Add(chip);
        }

        Disclosure.Checked += (_, _) =>
            Dispatcher.BeginInvoke(new Action(BringIntoView), System.Windows.Threading.DispatcherPriority.Loaded);
        System.Windows.DataObject.AddPastingHandler(ExtensionInput, OnPaste);
        LoadRule(null, "");
    }

    internal event Action? Changed;
    internal event Action? InvalidExtension;
    internal string Pending => ExtensionInput.Text;

    internal TemplateSuggestRule? Rule
    {
        get
        {
            var kinds = _kinds.Where(k => k.Value.IsChecked == true).Select(k => k.Key).ToArray();
            if (Any.IsChecked != true && kinds.Length == 0 && _extensions.Count == 0) return null;
            return TemplateSuggestRule.Normalize(new TemplateSuggestRule
            {
                Kinds = kinds, Extensions = _extensions, MinFiles = Minimum.SelectedItem as int? ?? 1,
            });
        }
    }

    internal void LoadRule(TemplateSuggestRule? rule, string pending)
    {
        _loading = true;
        Any.IsChecked = rule is { Kinds.Count: 0, Extensions.Count: 0 };
        foreach (var (kind, chip) in _kinds)
        {
            chip.IsChecked = rule?.Kinds.Contains(kind) == true;
        }

        _extensions.Clear();
        _extensions.AddRange(rule?.Extensions ?? []);
        ExtensionInput.Text = pending;
        var count = rule?.MinFiles ?? 1;
        var options = Enumerable.Range(1, ExplorerActivationProtocol.MaximumSelectedPathCount).ToList();
        if (count > options.Count) options.Add(count);
        Minimum.ItemsSource = options;
        Minimum.SelectedItem = count;
        RenderExtensions();
        _loading = false;
        RefreshSummary();
    }

    private void Notify()
    {
        if (_loading) return;
        RefreshSummary();
        Changed?.Invoke();
    }

    internal static string Summary(TemplateSuggestRule? rule)
    {
        if (rule is null) return Loc.Get("Str_Rule_None");
        var labels = FileKinds.All.Where(rule.Kinds.Contains).Select(k => Loc.Get("Str_Rule_" + k))
            .Concat(rule.Extensions).ToArray();
        var summary = labels.Length == 0 ? Loc.Get("Str_Rule_Any") : string.Join(", ", labels);
        return rule.MinFiles > 1 ? Loc.Format("Str_Rule_Summary", summary, rule.MinFiles) : summary;
    }

    private void RefreshSummary()
    {
        var rule = Rule;
        Disclosure.Content = Summary(rule);
        Disclosure.ToolTip = Disclosure.Content;
        Minimum.IsEnabled = rule is not null;
        Hint.Visibility = Pending.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnAnyClick(object sender, RoutedEventArgs e)
    {
        if (Any.IsChecked == true)
        {
            foreach (var chip in _kinds.Values) chip.IsChecked = false;
            _extensions.Clear();
            ExtensionInput.Clear();
            RenderExtensions();
        }

        Notify();
    }

    private void OnKindClick(object sender, RoutedEventArgs e)
    {
        Any.IsChecked = false;
        Notify();
    }

    private void OnInputChanged(object sender, TextChangedEventArgs e) => Notify();
    private void OnMinimumChanged(object sender, SelectionChangedEventArgs e) => Notify();
    private void OnAddClick(object sender, RoutedEventArgs e) => CommitInput();

    private void OnInputKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.OemComma or Key.Space)
        {
            e.Handled = true;
            CommitInput();
        }
        else if (e.Key == Key.Back && Pending.Length == 0 && _extensions.Count > 0)
        {
            _extensions.RemoveAt(_extensions.Count - 1);
            RenderExtensions();
            Notify();
            e.Handled = true;
        }
    }

    private void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(System.Windows.DataFormats.UnicodeText) is not string text) return;
        e.CancelCommand();
        ExtensionInput.SelectedText = text.ReplaceLineEndings(" ");
        CommitInput();
    }

    internal bool CommitInput()
    {
        var additions = new List<string>();
        foreach (var token in Pending.Split([',', '，', ';', '；', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!TemplateSuggestRule.TryNormalizeExtension(token, out var extension))
            {
                Disclosure.IsChecked = true;
                ExtensionInput.Focus();
                ExtensionInput.SelectAll();
                InvalidExtension?.Invoke();
                return false;
            }

            additions.Add(extension);
        }

        if (additions.Count > 0)
        {
            Any.IsChecked = false;
            foreach (var ext in additions)
            {
                if (!_extensions.Contains(ext)) _extensions.Add(ext);
            }

            RenderExtensions();
        }

        ExtensionInput.Clear();
        Notify();
        return true;
    }

    private void RenderExtensions()
    {
        Extensions.Children.Clear();
        foreach (var ext in _extensions)
        {
            var chip = new Button
            {
                Content = ext + "  ×", Style = (Style)FindResource("PlaceholderChipButtonStyle"),
                Margin = new Thickness(0, 0, 5, 5), ToolTip = Loc.Format("Str_Rule_Remove", ext),
            };
            chip.Click += (_, _) =>
            {
                _extensions.Remove(ext);
                RenderExtensions();
                Notify();
            };
            Extensions.Children.Add(chip);
        }
    }
}
