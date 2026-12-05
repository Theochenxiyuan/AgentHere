using System.Globalization;
using System.IO;
using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using AgentHere.Core.History;
using AgentHere.Desktop.Localization;

namespace AgentHere.Desktop.UI;

/// <summary>Localized labels shared by the launcher quick list and the settings history page.</summary>
internal static class PromptHistoryDisplay
{
    public static string FormatRelativeTime(DateTimeOffset time)
    {
        var bucket = PromptHistoryOperations.GetRelativeTime(time, DateTimeOffset.Now);
        return bucket.Unit switch
        {
            RelativeTimeUnit.JustNow => Loc.Get("Str_History_Time_JustNow"),
            RelativeTimeUnit.Minutes => Loc.Format("Str_History_Time_Minutes", bucket.Value),
            RelativeTimeUnit.Hours => Loc.Format("Str_History_Time_Hours", bucket.Value),
            RelativeTimeUnit.Yesterday => Loc.Get("Str_History_Time_Yesterday"),
            RelativeTimeUnit.Days => Loc.Format("Str_History_Time_Days", bucket.Value),
            _ => FormatDate(time),
        };
    }

    public static string FormatDateTime(DateTimeOffset time) =>
        time.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public static string FormatDirectoryName(PromptHistoryEntry entry)
    {
        if (entry.IsUnboundWorkspace)
        {
            return Loc.Get("Str_Launcher_GlobalContext");
        }

        if (string.IsNullOrWhiteSpace(entry.WorkingDirectory))
        {
            return string.Empty;
        }

        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(entry.WorkingDirectory));
        return string.IsNullOrWhiteSpace(name) ? entry.WorkingDirectory : name;
    }

    public static string FormatDirectoryPath(PromptHistoryEntry entry) =>
        entry.IsUnboundWorkspace ? Loc.Get("Str_Launcher_GlobalContext") : entry.WorkingDirectory;

    public static string FormatTargetName(PromptHistoryEntry entry, IReadOnlyList<TargetProfile> targets)
    {
        var target = PromptHistoryReplay.FindTarget(entry.TargetId, targets);
        if (target is not null && !string.IsNullOrWhiteSpace(target.DisplayName))
        {
            return target.DisplayName;
        }

        return string.IsNullOrWhiteSpace(entry.TargetDisplayName) ? entry.TargetId : entry.TargetDisplayName;
    }

    public static string FormatLaunchModeName(PromptHistoryEntry entry, IReadOnlyList<TargetProfile> targets)
    {
        if (string.IsNullOrWhiteSpace(entry.CliLaunchModeId))
        {
            return string.Empty;
        }

        var mode = PromptHistoryReplay.FindTarget(entry.TargetId, targets)?.LaunchModes
            .FirstOrDefault(m => string.Equals(m.Id, entry.CliLaunchModeId, StringComparison.OrdinalIgnoreCase));
        return mode is null || string.IsNullOrWhiteSpace(mode.Label) ? entry.CliLaunchModeId : mode.Label;
    }

    public static string FormatModelName(PromptHistoryEntry entry) =>
        string.IsNullOrWhiteSpace(entry.ModelId)
            ? string.Empty
            : ModelSelectionHelper.FormatShortDisplayName(entry.ModelId);

    /// <summary>Uses the launcher's own button wording for the action a replayed entry will run.</summary>
    public static string FormatReplayAction(TargetProfile target, InvocationPayload payload)
    {
        var capabilities = target.GetLaunchCapabilities(payload.CliLaunchModeId);
        if (payload.Mode == LaunchMode.SendTask)
        {
            return Loc.Get(capabilities.SupportsOpenAgent ? "Str_Launcher_Btn_SendTask" : "Str_Launcher_Btn_RunTask");
        }

        if (string.IsNullOrWhiteSpace(payload.Prompt))
        {
            return Loc.Get("Str_Launcher_Btn_OpenAgent");
        }

        return Loc.Get(capabilities.SupportsPrefillOnOpen ? "Str_Launcher_Btn_OpenAndPrefill" : "Str_Launcher_Btn_CopyAndOpen");
    }

    public static string FormatMode(LaunchMode mode) =>
        mode == LaunchMode.OpenAgent
            ? Loc.Get("Str_Launcher_Btn_OpenAgent")
            : Loc.Get("Str_Launcher_Btn_SendTask");

    private static string FormatDate(DateTimeOffset time) =>
        time.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
