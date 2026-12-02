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
        bool sortProvidersAlphabetically = false)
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
