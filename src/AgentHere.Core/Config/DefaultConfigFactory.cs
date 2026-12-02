using AgentHere.Core.Localization;

namespace AgentHere.Core.Config;

public static class DefaultConfigFactory
{
    public static IReadOnlyList<TargetProfile> CreateBuiltInPresets(string? language = null)
    {
        var zh = language is null
            ? CoreStrings.IsChinese
            : AppLanguageModes.IsChinese(language);

        return
        [
            new TargetProfile
            {
                Id = "pi",
                DisplayName = "Pi",
                Description = zh ? "轻量终端编程代理" : "Lightweight terminal coding agent",
                Transport = "terminal-cli",
                Executable = "pi",
                PromptMode = "positional",
                EndOfOptionsSeparator = "--",
                ExtraArgs = [],
                LaunchModes =
                [
                    new CliLaunchModeOption
                    {
                        Id = "interactive",
                        Label = zh ? "交互" : "Interactive",
                        Description = zh ? "交互式终端会话 (pi)" : "Interactive session (pi)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "print",
                        Label = "Print",
                        Description = zh ? "单次执行并输出 (pi --print)" : "One-shot output (pi --print)",
                        PrefixArgs = ["--print"],
                        SupportsOpenAgent = false,
                        HoldOnExit = true,
                    },
                ],
            },
            new TargetProfile
            {
                Id = "opencode",
                DisplayName = "OpenCode",
                Description = zh ? "开源终端 AI 编程助手" : "Open-source terminal AI coding assistant",
                Transport = TargetTransports.TerminalCli,
                Executable = "opencode",
                PromptMode = "flag",
                PromptFlag = "--prompt",
                ExtraArgs = [],
                LaunchModes =
                [
                    new CliLaunchModeOption
                    {
                        Id = "tui",
                        Label = "TUI",
                        Description = zh ? "完整交互界面 (opencode)" : "Full interactive UI (opencode)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "mini",
                        Label = "Mini",
                        Description = zh
                            ? "轻量交互界面 (opencode mini)"
                            : "Lightweight UI (opencode mini)",
                        PrefixArgs = ["mini"],
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                        ModelFlag = "--model",
                    },
                    new CliLaunchModeOption
                    {
                        Id = "run",
                        Label = "Run",
                        Description = zh
                            ? "单次执行并输出 (opencode run)"
                            : "One-shot run (opencode run)",
                        PrefixArgs = ["run"],
                        PromptMode = "positional",
                        EndOfOptionsSeparator = "--",
                        SupportsOpenAgent = false,
                        HoldOnExit = true,
                        ModelFlag = "--model",
                    },
                ],
            },
            new TargetProfile
            {
                Id = "opencode-desktop",
                DisplayName = "OpenCode Desktop",
                Description = zh ? "OpenCode 官方桌面客户端" : "Official OpenCode desktop app",
                Transport = TargetTransports.OpenCodeDesktop,
                Executable = "OpenCode.exe",
                ProtocolScheme = "opencode",
                PromptMode = "api-session",
                ExtraArgs = [],
            },
            new TargetProfile
            {
                Id = "openchamber",
                DisplayName = "OpenChamber",
                Description = zh ? "OpenCode 第三方桌面客户端" : "Third-party OpenCode desktop app",
                Transport = TargetTransports.OpenChamberDesktop,
                Executable = "OpenChamber.exe",
                ProtocolScheme = "openchamber",
                PromptMode = "api-session",
                ExtraArgs = [],
            },
            new TargetProfile
            {
                Id = "codex",
                DisplayName = "Codex",
                Description = "OpenAI Codex",
                Transport = "terminal-cli",
                Executable = "codex",
                PromptMode = "positional",
                EndOfOptionsSeparator = "--",
                ExtraArgs = [],
                LaunchModes =
                [
                    new CliLaunchModeOption
                    {
                        Id = "interactive",
                        Label = zh ? "交互" : "Interactive",
                        Description = zh ? "交互式终端会话 (codex)" : "Interactive session (codex)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "exec",
                        Label = "Exec",
                        Description = zh ? "单次非交互执行 (codex exec)" : "One-shot run (codex exec)",
                        PrefixArgs = ["exec"],
                        SupportsOpenAgent = false,
                        HoldOnExit = true,
                    },
                ],
            },
            new TargetProfile
            {
                Id = "claude",
                DisplayName = "Claude Code",
                Description = "Anthropic Claude Code",
                Transport = "terminal-cli",
                Executable = "claude",
                PromptMode = "positional",
                EndOfOptionsSeparator = "--",
                ExtraArgs = [],
                LaunchModes =
                [
                    new CliLaunchModeOption
                    {
                        Id = "interactive",
                        Label = zh ? "交互" : "Interactive",
                        Description = zh ? "交互式终端会话 (claude)" : "Interactive session (claude)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "print",
                        Label = "Print",
                        Description = zh ? "单次输出模式 (claude -p)" : "One-shot output (claude -p)",
                        PrefixArgs = ["-p"],
                        SupportsOpenAgent = false,
                        HoldOnExit = true,
                    },
                ],
            },
            new TargetProfile
            {
                Id = "antigravity",
                DisplayName = "Antigravity",
                Description = "Google Antigravity",
                Transport = "terminal-cli",
                Executable = "agy",
                PromptMode = "flag",
                PromptFlag = "--prompt-interactive",
                ExtraArgs = [],
                LaunchModes =
                [
                    new CliLaunchModeOption
                    {
                        Id = "interactive",
                        Label = zh ? "交互" : "Interactive",
                        Description = zh
                            ? "交互式终端会话 (agy --prompt-interactive)"
                            : "Interactive (agy --prompt-interactive)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "print",
                        Label = "Print",
                        Description = zh ? "单次输出模式 (agy --print)" : "One-shot output (agy --print)",
                        PromptMode = "flag",
                        PromptFlag = "--print",
                        SupportsOpenAgent = false,
                        HoldOnExit = true,
                    },
                ],
            },
        ];
    }

    public static IReadOnlyList<TargetProfile> CreateDefaultTargets(string? language = null) =>
        CreateBuiltInPresets(language).Take(2).ToArray();

    public static IReadOnlyList<PromptTemplate> CreateDefaultTemplates() =>
    [
        new PromptTemplate
        {
            Trigger = "/summarize",
            Title = "Summarize",
            Description = "Extract key points, structure, and conclusions",
            Template = "Please summarize the key points, structure, and conclusions of the following content.\n{{files}}\n{{input}}",
        },
        new PromptTemplate
        {
            Trigger = "/explain",
            Title = "Explain code/docs",
            Description = "Clarify implementation logic, flow, and dependencies",
            Template = "Please explain the purpose, core logic, and key details of the following content.\n{{files}}\n{{input}}",
        },
        new PromptTemplate
        {
            Trigger = "/refactor",
            Title = "Refactor & optimize",
            Description = "Identify issues and propose an actionable refactoring plan",
            Template = "Please review the following content, point out potential improvements, and propose a clear refactoring plan.\n{{files}}\n{{input}}",
        },
        new PromptTemplate
        {
            Trigger = "/debug",
            Title = "Debug errors & logs",
            Description = "Find root cause, impact, and suggested fixes",
            Template = "Using the current working directory ({{cwd}}), please investigate the following error or logs, identify the root cause, and suggest a fix.\n{{files}}\n{{input}}",
        },
    ];

    public static AppSettings CreateDefaultSettings() => new()
    {
        LastTargetId = null,
        ShowTrayIcon = true,
        AutoStart = false,
        HideOnDeactivate = true,
        ThemeMode = AppThemeModes.System,
        Language = AppLanguageModes.System,
        NonInteractiveExitBehavior = NonInteractiveExitBehaviors.AlwaysHold,
        Presets = new Dictionary<string, PresetTargetConfig>(StringComparer.OrdinalIgnoreCase),
    };
}
