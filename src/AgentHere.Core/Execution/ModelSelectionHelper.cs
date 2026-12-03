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
            var spaceIdx = labelTrimmed.IndexOf(' ');
            var firstWord = spaceIdx > 0 ? labelTrimmed[..spaceIdx] : labelTrimmed;
            firstWord = firstWord.Trim('(', ')', '[', ']', ':', '-');
            if (firstWord.Length >= 2 && char.IsAsciiLetter(firstWord[0]))
            {
                return firstWord;
            }
        }

        var trimmedId = option.Id.Trim();
        var dashIdx = trimmedId.IndexOf('-');
        if (dashIdx >= 2)
        {
            var prefix = trimmedId[..dashIdx];
            if (prefix.All(char.IsAsciiLetter))
            {
                return char.ToUpperInvariant(prefix[0]) + prefix[1..].ToLowerInvariant();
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
