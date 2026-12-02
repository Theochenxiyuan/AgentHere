namespace AgentHere.Core.Config;

public static class DefaultConfigFactory
{
    public static IReadOnlyList<TargetProfile> CreateBuiltInPresets() =>
    [
        new TargetProfile
        {
            Id = "pi",
            DisplayName = "Pi",
            Description = "轻量终端编程代理",
            Transport = "terminal-cli",
            Executable = "pi",
            PromptMode = "positional",
            EndOfOptionsSeparator = "--",
            ExtraArgs = [],
        },
        new TargetProfile
        {
            Id = "opencode",
            DisplayName = "OpenCode",
            Description = "开源终端 AI 编程助手",
            Transport = TargetTransports.TerminalCli,
            Executable = "opencode",
            PromptMode = "flag",
            PromptFlag = "--prompt",
            ExtraArgs = [],
        },
        new TargetProfile
        {
            Id = "opencode-desktop",
            DisplayName = "OpenCode Desktop",
            Description = "OpenCode 官方桌面客户端",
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
            Description = "OpenCode 第三方桌面客户端",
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
        },
    ];

    public static IReadOnlyList<TargetProfile> CreateDefaultTargets() =>
        CreateBuiltInPresets().Take(2).ToArray();

    public static IReadOnlyList<PromptTemplate> CreateDefaultTemplates() =>
    [
        new PromptTemplate
        {
            Trigger = "/总结",
            Title = "总结要点",
            Description = "提炼选中文件或目录的核心内容与结构",
            Template = "请总结以下内容的核心要点、关键结构和结论。\n{{files}}\n{{input}}",
        },
        new PromptTemplate
        {
            Trigger = "/解释",
            Title = "解释代码/文档",
            Description = "清晰说明实现逻辑、关键流程与依赖关系",
            Template = "请解释以下内容的作用、核心逻辑和关键细节。\n{{files}}\n{{input}}",
        },
        new PromptTemplate
        {
            Trigger = "/重构",
            Title = "重构与优化",
            Description = "分析潜在问题并提出可落地的重构方案",
            Template = "请审查以下内容，指出可改进之处并给出清晰的重构方案。\n{{files}}\n{{input}}",
        },
        new PromptTemplate
        {
            Trigger = "/排查报错",
            Title = "排查错误与日志",
            Description = "定位根因、影响范围并给出修复建议",
            Template = "请结合当前工作目录（{{cwd}}）排查以下报错或日志，定位根因并给出修复方案。\n{{files}}\n{{input}}",
        },
    ];

    public static AppSettings CreateDefaultSettings() => new()
    {
        LastTargetId = null,
        ShowTrayIcon = true,
        AutoStart = false,
        HideOnDeactivate = true,
        ThemeMode = AppThemeModes.System,
        Presets = new Dictionary<string, PresetTargetConfig>(StringComparer.OrdinalIgnoreCase),
    };
}
