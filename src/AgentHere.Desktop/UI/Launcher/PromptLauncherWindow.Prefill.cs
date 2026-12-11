using AgentHere.Core.Activation;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI;

/// <summary>Applies what a command-line launch asks to fill in. Nothing here sends the prompt.</summary>
public partial class PromptLauncherWindow
{
    /// <summary>Selects the requested Agent for this session only; the remembered Agent stays unchanged.</summary>
    private void ApplyPrefillTarget(LaunchPrefill? prefill, List<string> warnings)
    {
        if (prefill?.Target is not { } requested)
        {
            return;
        }

        var target = LaunchPrefillMatcher.FindTarget(BottomBar.Targets, requested);
        if (target is null)
        {
            warnings.Add(Loc.Format("Str_Launcher_Prefill_TargetNotFound", requested));
            return;
        }

        BottomBar.SelectInitialTarget(target.Id);
    }

    /// <summary>Returns the prompt box text the prefill asks for, or <c>null</c> to leave the prompt box as it is.</summary>
    private string? ResolvePrefillPromptText(LaunchPrefill? prefill, List<string> warnings)
    {
        if (prefill is null)
        {
            return null;
        }

        var template = LaunchPrefillMatcher.FindTemplate(_templates, prefill.Template);
        if (prefill.Template is not null && template is null)
        {
            warnings.Add(Loc.Format("Str_Launcher_Prefill_TemplateNotFound", prefill.Template));
        }

        return template is null && prefill.Prompt is null
            ? null
            : LaunchPrefillMatcher.ComposePromptText(template, prefill.Prompt);
    }

    private static void AddMissingPathWarning(LaunchPrefill? prefill, List<string> warnings)
    {
        if (prefill is not { MissingPathCount: > 0 } || string.IsNullOrWhiteSpace(prefill.FirstMissingPath))
        {
            return;
        }

        warnings.Add(prefill.MissingPathCount == 1
            ? Loc.Format("Str_Launcher_Prefill_PathMissing", prefill.FirstMissingPath)
            : Loc.Format("Str_Launcher_Prefill_PathsMissing", prefill.MissingPathCount, prefill.FirstMissingPath));
    }
}
