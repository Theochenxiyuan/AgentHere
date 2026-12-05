using AgentHere.Core.Config;
using AgentHere.Core.Execution;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class ModelSyncPlannerTests
{
    private static ModelOption M(string id, string? label = null) => new() { Id = id, Label = label };

    private static ModelSyncSelection S(string id, bool isChecked) => new(M(id), isChecked);

    [Fact]
    public void CreatePlan_ListsSavedModelsMissingFromDiscovery_CaseInsensitive()
    {
        var saved = new[] { M("anthropic/claude-sonnet-4-6"), M("openai/gpt-old"), M("DeepSeek/DeepSeek-Flash") };
        var discovered = new[] { M("Anthropic/Claude-Sonnet-4-6"), M("deepseek/deepseek-flash"), M("openai/gpt-5.5") };

        var plan = ModelSyncPlanner.CreatePlan(saved, true, discovered, verifiesSavedModels: true);

        Assert.NotNull(plan);
        var missing = Assert.Single(plan.Missing);
        Assert.Equal("openai/gpt-old", missing.Model.Id);
        Assert.Equal("openai", missing.Provider);
        Assert.False(missing.IsProviderMissing);
        Assert.Contains("Anthropic/Claude-Sonnet-4-6", plan.InitiallyCheckedIds);
        Assert.Contains("deepseek/deepseek-flash", plan.InitiallyCheckedIds);
        Assert.DoesNotContain("openai/gpt-5.5", plan.InitiallyCheckedIds);
    }

    [Fact]
    public void CreatePlan_ManuallyAddedIdsAreCompared()
    {
        var saved = new[] { M("gpt-5.5"), M("my-typo-model") };
        var discovered = new[] { M("gpt-5.5"), M("gpt-5.5-mini") };

        var plan = ModelSyncPlanner.CreatePlan(saved, true, discovered, verifiesSavedModels: true);

        Assert.NotNull(plan);
        var missing = Assert.Single(plan.Missing);
        Assert.Equal("my-typo-model", missing.Model.Id);
        Assert.Null(missing.Provider);
        Assert.False(missing.IsProviderMissing);
    }

    [Fact]
    public void CreatePlan_FlagsProviderMissingWhenWholeProviderIsAbsent()
    {
        var saved = new[] { M("google/gemini-3-pro"), M("google/gemini-3-flash"), M("openai/gpt-old") };
        var discovered = new[] { M("openai/gpt-5.5"), M("anthropic/claude-opus-5") };

        var plan = ModelSyncPlanner.CreatePlan(saved, true, discovered, verifiesSavedModels: true);

        Assert.NotNull(plan);
        Assert.Equal(3, plan.Missing.Count);
        Assert.True(plan.Missing[0].IsProviderMissing);
        Assert.True(plan.Missing[1].IsProviderMissing);
        Assert.False(plan.Missing[2].IsProviderMissing);
    }

    [Fact]
    public void CreatePlan_PresetSourcesNeverReportMissingModels()
    {
        var saved = new[] { M("sonnet"), M("claude-opus-4-7-20260101") };
        var discovered = new[] { M("sonnet"), M("opus"), M("haiku") };

        var plan = ModelSyncPlanner.CreatePlan(saved, true, discovered, verifiesSavedModels: false);

        Assert.NotNull(plan);
        Assert.Empty(plan.Missing);
        Assert.Contains("sonnet", plan.InitiallyCheckedIds);
    }

    [Fact]
    public void CreatePlan_ReturnsNullWhenDiscoveryFailedOrEmpty()
    {
        var saved = new[] { M("openai/gpt-5.5") };

        Assert.Null(ModelSyncPlanner.CreatePlan(saved, false, [M("openai/gpt-5.5")], verifiesSavedModels: true));
        Assert.Null(ModelSyncPlanner.CreatePlan(saved, true, [], verifiesSavedModels: true));
    }

    [Fact]
    public void CreatePlan_NoMissingGroupWhenEverythingWasFound()
    {
        var plan = ModelSyncPlanner.CreatePlan([M("a/b")], true, [M("a/b"), M("a/c")], verifiesSavedModels: true);

        Assert.NotNull(plan);
        Assert.Empty(plan.Missing);
    }

    [Fact]
    public void MergeSelection_DefaultSelectionKeepsListUnchanged()
    {
        var saved = new[] { M("x/one"), M("y/gone"), M("x/two") };
        var discovered = new[] { M("x/two"), M("x/one"), M("x/three") };
        var plan = ModelSyncPlanner.CreatePlan(saved, true, discovered, verifiesSavedModels: true)!;

        var merged = ModelSyncPlanner.MergeSelection(
            saved,
            plan.Discovered.Select(m => new ModelSyncSelection(m, plan.InitiallyCheckedIds.Contains(m.Id))),
            plan.Missing.Select(m => new ModelSyncSelection(m.Model, true)));

        Assert.Equal(["x/one", "y/gone", "x/two"], merged.Select(m => m.Id));
    }

    [Fact]
    public void MergeSelection_UncheckedMissingModelIsRemovedAndOrderPreserved()
    {
        var saved = new[] { M("x/one"), M("y/gone"), M("x/two") };

        var merged = ModelSyncPlanner.MergeSelection(
            saved,
            [S("x/two", true), S("x/one", true), S("x/three", false)],
            [S("y/gone", false)]);

        Assert.Equal(["x/one", "x/two"], merged.Select(m => m.Id));
    }

    [Fact]
    public void MergeSelection_AppendsNewlyCheckedInDiscoveryOrder()
    {
        var saved = new[] { M("x/one"), M("x/two") };

        var merged = ModelSyncPlanner.MergeSelection(
            saved,
            [S("x/four", true), S("x/two", true), S("x/three", true), S("x/one", false)],
            []);

        Assert.Equal(["x/two", "x/four", "x/three"], merged.Select(m => m.Id));
    }

    [Fact]
    public void MergeSelection_UsesDiscoveredOptionForKeptModels()
    {
        var saved = new[] { M("x/one") };

        var merged = ModelSyncPlanner.MergeSelection(
            saved,
            [new ModelSyncSelection(M("X/One", "Model One"), true)],
            []);

        var only = Assert.Single(merged);
        Assert.Equal("Model One", only.Label);
    }

    [Fact]
    public void MergeSelection_KeepsUnverifiedSavedModelsSilently()
    {
        var saved = new[] { M("sonnet"), M("claude-opus-4-7-20260101"), M("haiku") };

        var merged = ModelSyncPlanner.MergeSelection(
            saved,
            [S("sonnet", true), S("opus", true), S("haiku", false)],
            []);

        Assert.Equal(["sonnet", "claude-opus-4-7-20260101", "opus"], merged.Select(m => m.Id));
    }
}
