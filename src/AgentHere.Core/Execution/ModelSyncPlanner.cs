using AgentHere.Core.Config;

namespace AgentHere.Core.Execution;

/// <summary>A saved (enabled) model that the latest successful discovery did not return.</summary>
public sealed record MissingSavedModel(ModelOption Model, string? Provider, bool IsProviderMissing);

/// <summary>Comparison of the enabled model list against one successful discovery result.</summary>
public sealed record ModelSyncPlan(
    IReadOnlyList<ModelOption> Discovered,
    IReadOnlyList<MissingSavedModel> Missing,
    IReadOnlySet<string> InitiallyCheckedIds);

/// <summary>Check state of one row in the sync picker, keyed by model ID.</summary>
public readonly record struct ModelSyncSelection(ModelOption Option, bool IsChecked);

public static class ModelSyncPlanner
{
    /// <summary>
    /// Builds the picker plan, or returns <c>null</c> when discovery failed or returned nothing,
    /// in which case the enabled list must stay untouched.
    /// </summary>
    /// <param name="verifiesSavedModels">
    /// <c>false</c> for sources that only list built-in presets (Claude): saved IDs they do not list
    /// cannot be judged and are kept silently.
    /// </param>
    public static ModelSyncPlan? CreatePlan(
        IReadOnlyList<ModelOption> savedModels,
        bool discoverySucceeded,
        IReadOnlyList<ModelOption> discoveredModels,
        bool verifiesSavedModels)
    {
        ArgumentNullException.ThrowIfNull(savedModels);
        ArgumentNullException.ThrowIfNull(discoveredModels);

        if (!discoverySucceeded)
        {
            return null;
        }

        var discovered = DistinctById(discoveredModels);
        if (discovered.Count == 0)
        {
            return null;
        }

        var discoveredIds = discovered
            .Select(m => m.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var savedIds = savedModels
            .Where(m => !string.IsNullOrWhiteSpace(m.Id))
            .Select(m => m.Id.Trim())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var initiallyChecked = discovered
            .Where(m => savedIds.Contains(m.Id))
            .Select(m => m.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = verifiesSavedModels
            ? FindMissing(savedModels, discovered, discoveredIds)
            : [];

        return new ModelSyncPlan(discovered, missing, initiallyChecked);
    }

    /// <summary>
    /// Merges the picker selection into the enabled list: saved models keep their positions when they stay
    /// checked (or were never shown), and newly checked discovered models are appended in discovery order.
    /// </summary>
    public static IReadOnlyList<ModelOption> MergeSelection(
        IReadOnlyList<ModelOption> savedModels,
        IEnumerable<ModelSyncSelection> discoveredSelections,
        IEnumerable<ModelSyncSelection> missingSelections)
    {
        ArgumentNullException.ThrowIfNull(savedModels);
        ArgumentNullException.ThrowIfNull(discoveredSelections);
        ArgumentNullException.ThrowIfNull(missingSelections);

        var discoveredList = discoveredSelections.ToArray();
        var discoveredById = new Dictionary<string, ModelSyncSelection>(StringComparer.OrdinalIgnoreCase);
        foreach (var selection in discoveredList)
        {
            discoveredById.TryAdd(selection.Option.Id, selection);
        }

        var missingById = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var selection in missingSelections)
        {
            missingById.TryAdd(selection.Option.Id, selection.IsChecked);
        }

        var result = new List<ModelOption>();
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var existing in savedModels)
        {
            if (string.IsNullOrWhiteSpace(existing.Id))
            {
                continue;
            }

            if (discoveredById.TryGetValue(existing.Id, out var discovered))
            {
                if (discovered.IsChecked && added.Add(discovered.Option.Id))
                {
                    result.Add(discovered.Option);
                }
            }
            else if (missingById.TryGetValue(existing.Id, out var keep))
            {
                if (keep && added.Add(existing.Id))
                {
                    result.Add(existing);
                }
            }
            else if (added.Add(existing.Id))
            {
                result.Add(existing);
            }
        }

        foreach (var selection in discoveredList)
        {
            if (selection.IsChecked && added.Add(selection.Option.Id))
            {
                result.Add(selection.Option);
            }
        }

        return result;
    }

    private static List<MissingSavedModel> FindMissing(
        IReadOnlyList<ModelOption> savedModels,
        IReadOnlyList<ModelOption> discovered,
        HashSet<string> discoveredIds)
    {
        var discoveredProviders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var model in discovered)
        {
            if (ModelSelectionHelper.TrySplitProviderModel(model.Id, out var provider, out _))
            {
                discoveredProviders.Add(provider);
            }
        }

        var missing = new List<MissingSavedModel>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var saved in savedModels)
        {
            if (string.IsNullOrWhiteSpace(saved.Id) ||
                discoveredIds.Contains(saved.Id) ||
                !seen.Add(saved.Id))
            {
                continue;
            }

            var hasProvider = ModelSelectionHelper.TrySplitProviderModel(saved.Id, out var provider, out _);
            missing.Add(new MissingSavedModel(
                Model: saved,
                Provider: hasProvider ? provider : null,
                IsProviderMissing: hasProvider && !discoveredProviders.Contains(provider)));
        }

        return missing;
    }

    private static List<ModelOption> DistinctById(IReadOnlyList<ModelOption> models)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<ModelOption>(models.Count);
        foreach (var model in models)
        {
            if (model is not null && !string.IsNullOrWhiteSpace(model.Id) && seen.Add(model.Id))
            {
                result.Add(model);
            }
        }

        return result;
    }
}
