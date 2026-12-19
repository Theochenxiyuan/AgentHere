using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.Shell;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI.Settings.Controls;

public partial class TemplateShareOverlay : System.Windows.Controls.UserControl
{
    private ISettingsPageHost? _host;
    private TemplateImportPlan? _plan;
    private TemplateImportResult? _preview;
    private Func<TemplateImportResult, bool>? _apply;
    private TemplateShareRow[] _rows = [];
    private IInputElement? _restoreFocus;
    private bool _batch;

    public TemplateShareOverlay() => InitializeComponent();

    internal bool IsOpen => Visibility == Visibility.Visible;
    internal void UpdateShadow(bool isDark) => Shadow.Opacity = isDark ? 0.55 : 0.22;

    internal void OpenExport(ISettingsPageHost host, IReadOnlyList<PromptTemplate> templates, string? selectedTrigger)
    {
        _rows = templates.Select(t => new TemplateShareRow(new TemplateImportItem(t, null, false),
            t.Trigger == selectedTrigger, RefreshSummary)).ToArray();
        PackageName.Clear();
        PackageDescription.Clear();
        Open(host, "");
    }

    internal void OpenImport(ISettingsPageHost host, ConfigShareBundle bundle, TemplateImportPlan plan,
        Func<TemplateImportResult, bool> apply)
    {
        _plan = plan;
        _apply = apply;
        _rows = plan.Items.Select(item => new TemplateShareRow(item, !item.IsIdentical, RefreshSummary)).ToArray();
        Open(host, string.Join(" · ", new[] { bundle.Name, bundle.Description }.Where(s => !string.IsNullOrWhiteSpace(s))));
    }

    private void Open(ISettingsPageHost host, string info)
    {
        _host = host;
        _restoreFocus = Keyboard.FocusedElement;
        var import = _plan is not null;
        Heading.SetResourceReference(TextBlock.TextProperty, import ? "Str_Share_ImportTitle" : "Str_Share_ExportTitle");
        Confirm.SetResourceReference(ContentProperty, import ? "Str_Share_Confirm" : "Str_Share_Copy");
        Metadata.Visibility = SaveFile.Visibility = import ? Visibility.Collapsed : Visibility.Visible;
        SelectionLabel.Visibility = import ? Visibility.Collapsed : Visibility.Visible;
        PackageInfo.Text = info;
        PackageInfo.ToolTip = info;
        PackageInfo.Visibility = info.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        GlobalPolicy.Visibility = _rows.Any(r => r.ShowAction) ? Visibility.Visible : Visibility.Collapsed;
        OverwriteOption.IsEnabled = _rows.Any(r => r.ShowAction && r.CanOverwrite);
        Policy.SelectedIndex = 0;
        Rows.ItemsSource = _rows;
        RefreshSummary();
        Visibility = Visibility.Visible;
        Rows.ApplyTemplate();
        if (Rows.Template.FindName("Scroller", Rows) is ScrollViewer scroller)
        {
            scroller.ScrollToTop();
        }
        if (import) AllButton.Focus();
        else PackageName.Focus();
    }

    internal void Close()
    {
        if (!IsOpen) return;
        Visibility = Visibility.Collapsed;
        Rows.ItemsSource = null;
        _rows = [];
        _plan = null;
        _preview = null;
        _apply = null;
        _host = null;
        if (_restoreFocus is not null) Keyboard.Focus(_restoreFocus);
        _restoreFocus = null;
    }

    internal void RefreshLocalizedText()
    {
        if (!IsOpen) return;
        foreach (var row in _rows) row.RefreshLocalizedText();
        RefreshSummary();
    }

    private void RefreshSummary()
    {
        if (_batch) return;
        if (_plan is null)
        {
            var selected = _rows.Count(r => r.Selected);
            Summary.Text = Loc.Format("Str_Share_Selected", selected, _rows.Length);
            Confirm.IsEnabled = SaveFile.IsEnabled = selected > 0;
            return;
        }

        _preview = _plan.Resolve(_rows.Select(r => r.Choice).ToArray());
        for (var i = 0; i < _rows.Length; i++)
        {
            var row = _rows[i];
            row.Renamed = _preview.Applied.TryGetValue(i, out var model) && model.Trigger != row.Template.Trigger
                ? Loc.Format("Str_Share_Renamed", model.Trigger) : null;
        }

        Summary.Text = Loc.Format("Str_Share_Total", _preview.Imported, _rows.Length - _preview.Imported);
        Confirm.IsEnabled = _preview.Imported > 0;
    }

    private void SetAll(Action<TemplateShareRow> update)
    {
        _batch = true;
        foreach (var row in _rows) update(row);
        _batch = false;
        RefreshSummary();
    }

    private void OnPolicyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsOpen && Policy.SelectedIndex >= 0) SetAll(row => row.ActionIndex = Policy.SelectedIndex);
    }

    private void OnSelectAll(object sender, RoutedEventArgs e) => SetAll(row => row.Selected = true);
    private void OnSelectNone(object sender, RoutedEventArgs e) => SetAll(row => row.Selected = false);
    private void OnCancel(object sender, RoutedEventArgs e) => Close();
    private void OnBackdrop(object sender, MouseButtonEventArgs e) => Close();

    private ConfigShareBundle BuildExport() => new(
        _rows.Where(row => row.Selected).Select(row => row.Template).ToArray(),
        PackageName.Text, PackageDescription.Text);

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        if (_plan is not null)
        {
            if (_preview is { Imported: > 0 } && _apply?.Invoke(_preview) == true) Close();
            return;
        }

        if (!ClipboardTextWriter.TrySetText(BuildExport().ToJson()))
        {
            _host?.ShowStatus(Loc.Get("Str_Inline_Notice_CopyFailed"), true);
            return;
        }

        _host?.ShowStatus(Loc.Get("Str_Share_Copied"), false);
        Close();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (_host is null) return;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Loc.Get("Str_Share_Save"),
            Filter = Loc.Get("Str_Share_Filter"),
            DefaultExt = ".json",
            FileName = "AgentHere-templates.json",
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;

        var path = Path.GetFullPath(dialog.FileName);
        string[] configs = [LauncherConfigStore.TemplatesFileName, LauncherConfigStore.SettingsFileName,
            LauncherConfigStore.CustomTargetsFileName];
        if (configs.Any(name => string.Equals(path, Path.Combine(_host.ConfigDirectory, name), StringComparison.OrdinalIgnoreCase)))
        {
            _host.ShowStatus(Loc.Get("Str_Share_ConfigPath"), true);
            return;
        }

        try
        {
            BuildExport().Save(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _host.ShowStatus(Loc.Get("Str_Share_WriteFailed"), true);
            return;
        }

        _host.ShowStatus(Loc.Get("Str_Share_Saved"), false);
        Close();
    }
}
