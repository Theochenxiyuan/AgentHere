using System.Text.Json.Serialization;

namespace AgentHere.Core.Activation;

public static class ExplorerActivationProtocol
{
    public const int Version = 1;
    public const int MaximumSelectedPathCount = 64;
    public const int MaximumPayloadBytes = 256 * 1024;
}

public sealed record ScreenPoint(int X, int Y);

public sealed record ExplorerActivationRequest(
    int ProtocolVersion,
    Guid RequestId,
    string WorkingDirectory,
    IReadOnlyList<string> SelectedPaths,
    ScreenPoint? CursorPosition,
    long ExplorerWindowHandle,
    string InvocationKind,
    DateTimeOffset Timestamp,
    int? TotalSelectedCount = null,
    LaunchPrefill? Prefill = null)
{
    public const string OpenSettings = "OpenSettings";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? SettingsTabIndex { get; init; }

    public static ExplorerActivationRequest ForSettings(int section) => new(
        ProtocolVersion: ExplorerActivationProtocol.Version,
        RequestId: Guid.NewGuid(),
        WorkingDirectory: AppContext.BaseDirectory,
        SelectedPaths: [],
        CursorPosition: null,
        ExplorerWindowHandle: 0,
        InvocationKind: OpenSettings,
        Timestamp: DateTimeOffset.UtcNow)
    {
        SettingsTabIndex = SettingsSections.Clamp(section),
    };
}

public static class QuickLaunchInvocationKinds
{
    public const string QuickLaunch = "QuickLaunch";

    /// <summary>No folder was captured; the working directory in the request is only a placeholder.</summary>
    public const string Fallback = "QuickLaunchFallback";

    public static bool IsQuickLaunch(string? invocationKind) =>
        string.Equals(invocationKind, QuickLaunch, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(invocationKind, Fallback, StringComparison.OrdinalIgnoreCase);
}
