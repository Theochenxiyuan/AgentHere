using AgentHere.Core.Config;

namespace AgentHere.Core.Localization;

public static class CoreStrings
{
    private static string _currentLanguage = AppLanguageModes.ResolveEffectiveLanguage(AppLanguageModes.System);

    public static string CurrentLanguage
    {
        get => _currentLanguage;
        set => _currentLanguage = AppLanguageModes.ResolveEffectiveLanguage(value);
    }

    public static bool IsChinese => AppLanguageModes.IsChinese(_currentLanguage);

    public static string WorkingDirectoryEmpty => IsChinese
        ? "工作目录不能为空。"
        : "Working directory cannot be empty.";

    public static string WorkingDirectoryInvalidChars => IsChinese
        ? "工作目录路径包含无法识别的字符。"
        : "Working directory path contains unsupported characters.";

    public static string OpenCodeDesktopUncNotSupported => IsChinese
        ? "OpenCode Desktop 暂不支持网络共享路径，请在本地磁盘目录中使用。"
        : "OpenCode Desktop does not support UNC network paths. Please use a local drive directory.";

    public static string OpenCodeDesktopLocalAbsoluteOnly => IsChinese
        ? "OpenCode Desktop 仅支持本地绝对路径目录。"
        : "OpenCode Desktop only supports local absolute directory paths.";

    public static string DesktopAppUncNotSupported(string appName) => IsChinese
        ? $"{appName} 暂不支持网络共享路径，请在本地磁盘目录中使用。"
        : $"{appName} does not support UNC network paths. Please use a local drive directory.";

    public static string DesktopAppLocalAbsoluteOnly(string appName) => IsChinese
        ? $"{appName} 仅支持本地绝对路径目录。"
        : $"{appName} only supports local absolute directory paths.";

    public static string PromptTooLong => IsChinese
        ? "指令内容过长，请精简指令或减少选中的文件。"
        : "Prompt is too long. Please shorten the prompt or reduce selected files.";

    public static string OtherProviderLabel => IsChinese
        ? "其他"
        : "Other";
}
