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
                ModelFlag = "--model",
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
                DisplayName = "OpenCode CLI",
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
                DisplayName = "Codex CLI",
                Description = "OpenAI Codex CLI",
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
                Id = "chatgpt-desktop",
                DisplayName = "ChatGPT (Codex)",
                Description = zh
                    ? "OpenAI ChatGPT 桌面端 Codex 工作区（打开后仅预填，不自动发送）"
                    : "OpenAI ChatGPT desktop Codex workspace (prefills prompt without auto-sending)",
                Transport = TargetTransports.DesktopDeepLink,
                Executable = "ChatGPT.exe",
                ProtocolScheme = "codex",
                PromptMode = "deeplink-prefill",
                ExtraArgs = [],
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
                Id = "claude-desktop",
                DisplayName = "Claude Desktop",
                Description = zh
                    ? "Anthropic Claude 桌面客户端 Code 标签页（打开后仅预填，不自动发送）"
                    : "Anthropic Claude desktop app Code tab (prefills prompt without auto-sending)",
                Transport = TargetTransports.DesktopDeepLink,
                Executable = "claude-desktop.exe",
                ProtocolScheme = "claude",
                PromptMode = "deeplink-prefill",
                ExtraArgs = [],
            },
            new TargetProfile
            {
                Id = "antigravity",
                DisplayName = "Antigravity CLI",
                Description = "Google Antigravity CLI",
                Transport = "terminal-cli",
                Executable = "agy",
                PromptMode = "flag",
                PromptFlag = "--prompt-interactive",
                ModelFlag = "--model",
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
            new TargetProfile
            {
                Id = "copilot",
                DisplayName = "Copilot CLI",
                Description = "GitHub Copilot CLI",
                Transport = TargetTransports.TerminalCli,
                Executable = "copilot",
                PromptMode = "flag",
                PromptFlag = "-i",
                ExtraArgs = [],
                LaunchModes =
                [
                    new CliLaunchModeOption
                    {
                        Id = "interactive",
                        Label = zh ? "交互" : "Interactive",
                        Description = zh
                            ? "交互式终端会话 (copilot -i)"
                            : "Interactive (copilot -i)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "print",
                        Label = "Print",
                        Description = zh
                            ? "单次输出模式 (copilot -p)"
                            : "One-shot output (copilot -p)",
                        PromptMode = "flag",
                        PromptFlag = "-p",
                        SupportsOpenAgent = false,
                        HoldOnExit = true,
                    },
                ],
            },
            new TargetProfile
            {
                Id = "gemini",
                DisplayName = "Gemini CLI",
                Description = "Google Gemini CLI",
                Transport = TargetTransports.TerminalCli,
                Executable = "gemini",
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
                            ? "交互式终端会话 (gemini --prompt-interactive)"
                            : "Interactive (gemini --prompt-interactive)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "print",
                        Label = "Print",
                        Description = zh
                            ? "单次输出模式 (gemini --prompt)"
                            : "One-shot output (gemini --prompt)",
                        PromptMode = "flag",
                        PromptFlag = "--prompt",
                        SupportsOpenAgent = false,
                        HoldOnExit = true,
                    },
                ],
            },
            new TargetProfile
            {
                Id = "omp",
                DisplayName = "OMP",
                Description = zh ? "Oh-My-Pi 终端编程代理" : "Oh-My-Pi terminal coding agent",
                Transport = TargetTransports.TerminalCli,
                Executable = "omp",
                PromptMode = "positional",
                EndOfOptionsSeparator = "--",
                ModelFlag = "--model",
                ExtraArgs = [],
                LaunchModes =
                [
                    new CliLaunchModeOption
                    {
                        Id = "interactive",
                        Label = zh ? "交互" : "Interactive",
                        Description = zh ? "交互式终端会话 (omp)" : "Interactive session (omp)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "print",
                        Label = "Print",
                        Description = zh ? "单次执行并输出 (omp --print)" : "One-shot output (omp --print)",
                        PrefixArgs = ["--print"],
                        SupportsOpenAgent = false,
                        HoldOnExit = true,
                    },
                ],
            },
        ];
    }

    public static IReadOnlyList<TargetProfile> CreateDefaultTargets(string? language = null) =>
        CreateBuiltInPresets(language).Take(2).ToArray();

    public static IReadOnlyList<PromptTemplate> CreateDefaultTemplates(string? language = null)
    {
        var zh = language is null
            ? CoreStrings.IsChinese
            : AppLanguageModes.IsChinese(language);

        return
        [
            new PromptTemplate
            {
                Trigger = "/summarize",
                Title = zh ? "总结内容" : "Summarize",
                Description = zh
                    ? "提炼核心要点、结构与结论"
                    : "Extract key points, structure, and conclusions",
                Template = zh
                    ? "请总结以下内容的核心要点、结构与结论。\n{{files}}\n{{input}}"
                    : "Please summarize the key points, structure, and conclusions of the following content.\n{{files}}\n{{input}}",
            },
            new PromptTemplate
            {
                Trigger = "/explain",
                Title = zh ? "解释代码/文档" : "Explain code/docs",
                Description = zh
                    ? "梳理实现逻辑、调用流程与关键细节"
                    : "Clarify implementation logic, flow, and dependencies",
                Template = zh
                    ? "请解释以下内容的用途、核心逻辑与关键细节。\n{{files}}\n{{input}}"
                    : "Please explain the purpose, core logic, and key details of the following content.\n{{files}}\n{{input}}",
            },
            new PromptTemplate
            {
                Trigger = "/refactor",
                Title = zh ? "重构与优化" : "Refactor & optimize",
                Description = zh
                    ? "发现潜在问题并给出可落地的重构方案"
                    : "Identify issues and propose an actionable refactoring plan",
                Template = zh
                    ? "请审查以下内容，指出潜在问题与可改进点，并给出清晰的重构方案。\n{{files}}\n{{input}}"
                    : "Please review the following content, point out potential improvements, and propose a clear refactoring plan.\n{{files}}\n{{input}}",
            },
            new PromptTemplate
            {
                Trigger = "/debug",
                Title = zh ? "排查报错与日志" : "Debug errors & logs",
                Description = zh
                    ? "定位根因、影响范围并给出修复建议"
                    : "Find root cause, impact, and suggested fixes",
                Template = zh
                    ? "请结合当前工作目录（{{cwd}}），排查以下报错或日志，定位根本原因并给出修复建议。\n{{files}}\n{{input}}"
                    : "Using the current working directory ({{cwd}}), please investigate the following error or logs, identify the root cause, and suggest a fix.\n{{files}}\n{{input}}",
            },
        ];
    }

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
