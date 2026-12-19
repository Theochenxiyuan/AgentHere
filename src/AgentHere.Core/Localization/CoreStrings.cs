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

    public static string InvalidShareJson => IsChinese
        ? "无法识别模板，请检查 JSON 内容是否完整。"
        : "Could not read the templates. Check that the JSON is complete.";

    public static string InvalidTemplateBundle => IsChinese
        ? "模板包格式不正确，请选择 AgentHere 模板包。"
        : "Invalid template package. Choose an AgentHere template package.";

    public static string NewerTemplateBundle => IsChinese
        ? "模板包版本较新，请更新 AgentHere 后再导入。"
        : "This template package requires a newer version of AgentHere.";

    public static string EmptyTemplateBundle => IsChinese
        ? "没有找到可导入的模板。"
        : "No templates found to import.";

    public static string InvalidSharedTrigger(int index) => IsChinese
        ? $"第 {index} 个模板缺少有效的触发词，触发词不能包含空格。"
        : $"Template {index} needs a valid trigger without spaces.";

    public static string EmptySharedBody(string trigger) => IsChinese
        ? $"模板 {trigger} 缺少正文。"
        : $"Template {trigger} has no body.";

    public static string DuplicateSharedTrigger(string trigger) => IsChinese
        ? $"导入内容中有重复的触发词 {trigger}，请修改后重试。"
        : $"The import contains duplicate triggers for {trigger}. Rename one and try again.";

    public static string InvalidSharedParameter(string trigger, string token) => IsChinese
        ? $"模板 {trigger} 的参数 {token} 无效。"
        : $"Template {trigger} contains an invalid parameter {token}.";

    public static string InvalidSharedField(int index) => IsChinese
        ? $"第 {index} 个模板的内容格式不正确。"
        : $"Template {index} contains an invalid field.";

    public static string InvalidSharedRule(string trigger) => IsChinese
        ? $"模板 {trigger} 的推荐条件无效，请检查文件类型和扩展名。"
        : $"Check the file types and extensions in the suggestion rule for {trigger}.";

    public static string OtherProviderLabel => IsChinese
        ? "其他"
        : "Other";
}
