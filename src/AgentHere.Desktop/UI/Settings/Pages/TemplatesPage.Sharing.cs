using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AgentHere.Core.Config;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Settings.Models;

namespace AgentHere.Desktop.UI.Settings.Pages;

public partial class TemplatesPage
{
    private PromptTemplate[] GetCommittedTemplates() =>
        _templates.Where(t => !t.IsNewDraft).Select(t => t.ToCommittedModel()).ToArray();

    private void OnExportClick(object sender, RoutedEventArgs e)
    {
        var selected = TemplatesListBox.SelectedItem as EditableTemplate;
        _host?.ShowTemplateExport(GetCommittedTemplates(), selected?.CommittedTrigger);
    }

    private void OnImportClick(object sender, RoutedEventArgs e) => ImportMenu.IsOpen = true;
    private void OnImportMenuOpened(object sender, EventArgs e)
    {
        ImportButton.IsHitTestVisible = false;
        PasteButton.Focus();
    }

    private void OnImportMenuClosed(object sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!ImportMenu.IsOpen) ImportButton.IsHitTestVisible = true;
        });

    internal bool DismissImportMenu()
    {
        if (!ImportMenu.IsOpen) return false;
        ImportMenu.IsOpen = false;
        ImportButton.Focus();
        return true;
    }

    private void OnImportMenuKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = DismissImportMenu();
        }
        else if (e.Key is Key.Up or Key.Down)
        {
            if (PasteButton.IsKeyboardFocused) OpenButton.Focus();
            else PasteButton.Focus();
            e.Handled = true;
        }
    }

    private async void OnPasteClick(object sender, RoutedEventArgs e)
    {
        DismissImportMenu();
        await PreviewImportAsync(null);
    }

    private async void OnOpenClick(object sender, RoutedEventArgs e)
    {
        DismissImportMenu();
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.Get("Str_Share_Open"),
            Filter = Loc.Get("Str_Share_Filter"),
            DefaultExt = ".json",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            await PreviewImportAsync(dialog.FileName);
        }
    }

    private async Task PreviewImportAsync(string? filePath)
    {
        if (_host is null) return;
        ConfigShareBundle bundle;
        ImportButton.IsEnabled = ExportButton.IsEnabled = false;
        try
        {
            var text = filePath is null ? System.Windows.Clipboard.GetText() : await File.ReadAllTextAsync(filePath);
            bundle = await Task.Run(() => ConfigShareBundle.Parse(text));
        }
        catch (FormatException ex)
        {
            _host.ShowStatus(ex.Message, true);
            return;
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            _host.ShowStatus(Loc.Get("Str_Share_ClipboardFailed"), true);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _host.ShowStatus(Loc.Get("Str_Share_ReadFailed"), true);
            return;
        }
        finally
        {
            ImportButton.IsEnabled = true;
            ExportButton.IsEnabled = _templates.Any(t => !t.IsNewDraft);
        }

        if (!IsVisible) return;
        var local = GetCommittedTemplates();
        var dirty = _templates.Where(t => t.IsDirty).Select(t => t.CommittedTrigger);
        var plan = new TemplateImportPlan(local, bundle, dirty);
        _host.ShowTemplateImport(bundle, plan, result => ApplyImport(local, result, plan.Items.Count));
    }

    private bool ApplyImport(PromptTemplate[] local, TemplateImportResult result, int total)
    {
        var message = Loc.Format("Str_Share_Imported", result.Imported, total - result.Imported);
        if (_host?.PersistTemplates(result.Templates, message) != true) return false;

        // Saved items precede the optional new draft. Keep unrelated editor objects and their drafts alive.
        EditableTemplate? first = null;
        for (var i = 0; i < result.Templates.Count; i++)
        {
            var model = result.Templates[i];
            if (i < local.Length && ReferenceEquals(local[i], model)) continue;

            var item = EditableTemplate.FromModel(model);
            if (i < local.Length) _templates[i] = item;
            else _templates.Insert(i, item);
            first ??= item;
        }

        if (first is not null)
        {
            TemplatesListBox.SelectedItem = first;
            TemplatesListBox.ScrollIntoView(first);
            UpdateTemplateEditor();
        }

        return true;
    }
}
