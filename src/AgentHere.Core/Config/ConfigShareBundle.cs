using System.Text.Json;
using AgentHere.Core.Execution;
using AgentHere.Core.Localization;

namespace AgentHere.Core.Config;

public sealed record ConfigShareBundle(
    IReadOnlyList<PromptTemplate> Templates, string? Name = null, string? Description = null)
{
    public const int CurrentVersion = 1;
    private static readonly JsonSerializerOptions Options = new(LauncherConfigStore.JsonOptions)
    {
        AllowDuplicateProperties = false,
    };

    public string ToJson() => JsonSerializer.Serialize(new
    {
        schemaVersion = CurrentVersion,
        kind = "bundle",
        name = string.IsNullOrWhiteSpace(Name) ? null : Name.Trim(),
        description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
        templates = Templates.Select(t => new { t.Trigger, t.Title, t.Description, t.Template, t.SuggestWhen }),
    }, Options);

    public void Save(string path) => LauncherConfigStore.WriteJsonTextAtomic(path, ToJson());

    public static ConfigShareBundle Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new FormatException(CoreStrings.EmptyTemplateBundle);
        }

        try
        {
            var json = ExtractJson(text.Trim().TrimStart('\uFEFF').TrimStart());
            var root = JsonSerializer.Deserialize<JsonElement>(json, Options);
            if (root.ValueKind == JsonValueKind.Array)
            {
                return new ConfigShareBundle(ReadTemplates(root.EnumerateArray()));
            }

            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException(CoreStrings.InvalidTemplateBundle);
            }

            if (!root.EnumerateObject().Any(p => p.Name.ToLowerInvariant() is "templates" or "schemaversion" or "kind"))
            {
                return new ConfigShareBundle(ReadTemplates([root]));
            }

            var bundle = root.Deserialize<Envelope>(Options)!;
            if (bundle.SchemaVersion > CurrentVersion)
            {
                throw new FormatException(CoreStrings.NewerTemplateBundle);
            }

            if (bundle.SchemaVersion != CurrentVersion || bundle.Kind != "bundle" ||
                bundle.Templates.ValueKind != JsonValueKind.Array)
            {
                throw new FormatException(CoreStrings.InvalidTemplateBundle);
            }

            return new ConfigShareBundle(ReadTemplates(bundle.Templates.EnumerateArray()), bundle.Name, bundle.Description);
        }
        catch (JsonException ex)
        {
            throw new FormatException(CoreStrings.InvalidShareJson, ex);
        }
    }

    private static IReadOnlyList<PromptTemplate> ReadTemplates(IEnumerable<JsonElement> elements)
    {
        var templates = new List<PromptTemplate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in elements)
        {
            var index = templates.Count + 1;
            SharedTemplate? item;
            try
            {
                item = element.Deserialize<SharedTemplate>(Options);
            }
            catch (JsonException ex)
            {
                throw new FormatException(CoreStrings.InvalidSharedField(index), ex);
            }

            var trigger = NormalizeTrigger(item?.Trigger);
            if (item is null || !IsValidTrigger(trigger))
            {
                throw new FormatException(CoreStrings.InvalidSharedTrigger(index));
            }

            if (!seen.Add(trigger))
            {
                throw new FormatException(CoreStrings.DuplicateSharedTrigger(trigger));
            }

            if (string.IsNullOrWhiteSpace(item.Template))
            {
                throw new FormatException(CoreStrings.EmptySharedBody(trigger));
            }

            var body = item.Template.ReplaceLineEndings("\n").Trim();
            var parsed = TemplateParameterParser.Parse(body);
            if (parsed.HasErrors)
            {
                throw new FormatException(CoreStrings.InvalidSharedParameter(trigger, parsed.Errors[0].Token));
            }

            if (item.SuggestWhen is { } rule &&
                (rule.Extensions is null || rule.Kinds is null || rule.Kinds.Any(string.IsNullOrWhiteSpace) ||
                 rule.Extensions.Any(e => !TemplateSuggestRule.TryNormalizeExtension(e, out _))))
            {
                throw new FormatException(CoreStrings.InvalidSharedRule(trigger));
            }

            templates.Add(new PromptTemplate
            {
                Trigger = trigger,
                Title = string.IsNullOrWhiteSpace(item.Title) ? trigger[1..] : item.Title.Trim(),
                Description = item.Description?.Trim() ?? string.Empty,
                Template = body,
                SuggestWhen = item.SuggestWhen,
            });
        }

        return templates.Count > 0 ? templates : throw new FormatException(CoreStrings.EmptyTemplateBundle);
    }

    public static string NormalizeTrigger(string? trigger) => "/" + (trigger ?? string.Empty).Trim().TrimStart('/');

    public static bool IsValidTrigger(string trigger) =>
        trigger.Length > 1 && trigger.StartsWith('/') && !trigger.Any(ch => char.IsWhiteSpace(ch) || char.IsControl(ch));

    // Recognize a JSON fence in a community post without treating prose as part of the JSON.
    private static string ExtractJson(string text)
    {
        if (text.StartsWith('{') || text.StartsWith('['))
        {
            return text;
        }

        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
        {
            var start = line.Trim();
            if (start.Length < 3 || start[0] is not ('~' or '`'))
            {
                continue;
            }

            var language = start.TrimStart(start[0]);
            var length = start.Length - language.Length;
            if (length < 3) continue;
            var isJson = language.Length == 0 || language.Trim().Equals("json", StringComparison.OrdinalIgnoreCase);
            var content = new System.Text.StringBuilder();
            while (reader.ReadLine() is { } body)
            {
                var end = body.Trim();
                if (end.Length >= length && end.All(ch => ch == start[0]))
                {
                    if (isJson) return content.ToString();
                    break;
                }

                if (isJson) content.AppendLine(body);
            }
        }

        return text;
    }

    private sealed record Envelope(int SchemaVersion, string? Kind, string? Name, string? Description, JsonElement Templates);
    private sealed record SharedTemplate(string? Trigger, string? Title, string? Description,
        string? Template, TemplateSuggestRule? SuggestWhen);
}
