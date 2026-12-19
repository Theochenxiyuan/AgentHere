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
                ModelFlag = "--model",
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
                        PrefixArgs = ["exec", "--skip-git-repo-check"],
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
                ModelFlag = "--model",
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
            new TargetProfile
            {
                Id = "devin",
                DisplayName = "Devin CLI",
                Description = zh ? "Cognition Devin 终端编程代理" : "Cognition Devin terminal coding agent",
                Transport = TargetTransports.TerminalCli,
                Executable = "devin",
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
                        Description = zh ? "交互式终端会话 (devin)" : "Interactive session (devin)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "print",
                        Label = "Print",
                        Description = zh ? "单次输出模式 (devin --print)" : "One-shot output (devin --print)",
                        // Print mode cannot show the workspace trust prompt and refuses to run in any folder not trusted yet.
                        PrefixArgs = ["--print", "--respect-workspace-trust", "false"],
                        SupportsOpenAgent = false,
                        HoldOnExit = true,
                    },
                ],
            },
            new TargetProfile
            {
                Id = "droid",
                DisplayName = "Factory Droid",
                Description = zh ? "Factory 终端编程代理" : "Factory terminal coding agent",
                Transport = TargetTransports.TerminalCli,
                Executable = "droid",
                PromptMode = "positional",
                EndOfOptionsSeparator = "--",
                ExtraArgs = [],
                LaunchModes =
                [
                    new CliLaunchModeOption
                    {
                        Id = "interactive",
                        Label = zh ? "交互" : "Interactive",
                        Description = zh ? "交互式终端会话 (droid)" : "Interactive session (droid)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "exec",
                        Label = "Exec",
                        Description = zh
                            ? "单次非交互执行，默认只读 (droid exec)"
                            : "One-shot run, read-only by default (droid exec)",
                        PrefixArgs = ["exec"],
                        SupportsOpenAgent = false,
                        HoldOnExit = true,
                        ModelFlag = "--model",
                    },
                ],
            },
            new TargetProfile
            {
                Id = "grok",
                DisplayName = "Grok Build",
                Description = zh ? "Grok Build 终端编程代理（原 Cursor CLI）" : "Grok Build terminal coding agent (formerly Cursor CLI)",
                Transport = TargetTransports.TerminalCli,
                Executable = "grok",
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
                        Description = zh ? "交互式终端会话 (grok)" : "Interactive session (grok)",
                        SupportsOpenAgent = true,
                        HoldOnExit = false,
                    },
                    new CliLaunchModeOption
                    {
                        Id = "print",
                        Label = "Print",
                        Description = zh
                            ? "单次输出模式，自动批准工具调用 (grok -p)"
                            : "One-shot output, auto-approves tool calls (grok -p)",
                        // A headless run cannot ask for approval: without --always-approve it skips every write and still exits 0.
                        // -p takes an optional value, so the prompt goes after "--" to survive a leading '-'.
                        PrefixArgs = ["-p", "--no-auto-update", "--always-approve"],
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
                Trigger = "/resize",
                SuggestWhen = new TemplateSuggestRule { Kinds = ["image"] },
                Title = zh ? "批量缩放" : "Resize images",
                Description = zh
                    ? "按需要的尺寸导出多个版本"
                    : "Export copies at the sizes you need",
                Template = zh
                    ? "把下面这些图片按目标尺寸导出副本。保留原图，结果放到一个新文件夹。\n目标尺寸：{{尺寸}}\n{{input}}\n{{files}}"
                    : "Export resized copies of the images below. Keep the originals and save the results in a new folder.\nTarget size: {{size}}\n{{input}}\n{{files}}",
            },
            new PromptTemplate
            {
                Trigger = "/convert",
                SuggestWhen = new TemplateSuggestRule { Kinds = ["image", "video", "audio"] },
                Title = zh ? "格式转换" : "Convert formats",
                Description = zh
                    ? "转换图片、音频或视频格式"
                    : "Convert images, audio, or video files",
                Template = zh
                    ? "把下面这些文件转换成目标格式。保留原文件，结果放在原文件旁边。\n目标格式：{{目标格式}}\n{{input}}\n{{files}}"
                    : "Convert the files below to the target format. Keep the originals and save the results next to them.\nTarget format: {{format}}\n{{input}}\n{{files}}",
            },
            new PromptTemplate
            {
                Trigger = "/rename",
                SuggestWhen = new TemplateSuggestRule { MinFiles = 2 },
                Title = zh ? "批量重命名" : "Batch rename",
                Description = zh
                    ? "按规则统一命名文件"
                    : "Rename files by a pattern",
                Template = zh
                    ? "按命名规则重命名下面这些文件。改名前先列出新旧文件名。\n命名规则：{{规则}}\n{{input}}\n{{files}}"
                    : "Rename the files below using the naming pattern. List the old and new names before renaming.\nPattern: {{pattern}}\n{{input}}\n{{files}}",
            },
            new PromptTemplate
            {
                Trigger = "/compress",
                SuggestWhen = new TemplateSuggestRule { Kinds = ["image", "video"] },
                Title = zh ? "压缩体积" : "Shrink files",
                Description = zh
                    ? "压缩图片或视频，尽量保持画质"
                    : "Compress images or videos with little quality loss",
                Template = zh
                    ? "压缩下面这些文件的体积，画质档位：{{画质:接近原图|均衡|最小体积}}。保留原文件，压缩结果另存一份。\n{{input}}\n{{files}}"
                    : "Make the files below smaller with quality preset: {{quality:Near original|Balanced|Smallest}}. Keep the originals and save the compressed copies separately.\n{{input}}\n{{files}}",
            },
            new PromptTemplate
            {
                Trigger = "/script",
                Title = zh ? "写个脚本" : "Write a script",
                Description = zh
                    ? "写一个能反复使用的脚本来完成任务"
                    : "Write a reusable script for a repeated task",
                Template = zh
                    ? "帮我写一个脚本来完成下面这件事，保存在当前文件夹，方便以后重复使用。优先用 PowerShell 或 Python。写好后说明怎么运行；如果脚本会修改或删除文件，先拿少量文件试一遍。没说清要做什么就先问我。\n{{input}}\n{{files}}"
                    : "Write a reusable script that does the task below and save it in the current folder. Prefer PowerShell or Python. Explain how to run it, and if it changes or deletes files, try it on a few files first. If the task isn't clear, ask me first.\n{{input}}\n{{files}}",
            },
            new PromptTemplate
            {
                Trigger = "/explain",
                SuggestWhen = new TemplateSuggestRule { Kinds = ["code"] },
                Title = zh ? "解释文件" : "Explain files",
                Description = zh
                    ? "说明脚本或配置文件的用途和风险"
                    : "Find out what a script or config file does",
                Template = zh
                    ? "看看下面这些文件是做什么的，用通俗的话说明它们的用途，以及运行或修改它们会带来什么影响和风险。不要改动任何文件。\n{{input}}\n{{files}}"
                    : "Look at the files below and explain in plain words what they do, and what running or changing them would affect, including any risks. Don't change any files.\n{{input}}\n{{files}}",
            },
        ];
    }

    public static AppSettings CreateDefaultSettings() => new()
    {
        LastTargetId = null,
        LastQuickLaunchTargetId = null,
        ExplorerDefaultTargetId = null,
        QuickLaunchDefaultTargetId = null,
        GlobalHotkeyEnabled = false,
        GlobalHotkeyGesture = AppSettings.DefaultGlobalHotkeyGesture,
        QuickLaunchDefaultDirectory = null,
        CaptureSelectionOnHotkey = true,
        AllowClipboardFallbackOnHotkey = false,
        CaptureFileSelectionOnHotkey = true,
        ShowTrayIcon = true,
        AutoStart = false,
        SendToShortcut = false,
        AutoCheckUpdates = true,
        HideOnDeactivate = true,
        PastedImageLocation = PastedImageLocations.Workspace,
        CollapseLongPastedText = true,
        ClipboardImageHintEnabled = true,
        ClipboardImageAutoAttachSeconds = ClipboardImageAutoAttachWindows.Never,
        ClipboardImageHintWhileOpen = false,
        InlinePrintOutputEnabled = true,
        DefaultPromptInstructions = null,
        PromptHistoryRetention = PromptHistoryRetentionModes.Default,
        PromptHistorySaveInlineOutput = false,
        ThemeMode = AppThemeModes.System,
        Language = AppLanguageModes.System,
        ContextMenuPlacementMode = LauncherPlacementModes.DefaultContextMenu,
        QuickLaunchPlacementMode = LauncherPlacementModes.DefaultQuickLaunch,
        LauncherWidth = LauncherWidthModes.Standard,
        UiScale = UiScaleLevels.Default,
        LauncherBackgroundOpacity = LauncherBackgroundOpacityLevels.Default,
        TerminalHostMode = TerminalHostModes.Classic,
        ClassicTerminalType = ClassicTerminalTypes.WindowsTerminal,
        AgentTerminalEnvironment = AgentTerminalEnvironments.Herdr,
        TerminalPathOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
        HerdrOpenBehavior = HerdrOpenBehaviors.ReuseSpaceTab,
        TerminalWindowBehavior = TerminalWindowBehaviors.NewTab,
        NonInteractiveExitBehavior = NonInteractiveExitBehaviors.AlwaysHold,
        Presets = new Dictionary<string, PresetTargetConfig>(StringComparer.OrdinalIgnoreCase),
    };
}
