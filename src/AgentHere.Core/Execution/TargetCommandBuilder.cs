using AgentHere.Core.Config;
using AgentHere.Core.Localization;

namespace AgentHere.Core.Execution;

public sealed class TargetCommandBuilder
{
    private readonly WindowsCommandShimResolver _shimResolver;

    public TargetCommandBuilder(WindowsCommandShimResolver? shimResolver = null)
    {
        _shimResolver = shimResolver ?? new WindowsCommandShimResolver();
    }

    public ExecutionPayload Build(
        TargetProfile target,
        InvocationPayload invocation,
        IReadOnlyList<PromptTemplate>? templates = null,
        string? nonInteractiveExitBehavior = null,
        string? language = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(invocation);

        if (!string.Equals(target.Transport, "terminal-cli", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException($"Unsupported target transport '{target.Transport}'.");
        }

        var activeMode = target.ResolveLaunchMode(invocation.CliLaunchModeId);
        var effectivePromptMode = !string.IsNullOrWhiteSpace(activeMode?.PromptMode)
            ? activeMode.PromptMode
            : target.PromptMode;
        var effectivePromptFlag = !string.IsNullOrWhiteSpace(activeMode?.PromptFlag)
            ? activeMode.PromptFlag
            : target.PromptFlag;
        var effectiveEndOfOptions = !string.IsNullOrWhiteSpace(activeMode?.EndOfOptionsSeparator)
            ? activeMode.EndOfOptionsSeparator
            : string.IsNullOrWhiteSpace(activeMode?.PromptMode)
                ? target.EndOfOptionsSeparator
                : null;
        var effectiveModelFlag = !string.IsNullOrWhiteSpace(activeMode?.ModelFlag)
            ? activeMode.ModelFlag
            : target.ModelFlag;
        var modeUsesNonInteractiveExit = activeMode?.HoldOnExit ?? false;
        var normalizedExitBehavior = NonInteractiveExitBehaviors.Normalize(nonInteractiveExitBehavior);
        var holdOnExit = modeUsesNonInteractiveExit &&
            !string.Equals(normalizedExitBehavior, NonInteractiveExitBehaviors.AutoClose, StringComparison.OrdinalIgnoreCase);
        var holdOnlyOnError = holdOnExit &&
            string.Equals(normalizedExitBehavior, NonInteractiveExitBehaviors.HoldOnError, StringComparison.OrdinalIgnoreCase);

        var shouldPassPrompt =
            invocation.Mode == LaunchMode.SendTask &&
            !string.Equals(effectivePromptMode, "clipboard", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(effectivePromptMode, "none", StringComparison.OrdinalIgnoreCase);

        var composedPrompt = shouldPassPrompt
            ? PromptComposer.Compose(
                invocation.Cwd,
                invocation.SelectedPaths,
                invocation.Prompt,
                templates,
                invocation.SelectedText,
                invocation.PastedTexts,
                invocation.AdditionalInstructions)
            : string.Empty;

        var resolved = _shimResolver.Resolve(target.Executable);
        var modePrefixArgs = activeMode?.PrefixArgs ?? [];
        var args = new List<string>(resolved.PrefixArguments.Count + modePrefixArgs.Count + target.ExtraArgs.Count + 4);
        args.AddRange(resolved.PrefixArguments);
        if (modePrefixArgs.Count > 0)
        {
            args.AddRange(modePrefixArgs);
        }

        if (!string.IsNullOrWhiteSpace(effectiveModelFlag) && !string.IsNullOrWhiteSpace(invocation.ModelId))
        {
            args.Add(effectiveModelFlag.Trim());
            args.Add(invocation.ModelId.Trim());
        }

        if (target.ExtraArgs is { Count: > 0 })
        {
            args.AddRange(target.ExtraArgs);
        }

        if (!string.IsNullOrEmpty(composedPrompt))
        {
            if (string.Equals(effectivePromptMode, "flag", StringComparison.OrdinalIgnoreCase))
            {
                var flag = string.IsNullOrWhiteSpace(effectivePromptFlag) ? "--prompt" : effectivePromptFlag.Trim();
                args.Add(flag);
                args.Add(composedPrompt);
            }
            else if (string.Equals(effectivePromptMode, "positional", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(effectiveEndOfOptions))
                {
                    args.Add(effectiveEndOfOptions.Trim());
                }

                args.Add(composedPrompt);
            }
            else
            {
                throw new NotSupportedException($"Unsupported promptMode '{effectivePromptMode}' for target '{target.Id}'.");
            }
        }

        var isNonDefaultMode = activeMode is not null &&
            target.LaunchModes.Count > 1 &&
            !string.Equals(activeMode.Id, target.LaunchModes[0].Id, StringComparison.OrdinalIgnoreCase);
        var effectiveDisplayName = isNonDefaultMode && !string.IsNullOrWhiteSpace(activeMode!.Label)
            ? $"{target.DisplayName} ({activeMode.Label})"
            : target.DisplayName;

        return new ExecutionPayload(
            Cwd: invocation.Cwd,
            FileName: resolved.FileName,
            Arguments: args,
            TargetDisplayName: effectiveDisplayName,
            HoldOnExit: holdOnExit,
            HoldOnlyOnError: holdOnlyOnError,
            Language: string.IsNullOrWhiteSpace(language)
                ? CoreStrings.CurrentLanguage
                : AppLanguageModes.ResolveEffectiveLanguage(language));
    }
}
