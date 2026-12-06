using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public sealed record OpenClipboardPlan(
    InvocationPayload EffectivePayload,
    string? ClipboardText)
{
    public bool ShouldCopyToClipboard => !string.IsNullOrWhiteSpace(ClipboardText);
}

public static class OpenClipboardPolicy
{
    public static OpenClipboardPlan Prepare(
        TargetProfile target,
        InvocationPayload payload,
        IReadOnlyList<PromptTemplate>? templates = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(payload);

        var capabilities = target.GetLaunchCapabilities(payload.CliLaunchModeId);
        var effectivePayload = capabilities.SupportsAutoSend
            ? payload
            : payload with { Mode = LaunchMode.OpenAgent };

        if (effectivePayload.Mode != LaunchMode.OpenAgent || capabilities.SupportsPrefillOnOpen)
        {
            return new OpenClipboardPlan(effectivePayload, null);
        }

        var composedPrompt = PromptComposer.Compose(
            effectivePayload.Cwd,
            effectivePayload.SelectedPaths,
            effectivePayload.Prompt,
            templates,
            effectivePayload.SelectedText,
            effectivePayload.PastedTexts,
            effectivePayload.AdditionalInstructions);

        return new OpenClipboardPlan(
            effectivePayload,
            string.IsNullOrWhiteSpace(composedPrompt) ? null : composedPrompt);
    }
}
