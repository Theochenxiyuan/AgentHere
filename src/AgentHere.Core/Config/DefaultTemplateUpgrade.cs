namespace AgentHere.Core.Config;

public sealed record DefaultTemplateUpgradeResult(
    IReadOnlyList<PromptTemplate> Templates,
    bool Upgraded);

/// <summary>
/// Upgrades unmodified built-in templates in existing <c>templates.json</c> files to the latest
/// built-in definitions while leaving any user-edited or custom templates untouched.
/// </summary>
public static class DefaultTemplateUpgrade
{
    private sealed record HistoricalTemplate(string Trigger, string Language, string Body);

    // Append older built-in bodies here whenever built-in templates evolve so existing users
    // who never customized a built-in template receive the updated definition automatically.
    private static readonly IReadOnlyList<HistoricalTemplate> HistoricalBodies =
    [
        // v1.0 - v1.4.1 (zh-CN)
        new(
            "/resize",
            AppLanguageModes.ZhCn,
            "把下面这些图片按我给的尺寸导出副本。保留原图，结果放到一个新文件夹。没给尺寸就先问我。\n{{input}}\n{{files}}"),
        new(
            "/convert",
            AppLanguageModes.ZhCn,
            "把下面这些文件转换成我要的格式。保留原文件，结果放在原文件旁边。没说目标格式就先问我。\n{{input}}\n{{files}}"),
        new(
            "/rename",
            AppLanguageModes.ZhCn,
            "按我给的规则重命名下面这些文件。改名前先列出新旧文件名。没给规则就先问我。\n{{input}}\n{{files}}"),
        new(
            "/compress",
            AppLanguageModes.ZhCn,
            "压缩下面这些文件的体积，画质尽量接近原文件。保留原文件，压缩结果另存一份。\n{{input}}\n{{files}}"),

        // v1.0 - v1.4.1 (en-US)
        new(
            "/resize",
            AppLanguageModes.EnUs,
            "Export resized copies of the images below at the sizes I give. Keep the originals and save the results in a new folder. If I didn't give a size, ask me first.\n{{input}}\n{{files}}"),
        new(
            "/convert",
            AppLanguageModes.EnUs,
            "Convert the files below to the format I ask for. Keep the originals and save the results next to them. If I didn't name a format, ask me first.\n{{input}}\n{{files}}"),
        new(
            "/rename",
            AppLanguageModes.EnUs,
            "Rename the files below using the pattern I give. List the old and new names before renaming. If I didn't give a pattern, ask me first.\n{{input}}\n{{files}}"),
        new(
            "/compress",
            AppLanguageModes.EnUs,
            "Make the files below smaller while keeping quality close to the original. Keep the originals and save the compressed copies separately.\n{{input}}\n{{files}}"),

        // Pre-release parameterized draft bodies (upgraded to required-parameter wording)
        new(
            "/resize",
            AppLanguageModes.ZhCn,
            "把下面这些图片按目标尺寸导出副本。保留原图，结果放到一个新文件夹。如果目标尺寸和补充说明都没给出尺寸，就先问我。\n目标尺寸：{{尺寸}}\n{{input}}\n{{files}}"),
        new(
            "/convert",
            AppLanguageModes.ZhCn,
            "把下面这些文件转换成目标格式。保留原文件，结果放在原文件旁边。如果目标格式和补充说明都没说明格式，就先问我。\n目标格式：{{目标格式}}\n{{input}}\n{{files}}"),
        new(
            "/rename",
            AppLanguageModes.ZhCn,
            "按命名规则重命名下面这些文件。改名前先列出新旧文件名。如果命名规则和补充说明都没给出规则，就先问我。\n命名规则：{{规则}}\n{{input}}\n{{files}}"),
        new(
            "/resize",
            AppLanguageModes.EnUs,
            "Export resized copies of the images below. Keep the originals and save the results in a new folder. If neither the target size nor the extra instructions specify a size, ask me first.\nTarget size: {{size}}\n{{input}}\n{{files}}"),
        new(
            "/convert",
            AppLanguageModes.EnUs,
            "Convert the files below to the target format. Keep the originals and save the results next to them. If neither the target format nor the extra instructions specify a format, ask me first.\nTarget format: {{format}}\n{{input}}\n{{files}}"),
        new(
            "/rename",
            AppLanguageModes.EnUs,
            "Rename the files below using the naming pattern. List the old and new names before renaming. If neither the pattern nor the extra instructions specify a pattern, ask me first.\nPattern: {{pattern}}\n{{input}}\n{{files}}"),
    ];

    public static DefaultTemplateUpgradeResult Upgrade(IReadOnlyList<PromptTemplate> templates)
    {
        ArgumentNullException.ThrowIfNull(templates);

        if (templates.Count == 0)
        {
            return new DefaultTemplateUpgradeResult(templates, Upgraded: false);
        }

        Dictionary<string, PromptTemplate>? zhDefaults = null;
        Dictionary<string, PromptTemplate>? enDefaults = null;
        var upgraded = false;
        var result = new List<PromptTemplate>(templates.Count);

        foreach (var template in templates)
        {
            var normalizedBody = NormalizeBody(template.Template);
            var matchedHistory = FindHistoricalMatch(template.Trigger, normalizedBody);
            if (matchedHistory is null)
            {
                if (!template.HasSuggestionSetting)
                {
                    zhDefaults ??= BuildLookup(DefaultConfigFactory.CreateDefaultTemplates(AppLanguageModes.ZhCn));
                    enDefaults ??= BuildLookup(DefaultConfigFactory.CreateDefaultTemplates(AppLanguageModes.EnUs));
                    var original = new[] { zhDefaults.GetValueOrDefault(template.Trigger), enDefaults.GetValueOrDefault(template.Trigger) }
                        .FirstOrDefault(t => t?.SuggestWhen is not null && t.Title == template.Title &&
                            t.Description == template.Description && NormalizeBody(t.Template) == normalizedBody);
                    if (original is not null)
                    {
                        result.Add(template with { SuggestWhen = original.SuggestWhen });
                        upgraded = true;
                        continue;
                    }
                }

                result.Add(template);
                continue;
            }

            var currentDefaults = matchedHistory.Language == AppLanguageModes.ZhCn
                ? (zhDefaults ??= BuildLookup(DefaultConfigFactory.CreateDefaultTemplates(AppLanguageModes.ZhCn)))
                : (enDefaults ??= BuildLookup(DefaultConfigFactory.CreateDefaultTemplates(AppLanguageModes.EnUs)));

            if (currentDefaults.TryGetValue(matchedHistory.Trigger, out var latest) &&
                !string.Equals(normalizedBody, NormalizeBody(latest.Template), StringComparison.Ordinal))
            {
                result.Add(template with
                {
                    Template = latest.Template,
                    SuggestWhen = template.HasSuggestionSetting ? template.SuggestWhen : latest.SuggestWhen,
                });
                upgraded = true;
            }
            else
            {
                result.Add(template);
            }
        }

        return new DefaultTemplateUpgradeResult(upgraded ? result : templates, upgraded);
    }

    private static HistoricalTemplate? FindHistoricalMatch(string trigger, string normalizedBody)
    {
        foreach (var entry in HistoricalBodies)
        {
            if (string.Equals(entry.Trigger, trigger, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(entry.Body, normalizedBody, StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }

    private static Dictionary<string, PromptTemplate> BuildLookup(IReadOnlyList<PromptTemplate> defaults)
    {
        var map = new Dictionary<string, PromptTemplate>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in defaults)
        {
            map[item.Trigger] = item;
        }

        return map;
    }

    private static string NormalizeBody(string? body) =>
        (body ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
}
