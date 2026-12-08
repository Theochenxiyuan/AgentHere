using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Launcher.Controls;

namespace AgentHere.Desktop.UI.Settings.Controls;

/// <summary>Saved one-shot result of a history entry: a meta line, a copy button, and the Markdown-rendered text.</summary>
public partial class HistoryOutputSection : System.Windows.Controls.UserControl
{
    private readonly DispatcherTimer _copyFeedbackTimer;
    private string _text = string.Empty;
    private PromptHistoryOutput? _info;
    private string? _workingDirectory;

    public HistoryOutputSection()
    {
        InitializeComponent();
        _copyFeedbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _copyFeedbackTimer.Tick += (_, _) => ResetCopyFeedback();
    }

    internal event Action<string>? CopyFailed;

    /// <param name="workingDirectory">Folder whose files become clickable in the result; null disables links.</param>
    internal void Show(string text, PromptHistoryOutput info, string? workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(info);
        _text = text;
        _info = info;
        _workingDirectory = workingDirectory;
        ResetCopyFeedback();
        Render();
        OutputBox.ScrollToHome();
        Visibility = Visibility.Visible;
    }

    internal void Hide()
    {
        _text = string.Empty;
        _info = null;
        _workingDirectory = null;
        ResetCopyFeedback();
        OutputBox.Document = new FlowDocument { PagePadding = new Thickness(0) };
        Visibility = Visibility.Collapsed;
    }

    private void Render()
    {
        MetaText.Text = FormatMeta(_info!);
        OutputBox.Document = MarkdownFlowDocumentRenderer.Render(_text, OutputBox, new WorkspacePathLinker(_workingDirectory));
    }

    private static string FormatMeta(PromptHistoryOutput info)
    {
        var parts = new List<string>(3);
        if (info.ElapsedMilliseconds is { } elapsed)
        {
            parts.Add(InlineOutputPolicy.FormatElapsed(TimeSpan.FromMilliseconds(elapsed)));
        }

        if (info.Partial)
        {
            parts.Add(Loc.Get("Str_Settings_History_Output_Partial"));
        }

        if (info.Truncated)
        {
            parts.Add(Loc.Get("Str_Settings_History_Output_Truncated"));
        }

        return string.Join(" · ", parts);
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        if (_text.Length == 0)
        {
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(_text);
            ShowCopyFeedback();
        }
        catch (System.Runtime.InteropServices.ExternalException exception)
        {
            CopyFailed?.Invoke(exception.Message);
        }
    }

    private void ShowCopyFeedback()
    {
        _copyFeedbackTimer.Stop();
        CopyIcon.Visibility = Visibility.Collapsed;
        CopyCheckIcon.Visibility = Visibility.Visible;
        CopyLabel.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Str_Settings_History_Copied");
        CopyLabel.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "SuccessFg");
        _copyFeedbackTimer.Start();
    }

    private void ResetCopyFeedback()
    {
        _copyFeedbackTimer.Stop();
        CopyIcon.Visibility = Visibility.Visible;
        CopyCheckIcon.Visibility = Visibility.Collapsed;
        CopyLabel.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Str_Settings_History_Copy");
        CopyLabel.ClearValue(System.Windows.Controls.TextBlock.ForegroundProperty);
    }

    /// <summary>Hands the wheel to the page's scroll viewer once the result box reaches its top or bottom.</summary>
    private void OnOutputPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var canScrollUp = OutputBox.VerticalOffset > 0.5;
        var canScrollDown = OutputBox.VerticalOffset + OutputBox.ViewportHeight < OutputBox.ExtentHeight - 0.5;
        if ((e.Delta > 0 && canScrollUp) || (e.Delta < 0 && canScrollDown))
        {
            return;
        }

        e.Handled = true;
        RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
        {
            RoutedEvent = MouseWheelEvent,
            Source = this,
        });
    }
}
