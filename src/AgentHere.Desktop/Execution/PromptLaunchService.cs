using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Shell;

namespace AgentHere.Desktop.Execution;

/// <summary>Routes a prompt launch and records its outcome in the prompt history when history is enabled.</summary>
internal sealed class PromptLaunchService
{
    private readonly LaunchRouter _router;
    private readonly Func<LauncherConfigSnapshot?> _getConfig;
    private readonly Func<string?> _getEffectiveLanguage;
    private readonly PromptHistoryStore _history;

    public PromptLaunchService(
        LaunchRouter router,
        Func<LauncherConfigSnapshot?> getConfig,
        Func<string?> getEffectiveLanguage,
        PromptHistoryStore history)
    {
        _router = router;
        _getConfig = getConfig;
        _getEffectiveLanguage = getEffectiveLanguage;
        _history = history;
    }

    public async Task LaunchAsync(TargetProfile target, InvocationPayload payload, bool isUnboundWorkspace)
    {
        var config = _getConfig();
        if (config is null)
        {
            return;
        }

        try
        {
            await _router.LaunchAsync(target, payload, config, _getEffectiveLanguage());
        }
        catch (Exception exception)
        {
            Record(target, payload, isUnboundWorkspace, PromptLaunchResult.Failed, exception.Message);
            throw;
        }

        Record(target, payload, isUnboundWorkspace, PromptLaunchResult.Succeeded, error: null);
    }

    private void Record(
        TargetProfile target,
        InvocationPayload payload,
        bool isUnboundWorkspace,
        PromptLaunchResult result,
        string? error)
    {
        var settings = _getConfig()?.Settings;
        if (settings?.IsPromptHistoryEnabled != true)
        {
            return;
        }

        _history.Record(PromptHistoryEntry.FromLaunch(payload, target.DisplayName, isUnboundWorkspace, result, error), settings.PromptHistoryRetention);
    }
}
