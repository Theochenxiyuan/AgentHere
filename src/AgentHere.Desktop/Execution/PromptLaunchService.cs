using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Localization;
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

    public async Task<PromptLaunchResult> LaunchAsync(TargetProfile target, InvocationPayload payload, bool isUnboundWorkspace)
    {
        var config = _getConfig();
        if (config is null)
        {
            return PromptLaunchResult.Succeeded;
        }

        PromptLaunchResult result;
        try
        {
            result = await _router.LaunchAsync(target, WithDefaultInstructions(payload, config), config, _getEffectiveLanguage());
        }
        catch (Exception exception)
        {
            Record(target, payload, isUnboundWorkspace, PromptLaunchResult.Failed, exception.Message);
            throw;
        }

        Record(target, payload, isUnboundWorkspace, result, error: null);
        return result;
    }

    /// <summary>
    /// Runs a one-shot task with its output shown in the launcher. The prompt and context are recorded like a terminal
    /// launch, plus the final stdout when <see cref="AppSettings.PromptHistorySaveInlineOutput"/> is on; a run handed off
    /// to the terminal is left to that launch to record.
    /// </summary>
    public async Task<InlinePrintResult> RunInlineAsync(
        TargetProfile target,
        InvocationPayload payload,
        bool isUnboundWorkspace,
        IProgress<InlinePrintSnapshot>? progress,
        InlineRunControl control)
    {
        ArgumentNullException.ThrowIfNull(control);
        var config = _getConfig() ?? throw new InvalidOperationException("Configuration is not loaded.");

        InlinePrintResult result;
        try
        {
            result = await _router.RunInlineAsync(
                target,
                WithDefaultInstructions(payload, config),
                config,
                _getEffectiveLanguage(),
                progress,
                control.Token);
        }
        catch (Exception exception)
        {
            if (!control.IsHandedOffToTerminal)
            {
                Record(target, payload, isUnboundWorkspace, PromptLaunchResult.Failed, exception.Message);
            }

            throw;
        }

        if (!control.IsHandedOffToTerminal)
        {
            var stage = InlineOutputPolicy.ResolveFinalStage(result.ExitCode, result.Cancelled);
            if (stage == InlineRunStage.Failed)
            {
                Record(target, payload, isUnboundWorkspace, PromptLaunchResult.Failed, DescribeFailure(result));
            }
            else
            {
                var output = InlineOutputPolicy.ResolveHistoryOutput(stage, result.Stdout, result.StdoutTruncated, result.Elapsed);
                Record(target, payload, isUnboundWorkspace, PromptLaunchResult.Succeeded, error: null, output);
            }
        }

        return result;
    }

    internal static string DescribeFailure(InlinePrintResult result)
    {
        var exitCode = result.ExitCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?";
        var detail = InlineOutputPolicy.SummarizeStderrLine(InlineOutputPolicy.GetLastNonEmptyLine(result.Stderr));
        return string.IsNullOrWhiteSpace(detail)
            ? Loc.Format("Str_Inline_Error_ExitCode", exitCode)
            : Loc.Format("Str_Inline_Error_ExitCodeWithDetail", exitCode, detail);
    }

    private static InvocationPayload WithDefaultInstructions(InvocationPayload payload, LauncherConfigSnapshot config)
    {
        if (payload.AdditionalInstructions is not null)
        {
            return payload;
        }

        var instructions = AppSettings.NormalizeDefaultPromptInstructions(config.Settings.DefaultPromptInstructions);
        return string.IsNullOrWhiteSpace(instructions)
            ? payload
            : payload with { AdditionalInstructions = instructions };
    }

    private void Record(
        TargetProfile target,
        InvocationPayload payload,
        bool isUnboundWorkspace,
        PromptLaunchResult result,
        string? error,
        PromptHistoryOutputCapture? output = null)
    {
        var settings = _getConfig()?.Settings;
        if (settings?.IsPromptHistoryEnabled != true)
        {
            return;
        }

        var entry = PromptHistoryEntry.FromLaunch(payload, target.DisplayName, isUnboundWorkspace, result, error);
        if (output is not null && settings.PromptHistorySaveInlineOutput)
        {
            _history.Record(entry with { Output = output.Info }, settings.PromptHistoryRetention, output.Text);
            return;
        }

        _history.Record(entry, settings.PromptHistoryRetention);
    }
}
