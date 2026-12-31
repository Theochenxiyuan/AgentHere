using System.Text.Json;
using AgentHere.Core.Config;
using AgentHere.Core.Localization;

namespace AgentHere.Core.Execution;

public sealed record ModelProviderGroup(
    string Provider,
    IReadOnlyList<ModelOption> Models);

public static class ModelSelectionHelper
{
    public static bool TrySplitProviderModel(
        string? value,
        out string providerId,
        out string modelId)
    {
        providerId = string.Empty;
        modelId = string.Empty;

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (ContainsInvalidModelChar(trimmed))
        {
            return false;
        }

        var slashIndex = trimmed.IndexOf('/');
        if (slashIndex <= 0 || slashIndex >= trimmed.Length - 1)
        {
            return false;
        }

        var provider = trimmed[..slashIndex];
        var model = trimmed[(slashIndex + 1)..];
        if (string.IsNullOrEmpty(provider) ||
            string.IsNullOrEmpty(model) ||
            provider.StartsWith('-') ||
            model.StartsWith('/') ||
            model.EndsWith('/'))
        {
            return false;
        }

        providerId = provider;
        modelId = model;
        return true;
    }

    public static bool IsValidProviderModel(string? value) =>
        TrySplitProviderModel(value, out _, out _);

    public static string? NormalizeProviderModel(string? value) =>
        TrySplitProviderModel(value, out var providerId, out var modelId)
            ? $"{providerId}/{modelId}"
            : null;

    public static string? NormalizeModelId(string? value, bool requireProviderPrefix)
    {
        if (requireProviderPrefix)
        {
            return NormalizeProviderModel(value);
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (ContainsInvalidModelChar(trimmed) || trimmed.StartsWith('-'))
        {
            return null;
        }

        return trimmed;
    }

    public static IReadOnlyList<ModelOption> SanitizeModelOptions(
        IEnumerable<ModelOption>? models,
        bool requireProviderPrefix = true)
    {
        if (models is null)
        {
            return [];
        }

        var results = new List<ModelOption>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in models)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Id))
            {
                continue;
            }

            var trimmedId = item.Id.Trim();
            if (requireProviderPrefix)
            {
                if (!TrySplitProviderModel(trimmedId, out var providerId, out var modelId))
                {
                    continue;
                }

                trimmedId = $"{providerId}/{modelId}";
            }
            else if (ContainsInvalidModelChar(trimmedId) || trimmedId.StartsWith('-'))
            {
                continue;
            }

            if (!seen.Add(trimmedId))
            {
                continue;
            }

            var trimmedLabel = string.IsNullOrWhiteSpace(item.Label)
                ? null
                : item.Label.Trim();
            if (string.Equals(trimmedLabel, trimmedId, StringComparison.Ordinal))
            {
                trimmedLabel = null;
            }

            results.Add(new ModelOption
            {
                Id = trimmedId,
                Label = trimmedLabel,
            });
        }

        return results;
    }

    public static IReadOnlyList<ModelOption> ParseOpenCodeApiModelsJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            JsonElement listElement;

            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("data", out var dataProp) &&
                dataProp.ValueKind == JsonValueKind.Array)
            {
                listElement = dataProp;
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                listElement = root;
            }
            else
            {
                return [];
            }

            var parsed = new List<ModelOption>();
            foreach (var entry in listElement.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                if (entry.TryGetProperty("enabled", out var enabledProp) &&
                    enabledProp.ValueKind == JsonValueKind.False)
                {
                    continue;
                }

                if (entry.TryGetProperty("type", out var typeProp) &&
                    typeProp.ValueKind == JsonValueKind.String &&
                    !string.Equals(typeProp.GetString()?.Trim(), "chat", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var providerId = TryGetTrimmedString(entry, "providerID");
                var modelId = TryGetTrimmedString(entry, "id") ?? TryGetTrimmedString(entry, "modelID");
                if (string.IsNullOrWhiteSpace(providerId) || string.IsNullOrWhiteSpace(modelId))
                {
                    continue;
                }

                var fullId = $"{providerId}/{modelId}";
                if (!IsValidProviderModel(fullId))
                {
                    continue;
                }

                var label = TryGetTrimmedString(entry, "name");
                parsed.Add(new ModelOption
                {
                    Id = fullId,
                    Label = label,
                });
            }

            return SanitizeModelOptions(parsed, requireProviderPrefix: true);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static IReadOnlyList<ModelOption> ParseOpenCodeModelsCliOutput(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return [];
        }

        var parsed = new List<ModelOption>();
        var lines = stdout.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines)
        {
            if (TrySplitProviderModel(line, out var providerId, out var modelId))
            {
                parsed.Add(new ModelOption
                {
                    Id = $"{providerId}/{modelId}",
                });
            }
        }

        return SanitizeModelOptions(parsed, requireProviderPrefix: true);
    }

    /// <summary>
    /// True when <c>opencode models</c> failed instead of reporting an empty catalog. Only the exit code is checked
    /// because the wording OpenCode prints to stderr changes between versions.
    /// </summary>
    public static bool IsFailedOpenCodeModelsRun(int exitCode, IReadOnlyList<ModelOption> models)
    {
        ArgumentNullException.ThrowIfNull(models);
        return exitCode != 0 && models.Count == 0;
    }

    public static IReadOnlyList<ModelOption> ParseOmpModelsJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            JsonElement listElement;

            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("models", out var modelsProp) &&
                modelsProp.ValueKind == JsonValueKind.Array)
            {
                listElement = modelsProp;
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                listElement = root;
            }
            else
            {
                return [];
            }

            var parsed = new List<ModelOption>();
            foreach (var entry in listElement.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                if (entry.TryGetProperty("kind", out var kindProp) &&
                    kindProp.ValueKind == JsonValueKind.String &&
                    !string.Equals(kindProp.GetString()?.Trim(), "chat", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var selector = TryGetTrimmedString(entry, "selector");
                var provider = TryGetTrimmedString(entry, "provider");
                var modelId = TryGetTrimmedString(entry, "id");

                var fullId = !string.IsNullOrWhiteSpace(selector)
                    ? selector
                    : !string.IsNullOrWhiteSpace(provider) && !string.IsNullOrWhiteSpace(modelId)
                        ? $"{provider}/{modelId}"
                        : modelId;

                var normalizedId = NormalizeModelId(fullId, requireProviderPrefix: false);
                if (string.IsNullOrEmpty(normalizedId))
                {
                    continue;
                }

                var label = TryGetTrimmedString(entry, "name");
                parsed.Add(new ModelOption
                {
                    Id = normalizedId,
                    Label = label,
                });
            }

            return SanitizeModelOptions(parsed, requireProviderPrefix: false);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static IReadOnlyList<ModelOption> ParsePiListModelsOutput(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return [];
        }

        var lines = stdout.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var tableModels = new List<ModelOption>();
        var fallbackModels = new List<ModelOption>();
        var seenHeader = false;

        foreach (var line in lines)
        {
            if (line.StartsWith("Warning:", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var cols = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (cols.Length == 0)
            {
                continue;
            }

            if (cols.Length >= 2 &&
                string.Equals(cols[0], "provider", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(cols[1], "model", StringComparison.OrdinalIgnoreCase))
            {
                seenHeader = true;
                continue;
            }

            if (cols.All(c => c.All(ch => ch is '-' or '=' or '─')))
            {
                continue;
            }

            if (seenHeader)
            {
                if (cols.Length >= 2 &&
                    TrySplitProviderModel($"{cols[0]}/{cols[1]}", out var providerId, out var modelId))
                {
                    tableModels.Add(new ModelOption { Id = $"{providerId}/{modelId}" });
                }

                continue;
            }

            if (cols.Length == 1 &&
                TrySplitProviderModel(cols[0], out var directProvider, out var directModel))
            {
                fallbackModels.Add(new ModelOption { Id = $"{directProvider}/{directModel}" });
            }
            else if (cols.Length >= 6 &&
                IsYesNoToken(cols[^1]) &&
                IsYesNoToken(cols[^2]) &&
                TrySplitProviderModel($"{cols[0]}/{cols[1]}", out var inferredProvider, out var inferredModel))
            {
                fallbackModels.Add(new ModelOption { Id = $"{inferredProvider}/{inferredModel}" });
            }
        }

        var selected = seenHeader ? tableModels : fallbackModels;
        return SanitizeModelOptions(selected, requireProviderPrefix: true);
    }

    public static IReadOnlyList<ModelOption> ParseAntigravityModelsOutput(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return [];
        }

        var parsed = new List<ModelOption>();
        var lines = stdout.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line))
            {
                continue;
            }

            var tabIndex = line.IndexOf('\t');
            if (tabIndex > 0)
            {
                var rawId = line[..tabIndex].Trim();
                var rawLabel = line[(tabIndex + 1)..].Trim();
                var normalizedId = NormalizeModelId(rawId, requireProviderPrefix: false);
                if (!string.IsNullOrEmpty(normalizedId))
                {
                    parsed.Add(new ModelOption
                    {
                        Id = normalizedId,
                        Label = string.IsNullOrWhiteSpace(rawLabel) ? null : rawLabel,
                    });
                }

                continue;
            }

            var singleTokenId = NormalizeModelId(line, requireProviderPrefix: false);
            if (!string.IsNullOrEmpty(singleTokenId))
            {
                parsed.Add(new ModelOption { Id = singleTokenId });
            }
        }

        return SanitizeModelOptions(parsed, requireProviderPrefix: false);
    }

    /// <summary>Reads the model table that <c>droid exec --help</c> prints under its "… Models:" headings.</summary>
    public static IReadOnlyList<ModelOption> ParseDroidExecHelpModels(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return [];
        }

        var parsed = new List<ModelOption>();
        var inModelSection = false;
        foreach (var rawLine in stdout.Split(["\r\n", "\n"], StringSplitOptions.None))
        {
            var line = rawLine.TrimEnd();
            if (line.Length == 0)
            {
                inModelSection = false;
                continue;
            }

            if (!char.IsWhiteSpace(line[0]))
            {
                inModelSection = line.EndsWith("Models:", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inModelSection)
            {
                continue;
            }

            var entry = line.Trim();
            var separatorIndex = entry.IndexOfAny([' ', '\t']);
            var rawId = separatorIndex > 0 ? entry[..separatorIndex] : entry;
            var rawLabel = separatorIndex > 0 ? entry[separatorIndex..].Trim() : string.Empty;
            if (rawLabel.Contains("[Deprecated]", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var normalizedId = NormalizeModelId(rawId, requireProviderPrefix: false);
            if (string.IsNullOrEmpty(normalizedId))
            {
                continue;
            }

            var label = rawLabel.Replace("(default)", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            parsed.Add(new ModelOption
            {
                Id = normalizedId,
                Label = label.Length == 0 ? null : label,
            });
        }

        return SanitizeModelOptions(parsed, requireProviderPrefix: false);
    }

    /// <summary>Reads the list that <c>grok models</c> prints under "Available models:", where <c>*</c> marks the default.</summary>
    public static IReadOnlyList<ModelOption> ParseGrokModelsOutput(string? stdout)
    {
        // Signed out, grok lists a placeholder "default" model that --model does not accept.
        if (string.IsNullOrWhiteSpace(stdout) ||
            stdout.Contains("not authenticated", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var parsed = new List<ModelOption>();
        var inModelSection = false;
        foreach (var rawLine in stdout.Split(["\r\n", "\n"], StringSplitOptions.None))
        {
            var line = rawLine.TrimEnd();
            if (line.Length == 0)
            {
                continue;
            }

            if (!char.IsWhiteSpace(line[0]))
            {
                inModelSection = line.EndsWith("models:", StringComparison.OrdinalIgnoreCase) &&
                    !line.StartsWith("Default", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inModelSection)
            {
                continue;
            }

            var entry = line.Trim().TrimStart('*').Trim();
            var separatorIndex = entry.IndexOfAny([' ', '\t']);
            var rawId = separatorIndex > 0 ? entry[..separatorIndex] : entry;
            var rawLabel = separatorIndex > 0 ? entry[separatorIndex..].Trim() : string.Empty;
            var normalizedId = NormalizeModelId(rawId, requireProviderPrefix: false);
            if (string.IsNullOrEmpty(normalizedId))
            {
                continue;
            }

            var label = rawLabel.Replace("(default)", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            if (label.Length > 1 && label[0] == '(' && label[^1] == ')')
            {
                label = label[1..^1].Trim();
            }

            parsed.Add(new ModelOption
            {
                Id = normalizedId,
                Label = label.Length == 0 ? null : label,
            });
        }

        return SanitizeModelOptions(parsed, requireProviderPrefix: false);
    }
    /// <summary>
    /// Reads model families from <c>devin models list --format json</c>. Only family slugs are kept:
    /// each family carries dozens of reasoning-level variants, which stay reachable by manual entry.
    /// </summary>
    public static IReadOnlyList<ModelOption> ParseDevinModelsListJson(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return [];
        }

        // Sign-in or update banners can be printed before the JSON document.
        var start = stdout.IndexOf('{');
        if (start < 0)
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(stdout.AsMemory(start));
            if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                !doc.RootElement.TryGetProperty("families", out var familiesProp) ||
                familiesProp.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var parsed = new List<ModelOption>();
            foreach (var family in familiesProp.EnumerateArray())
            {
                if (family.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var slug = TryGetTrimmedString(family, "slug");
                if (string.IsNullOrEmpty(slug) &&
                    family.TryGetProperty("variants", out var variantsProp) &&
                    variantsProp.ValueKind == JsonValueKind.Array &&
                    variantsProp.GetArrayLength() == 1)
                {
                    slug = TryGetTrimmedString(variantsProp[0], "model_uid");
                }

                if (!IsDevinModelSlug(slug) || IsDevinFusionFamily(family, slug!))
                {
                    continue;
                }

                parsed.Add(new ModelOption
                {
                    Id = slug!,
                    Label = TryGetTrimmedString(family, "family_label"),
                });
            }

            return SanitizeModelOptions(parsed, requireProviderPrefix: false);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    // Fusion pairs a lead with a sidekick model and is chosen in-session via /fusion; the bare family
    // slug hides that choice and fails on plans without Fusion, so it is left to manual entry.
    private static bool IsDevinFusionFamily(JsonElement family, string slug)
    {
        return string.Equals(slug, "fusion", StringComparison.Ordinal) ||
            string.Equals(TryGetTrimmedString(family, "family_uid"), "fusion", StringComparison.Ordinal);
    }

    // Older families also report enum-style ids (MODEL_PRIVATE_11) that --model does not accept.
    private static bool IsDevinModelSlug(string? value)
    {
        if (string.IsNullOrEmpty(value) || !(char.IsAsciiLetterLower(value[0]) || char.IsAsciiDigit(value[0])))
        {
            return false;
        }

        foreach (var ch in value)
        {
            if (!(char.IsAsciiLetterLower(ch) || char.IsAsciiDigit(ch) || ch is '.' or '-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    public static IReadOnlyList<ModelOption> ParseCodexAppServerModelListJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            JsonElement listElement;

            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("result", out var resultProp) &&
                resultProp.ValueKind == JsonValueKind.Object &&
                resultProp.TryGetProperty("data", out var resultDataProp) &&
                resultDataProp.ValueKind == JsonValueKind.Array)
            {
                listElement = resultDataProp;
            }
            else if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("data", out var dataProp) &&
                dataProp.ValueKind == JsonValueKind.Array)
            {
                listElement = dataProp;
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                listElement = root;
            }
            else
            {
                return [];
            }

            var parsed = new List<ModelOption>();
            foreach (var entry in listElement.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                if (entry.TryGetProperty("hidden", out var hiddenProp) &&
                    hiddenProp.ValueKind == JsonValueKind.True)
                {
                    continue;
                }

                var rawId = TryGetTrimmedString(entry, "id") ?? TryGetTrimmedString(entry, "model");
                var normalizedId = NormalizeModelId(rawId, requireProviderPrefix: false);
                if (string.IsNullOrEmpty(normalizedId))
                {
                    continue;
                }

                var label = TryGetTrimmedString(entry, "displayName") ?? TryGetTrimmedString(entry, "name");
                parsed.Add(new ModelOption
                {
                    Id = normalizedId,
                    Label = label,
                });
            }

            return SanitizeModelOptions(parsed, requireProviderPrefix: false);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string? TryParseClaudeSettingsModel(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var rawModel = TryGetTrimmedString(doc.RootElement, "model");
            return NormalizeModelId(rawModel, requireProviderPrefix: false);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static IReadOnlyList<ModelOption> CreateClaudeCodePresetModels(string? localConfiguredModel = null)
    {
        var list = new List<ModelOption>
        {
            new() { Id = "sonnet", Label = "Sonnet (Latest)" },
            new() { Id = "opus", Label = "Opus (Latest)" },
            new() { Id = "haiku", Label = "Haiku (Latest)" },
            new() { Id = "opusplan", Label = "OpusPlan (Opus plan + Sonnet exec)" },
            new() { Id = "sonnet[1m]", Label = "Sonnet (1M Context)" },
            new() { Id = "opus[1m]", Label = "Opus (1M Context)" },
        };

        var normalizedLocal = NormalizeModelId(localConfiguredModel, requireProviderPrefix: false);
        if (!string.IsNullOrEmpty(normalizedLocal) &&
            !list.Any(m => string.Equals(m.Id, normalizedLocal, StringComparison.OrdinalIgnoreCase)))
        {
            list.Add(new ModelOption { Id = normalizedLocal });
        }

        return SanitizeModelOptions(list, requireProviderPrefix: false);
    }

    public static string FormatGroupLabel(ModelOption option, string? fallbackGroup = null)
    {
        ArgumentNullException.ThrowIfNull(option);

        if (TrySplitProviderModel(option.Id, out var parsedProvider, out _))
        {
            return parsedProvider;
        }

        if (!string.IsNullOrWhiteSpace(option.Label))
        {
            var labelTrimmed = option.Label.Trim();
            var sepIdx = labelTrimmed.IndexOfAny([' ', '-']);
            var firstToken = sepIdx > 0 ? labelTrimmed[..sepIdx] : labelTrimmed;
            firstToken = firstToken.Trim('(', ')', '[', ']', ':', '-');
            if (firstToken.Length >= 2 && char.IsAsciiLetter(firstToken[0]))
            {
                return firstToken;
            }
        }

        var trimmedId = option.Id.Trim();
        var dashIdx = trimmedId.IndexOf('-');
        if (dashIdx >= 2)
        {
            var prefix = trimmedId[..dashIdx];
            if (prefix.All(char.IsAsciiLetter))
            {
                return prefix.Equals("gpt", StringComparison.OrdinalIgnoreCase)
                    ? "GPT"
                    : char.ToUpperInvariant(prefix[0]) + prefix[1..].ToLowerInvariant();
            }
        }

        return string.IsNullOrWhiteSpace(fallbackGroup)
            ? CoreStrings.OtherProviderLabel
            : fallbackGroup.Trim();
    }

    public static string FormatShortDisplayName(ModelOption option)
    {
        ArgumentNullException.ThrowIfNull(option);

        if (!string.IsNullOrWhiteSpace(option.Label))
        {
            return option.Label.Trim();
        }

        return FormatShortDisplayName(option.Id);
    }

    public static string FormatShortDisplayName(string? modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return string.Empty;
        }

        var trimmed = modelId.Trim();
        var lastSlash = trimmed.LastIndexOf('/');
        return lastSlash >= 0 && lastSlash < trimmed.Length - 1
            ? trimmed[(lastSlash + 1)..]
            : trimmed;
    }

    public static string FormatProviderHint(string? modelId)
    {
        if (!TrySplitProviderModel(modelId, out var providerId, out _))
        {
            return string.Empty;
        }

        return providerId;
    }

    public static string FormatModelIdWithoutProvider(string? modelId)
    {
        if (TrySplitProviderModel(modelId, out _, out var innerModelId))
        {
            return innerModelId;
        }

        return string.IsNullOrWhiteSpace(modelId) ? string.Empty : modelId.Trim();
    }

    public static IReadOnlyList<ModelProviderGroup> GroupByProvider(
        IEnumerable<ModelOption>? models,
        bool sortProvidersAlphabetically = false,
        bool inferFamilyWhenUnprefixed = false)
    {
        if (models is null)
        {
            return [];
        }

        var groupOrder = new List<string>();
        var grouped = new Dictionary<string, List<ModelOption>>(StringComparer.OrdinalIgnoreCase);

        foreach (var model in models)
        {
            if (model is null || string.IsNullOrWhiteSpace(model.Id))
            {
                continue;
            }

            var provider = TrySplitProviderModel(model.Id, out var parsedProvider, out _)
                ? parsedProvider
                : inferFamilyWhenUnprefixed
                    ? FormatGroupLabel(model)
                    : CoreStrings.OtherProviderLabel;

            if (!grouped.TryGetValue(provider, out var bucket))
            {
                bucket = [];
                grouped[provider] = bucket;
                groupOrder.Add(provider);
            }

            bucket.Add(model);
        }

        IEnumerable<string> orderedProviders = sortProvidersAlphabetically
            ? groupOrder.OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
            : groupOrder;

        return orderedProviders
            .Select(provider => new ModelProviderGroup(provider, grouped[provider]))
            .ToArray();
    }

    private static bool IsYesNoToken(string value) =>
        string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(value, "no", StringComparison.OrdinalIgnoreCase);

    private static string? TryGetTrimmedString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var prop) || prop.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var value = prop.GetString()?.Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static bool ContainsInvalidModelChar(string text)
    {
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                return true;
            }
        }

        return false;
    }
}
