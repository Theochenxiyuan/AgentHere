using AgentHere.Core.Config;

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
        IReadOnlyList<PromptTemplate>? templates = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(invocation);

        if (!string.Equals(target.Transport, "terminal-cli", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException($"Unsupported target transport '{target.Transport}'.");
        }

        var shouldPassPrompt =
            invocation.Mode == LaunchMode.SendTask &&
            !string.Equals(target.PromptMode, "clipboard", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(target.PromptMode, "none", StringComparison.OrdinalIgnoreCase);

        var composedPrompt = shouldPassPrompt
            ? PromptComposer.Compose(
                invocation.Cwd,
                invocation.SelectedPaths,
                invocation.Prompt,
                templates)
            : string.Empty;

        var resolved = _shimResolver.Resolve(target.Executable);
        var args = new List<string>(resolved.PrefixArguments.Count + target.ExtraArgs.Count + 2);
        args.AddRange(resolved.PrefixArguments);
        if (target.ExtraArgs is { Count: > 0 })
        {
            args.AddRange(target.ExtraArgs);
        }

        if (!string.IsNullOrEmpty(composedPrompt))
        {
            if (string.Equals(target.PromptMode, "flag", StringComparison.OrdinalIgnoreCase))
            {
                var flag = string.IsNullOrWhiteSpace(target.PromptFlag) ? "--prompt" : target.PromptFlag.Trim();
                args.Add(flag);
                args.Add(composedPrompt);
            }
            else if (string.Equals(target.PromptMode, "positional", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(target.EndOfOptionsSeparator))
                {
                    args.Add(target.EndOfOptionsSeparator.Trim());
                }

                args.Add(composedPrompt);
            }
            else
            {
                throw new NotSupportedException($"Unsupported promptMode '{target.PromptMode}' for target '{target.Id}'.");
            }
        }

        return new ExecutionPayload(
            Cwd: invocation.Cwd,
            FileName: resolved.FileName,
            Arguments: args,
            TargetDisplayName: target.DisplayName);
    }
}
