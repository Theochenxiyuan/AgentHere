using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

public readonly record struct TemplateAttachment(string Name, bool IsFolder = false);

public static class TemplateSuggestionMatcher
{
    public static bool Matches(TemplateSuggestRule? rule, IReadOnlyList<TemplateAttachment> attachments)
    {
        if (rule is null || attachments.Count < rule.MinFiles || attachments.Count == 0)
        {
            return false;
        }

        if (rule.Kinds.Count == 0 && rule.Extensions.Count == 0)
        {
            return true;
        }

        return attachments.All(file => file.IsFolder
            ? rule.Kinds.Contains("folder")
            : rule.Extensions.Any(ext => file.Name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) ||
              rule.Kinds.Any(kind => FileKinds.ExtensionsFor(kind).Contains(Path.GetExtension(file.Name), StringComparer.OrdinalIgnoreCase)));
    }

    public static IReadOnlyList<PromptTemplate> Find(
        string prompt, IReadOnlyList<PromptTemplate> templates, IReadOnlyList<TemplateAttachment> attachments)
    {
        if (!prompt.StartsWith('/') || prompt.Any(char.IsWhiteSpace))
        {
            return [];
        }

        var query = prompt[1..];
        // Both sorts are stable, so ties retain the order in Settings.
        return templates.Select(t => (Template: t, Score: Score(t, prompt, query)))
            .Where(item => item.Score >= 0)
            .OrderByDescending(item => item.Score)
            .ThenByDescending(item => Matches(item.Template.SuggestWhen, attachments))
            .Select(item => item.Template)
            .ToArray();
    }

    private static int Score(PromptTemplate template, string prompt, string query)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (query.Length == 0) return 0;
        if (template.Trigger.Equals(prompt, comparison)) return 4;
        if (template.Trigger.StartsWith(prompt, comparison)) return 3;
        if (template.Trigger.Contains(query, comparison)) return 2;
        if (template.Title.StartsWith(query, comparison)) return 1;
        return template.Title.Contains(query, comparison) ? 0 : -1;
    }
}
