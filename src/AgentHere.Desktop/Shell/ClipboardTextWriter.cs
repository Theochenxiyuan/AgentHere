using System.Runtime.InteropServices;

namespace AgentHere.Desktop.Shell;

internal static class ClipboardTextWriter
{
    /// <summary>Writes text to the clipboard, retrying briefly while another process holds it open.</summary>
    public static bool TrySetText(string text)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return true;
            }
            catch (ExternalException) when (attempt < 2)
            {
                Thread.Sleep(20);
            }
            catch (ExternalException)
            {
                return false;
            }
        }

        return false;
    }
}
