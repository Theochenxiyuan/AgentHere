namespace AgentHere.Core.Config;

public enum TemplateConflictAction { Skip, Overwrite, KeepBoth }

public sealed record TemplateImportItem(PromptTemplate Incoming, PromptTemplate? Local, bool HasDraft)
{
    public bool IsIdentical => Local is not null &&
        Incoming.Title == Local.Title && Incoming.Description == Local.Description &&
        Incoming.Template == Local.Template.ReplaceLineEndings("\n").Trim() &&
        Incoming.SuggestWhen == Local.SuggestWhen;

    public bool IsConflict => Local is not null && !IsIdentical;
}

public sealed record TemplateImportChoice(bool Selected, TemplateConflictAction Action);

public sealed record TemplateImportResult(
    IReadOnlyList<PromptTemplate> Templates, IReadOnlyDictionary<int, PromptTemplate> Applied)
{
    public int Imported => Applied.Count;
}

/// <summary>Preview and commit use the same resolution, including reserved suffixes in this batch.</summary>
public sealed class TemplateImportPlan
{
    private readonly IReadOnlyList<PromptTemplate> _local;
    private readonly Dictionary<string, int> _indices = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<TemplateImportItem> Items { get; }

    public TemplateImportPlan(IReadOnlyList<PromptTemplate> local, ConfigShareBundle bundle,
        IEnumerable<string>? dirtyTriggers = null)
    {
        _local = local;
        var dirty = new HashSet<string>(dirtyTriggers ?? [], StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < local.Count; i++)
        {
            _indices.TryAdd(ConfigShareBundle.NormalizeTrigger(local[i].Trigger), i);
        }

        Items = bundle.Templates.Select(t => new TemplateImportItem(t,
            _indices.TryGetValue(t.Trigger, out var i) ? local[i] : null, dirty.Contains(t.Trigger))).ToArray();
    }

    public TemplateImportResult Resolve(IReadOnlyList<TemplateImportChoice> choices)
    {
        var result = _local.ToList();
        var applied = new Dictionary<int, PromptTemplate>();
        var taken = new HashSet<string>(_indices.Keys, StringComparer.OrdinalIgnoreCase);
        taken.UnionWith(Items.Where((_, i) => choices[i].Selected).Select(item => item.Incoming.Trigger));

        for (var i = 0; i < Items.Count; i++)
        {
            var item = Items[i];
            var choice = choices[i];
            if (!choice.Selected || item.IsIdentical) continue;

            var template = item.Incoming;
            if (item.Local is not null)
            {
                if (choice.Action == TemplateConflictAction.Skip) continue;
                if (choice.Action == TemplateConflictAction.Overwrite)
                {
                    if (item.HasDraft) continue;
                    result[_indices[template.Trigger]] = template;
                    applied.Add(i, template);
                    continue;
                }

                var suffix = 2;
                while (!taken.Add($"{template.Trigger}-{suffix}")) suffix++;
                template = template with { Trigger = $"{template.Trigger}-{suffix}" };
            }

            result.Add(template);
            applied.Add(i, template);
        }

        return new TemplateImportResult(result, applied);
    }
}
