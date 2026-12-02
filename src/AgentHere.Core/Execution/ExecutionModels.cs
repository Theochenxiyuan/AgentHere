namespace AgentHere.Core.Execution;

public enum LaunchMode
{
    SendTask = 0,
    OpenAgent = 1,
}

public sealed record InvocationPayload(
    string Cwd,
    IReadOnlyList<string> SelectedPaths,
    string Prompt,
    string TargetId,
    LaunchMode Mode = LaunchMode.SendTask,
    string? ModelId = null);

public sealed record ExecutionPayload(
    string Cwd,
    string FileName,
    IReadOnlyList<string> Arguments,
    string TargetDisplayName);

public sealed record TerminalLaunchPlan(
    string FileName,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    bool UsesWindowsTerminal);
