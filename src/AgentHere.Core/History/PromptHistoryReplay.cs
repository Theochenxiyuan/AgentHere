using AgentHere.Core.Config;
using AgentHere.Core.Execution;

namespace AgentHere.Core.History;

public enum PromptReplayBlocker
{
    None,
    TargetUnavailable,
    DirectoryMissing,
    FilesMissing,
}

public sealed record PromptReplayPlan(
    TargetProfile? Target,
    InvocationPayload? Payload,
    PromptReplayBlocker Blocker,
    IReadOnlyList<string> MissingPaths)
{
    public bool CanLaunch => Blocker == PromptReplayBlocker.None && Target is not null && Payload is not null;
}

/// <summary>Decides whether a history entry can be launched again as recorded, or has to be edited in the launcher first.</summary>
public static class PromptHistoryReplay
{
    public static PromptReplayPlan Plan(
        PromptHistoryEntry entry,
        IReadOnlyList<TargetProfile> availableTargets,
        Func<string, bool> directoryExists,
        Func<string, bool> pathExists)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(availableTargets);
        ArgumentNullException.ThrowIfNull(directoryExists);
        ArgumentNullException.ThrowIfNull(pathExists);

        var target = FindTarget(entry.TargetId, availableTargets);
        if (target is null)
        {
            return new PromptReplayPlan(null, null, PromptReplayBlocker.TargetUnavailable, []);
        }

        if (string.IsNullOrWhiteSpace(entry.WorkingDirectory) || !directoryExists(entry.WorkingDirectory))
        {
            return new PromptReplayPlan(target, null, PromptReplayBlocker.DirectoryMissing, []);
        }

        var missing = entry.SelectedPaths.Where(p => !pathExists(p)).ToArray();
        if (missing.Length > 0)
        {
            return new PromptReplayPlan(target, null, PromptReplayBlocker.FilesMissing, missing);
        }

        var launchModeId = target.ResolveLaunchMode(entry.CliLaunchModeId)?.Id;
        var capabilities = target.GetLaunchCapabilities(launchModeId);
        var modelId = ResolveModelId(target, entry.ModelId, capabilities);

        var mode = entry.Mode;
        if (!capabilities.SupportsAutoSend)
        {
            mode = LaunchMode.OpenAgent;
        }
        else if (mode == LaunchMode.OpenAgent && !capabilities.SupportsOpenAgent)
        {
            mode = LaunchMode.SendTask;
        }

        var payload = new InvocationPayload(
            Cwd: entry.WorkingDirectory,
            SelectedPaths: entry.SelectedPaths,
            Prompt: entry.Prompt,
            TargetId: target.Id,
            Mode: mode,
            ModelId: modelId,
            CliLaunchModeId: launchModeId,
            SelectedText: entry.SelectedText,
            PastedTexts: entry.PastedTexts);
        return new PromptReplayPlan(target, payload, PromptReplayBlocker.None, []);
    }

    public static TargetProfile? FindTarget(string? targetId, IReadOnlyList<TargetProfile> availableTargets) =>
        string.IsNullOrWhiteSpace(targetId)
            ? null
            : availableTargets.FirstOrDefault(t => string.Equals(t.Id, targetId, StringComparison.OrdinalIgnoreCase));

    public static string? ResolveModelId(TargetProfile target, string? modelId, TargetLaunchCapabilities capabilities)
    {
        if (string.IsNullOrWhiteSpace(modelId) || !capabilities.SupportsModelSelection)
        {
            return null;
        }

        return target.Models.FirstOrDefault(m => string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase))?.Id;
    }
}
