using System.Windows;
using AgentHere.Desktop.Localization;
using AgentHere.Desktop.UI.Launcher.Models;

namespace AgentHere.Desktop.UI.Launcher.Controls;

public partial class PastedTextPreview : System.Windows.Controls.UserControl
{
    // A read-only TextBox slows down badly past a few hundred KB; the full text still goes to the agent.
    private const int MaxDisplayedLength = 200_000;

    public PastedTextPreview()
    {
        InitializeComponent();
    }

    internal event Action? ExpandRequested;
    internal event Action? RemoveRequested;

    internal void Show(ContextCapsuleItem capsule, int lineCount)
    {
        var text = capsule.RawText ?? string.Empty;
        TitleText.Text = Loc.Format("Str_Launcher_PastedTextPreviewTitle", capsule.TextNumber);
        var meta = Loc.Format("Str_Launcher_PastedTextPreviewMeta", lineCount, text.Length);
        MetaText.Text = capsule.IsFileBackedText
            ? meta + " · " + Loc.Get("Str_Launcher_PastedTextSentAsFile")
            : meta;
        ContentBox.Text = text.Length > MaxDisplayedLength
            ? text[..MaxDisplayedLength] + "\n…"
            : text;
        ContentBox.ScrollToHome();
    }

    internal void Clear()
    {
        ContentBox.Clear();
    }

    private void OnExpandClick(object sender, RoutedEventArgs e) => ExpandRequested?.Invoke();

    private void OnRemoveClick(object sender, RoutedEventArgs e) => RemoveRequested?.Invoke();
}
