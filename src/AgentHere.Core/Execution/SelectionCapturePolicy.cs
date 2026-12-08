using System.Text;

namespace AgentHere.Core.Execution;

public sealed record CapturedSelectionText(
    string Text,
    int OriginalLength,
    int ClampedLength,
    int LineCount,
    bool WasTruncated,
    string PreviewText);

public static class SelectionCapturePolicy
{
    public const int MaxSelectedTextLength = 8_000;
    public const int PreviewMaxLength = 1_200;
    public const int PreviewMaxLines = 24;

    private static readonly HashSet<string> BlockedClipboardProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "windowsterminal",
        "wt",
        "conhost",
        "openconsole",
        "wezterm-gui",
        "wezterm",
        "alacritty",
        "tabby",
        "herdr-app",
        "herdr",
        "kero",
        "kero-app",
        "tern",
        "cmd",
        "powershell",
        "pwsh",
        "mintty",
        "hyper",
        "kitty",
        "rio",
        "warp",
        "putty",
        "securecrt",
        "xshell",
        "mobaxterm",
        "conemu",
        "conemu64",
        "cmder",
        "ghostty",
        "foot",
        "agenthere.desktop",
    };

    private static readonly HashSet<string> BlockedClipboardWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "ConsoleWindowClass",
        "CASCADIA_HOSTING_WINDOW_CLASS",
        "VirtualConsoleClass",
        "mintty",
        // File Explorer and the desktop expose all selectable text through UIA; Ctrl+C there only copies files.
        "CabinetWClass",
        "ExploreWClass",
        "Progman",
        "WorkerW",
    };

    public static CapturedSelectionText? NormalizeAndClamp(string? rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return null;
        }

        var normalized = rawText
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        var originalLength = normalized.Length;
        var wasTruncated = originalLength > MaxSelectedTextLength;
        var clamped = wasTruncated
            ? normalized[..MaxSelectedTextLength]
            : normalized;

        var lineBasis = clamped.TrimEnd('\n');
        var lineCount = string.IsNullOrEmpty(lineBasis) ? 1 : lineBasis.Split('\n').Length;
        var preview = BuildPreview(clamped);

        return new CapturedSelectionText(
            Text: clamped,
            OriginalLength: originalLength,
            ClampedLength: clamped.Length,
            LineCount: lineCount,
            WasTruncated: wasTruncated,
            PreviewText: preview);
    }

    public static bool IsClipboardFallbackBlocked(string? processName, string? windowClassName)
    {
        if (!string.IsNullOrWhiteSpace(windowClassName) &&
            BlockedClipboardWindowClasses.Contains(windowClassName.Trim()))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        var normalized = Path.GetFileNameWithoutExtension(processName.Trim());
        return BlockedClipboardProcessNames.Contains(normalized);
    }

    public static string BuildPreview(string text)
    {
        var lines = text.Split('\n');
        var sb = new StringBuilder();
        var maxLines = Math.Min(lines.Length, PreviewMaxLines);
        var truncated = lines.Length > PreviewMaxLines;

        for (var i = 0; i < maxLines; i++)
        {
            if (i > 0)
            {
                sb.Append('\n');
            }

            var remaining = PreviewMaxLength - sb.Length;
            if (remaining <= 0)
            {
                truncated = true;
                break;
            }

            var line = lines[i];
            if (line.Length > remaining)
            {
                sb.Append(line.AsSpan(0, remaining));
                truncated = true;
                break;
            }

            sb.Append(line);
        }

        var result = sb.ToString().TrimEnd();
        return truncated ? result + "\n…" : result;
    }
}
