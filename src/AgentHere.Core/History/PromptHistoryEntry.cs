using System.Text.Json.Serialization;
using AgentHere.Core.Execution;

namespace AgentHere.Core.History;

public enum PromptLaunchResult
{
    Succeeded = 0,
    Failed = 1,
}

public sealed record PromptHistoryEntry
{
    public string Id { get; init; } = string.Empty;
    public string Prompt { get; init; } = string.Empty;
    public DateTimeOffset LaunchedAt { get; init; }
    public string WorkingDirectory { get; init; } = string.Empty;
    public bool IsUnboundWorkspace { get; init; }
    public string TargetId { get; init; } = string.Empty;

    /// <summary>Display name captured at launch time, used when the Agent is later disabled or removed.</summary>
    public string? TargetDisplayName { get; init; }
    public string? CliLaunchModeId { get; init; }
    public string? ModelId { get; init; }
    public LaunchMode Mode { get; init; } = LaunchMode.SendTask;
    public IReadOnlyList<string> SelectedPaths { get; init; } = [];
    public string? SelectedText { get; init; }
    public IReadOnlyList<PastedTextSnippet> PastedTexts { get; init; } = [];
    public PromptLaunchResult LastResult { get; init; } = PromptLaunchResult.Succeeded;
    public string? LastError { get; init; }

    [JsonIgnore]
    public bool LastLaunchFailed => LastResult == PromptLaunchResult.Failed;

    [JsonIgnore]
    public string FirstLine => PromptHistoryOperations.GetFirstLine(Prompt);

    public static PromptHistoryEntry FromLaunch(
        InvocationPayload payload,
        string? targetDisplayName,
        bool isUnboundWorkspace,
        PromptLaunchResult result,
        string? error)
    {
        ArgumentNullException.ThrowIfNull(payload);

        return new PromptHistoryEntry
        {
            Prompt = payload.Prompt ?? string.Empty,
            WorkingDirectory = payload.Cwd ?? string.Empty,
            IsUnboundWorkspace = isUnboundWorkspace,
            TargetId = payload.TargetId ?? string.Empty,
            TargetDisplayName = string.IsNullOrWhiteSpace(targetDisplayName) ? null : targetDisplayName.Trim(),
            CliLaunchModeId = string.IsNullOrWhiteSpace(payload.CliLaunchModeId) ? null : payload.CliLaunchModeId,
            ModelId = string.IsNullOrWhiteSpace(payload.ModelId) ? null : payload.ModelId,
            Mode = payload.Mode,
            SelectedPaths = payload.SelectedPaths?.Where(p => !string.IsNullOrWhiteSpace(p)).ToArray() ?? [],
            SelectedText = string.IsNullOrEmpty(payload.SelectedText) ? null : payload.SelectedText,
            PastedTexts = payload.PastedTexts?.Where(s => !string.IsNullOrWhiteSpace(s.Text)).ToArray() ?? [],
            LastResult = result,
            LastError = result == PromptLaunchResult.Failed && !string.IsNullOrWhiteSpace(error) ? error.Trim() : null,
        };
    }
}
