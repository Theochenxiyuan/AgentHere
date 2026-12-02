namespace AgentHere.Core.Execution;

public sealed record InvocationPayload(
    string Cwd,
    IReadOnlyList<string> SelectedPaths,
    string Prompt,
    string TargetId);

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
