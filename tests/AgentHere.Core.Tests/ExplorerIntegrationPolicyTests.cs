using AgentHere.Core.Activation;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class ExplorerIntegrationPolicyTests
{
    [Theory]
    [InlineData(10, 0, 19041, false)]
    [InlineData(10, 0, 19045, false)]
    [InlineData(10, 0, 21999, false)]
    [InlineData(10, 0, 22000, true)]
    [InlineData(10, 0, 26100, true)]
    [InlineData(11, 0, 0, true)]
    public void SupportsSparsePackage_ChecksWindows11BuildThreshold(int major, int minor, int build, bool expected)
    {
        var actual = ExplorerIntegrationPolicy.SupportsSparsePackage(new Version(major, minor, build));

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void SupportsSparsePackage_NullVersion_ReturnsFalse()
    {
        Assert.False(ExplorerIntegrationPolicy.SupportsSparsePackage(null));
    }

    [Fact]
    public void ResolvePreferredMode_Windows10AlwaysUsesClassicRegistry()
    {
        var requestedModern = ExplorerIntegrationPolicy.ResolvePreferredMode(
            supportsSparsePackage: false,
            isWindowsClassicMenuEnabled: false,
            currentlyRegisteredMode: ExplorerIntegrationMode.SparsePackage,
            requestedMode: ExplorerIntegrationMode.SparsePackage);

        var defaultMode = ExplorerIntegrationPolicy.ResolvePreferredMode(
            supportsSparsePackage: false,
            isWindowsClassicMenuEnabled: false);

        Assert.Equal(ExplorerIntegrationMode.ClassicRegistry, requestedModern);
        Assert.Equal(ExplorerIntegrationMode.ClassicRegistry, defaultMode);
    }

    [Fact]
    public void ResolvePreferredMode_Windows11HonorsRequestThenCurrentThenClassicOverride()
    {
        var explicitClassic = ExplorerIntegrationPolicy.ResolvePreferredMode(
            supportsSparsePackage: true,
            isWindowsClassicMenuEnabled: false,
            currentlyRegisteredMode: ExplorerIntegrationMode.SparsePackage,
            requestedMode: ExplorerIntegrationMode.ClassicRegistry);

        var keepCurrentClassic = ExplorerIntegrationPolicy.ResolvePreferredMode(
            supportsSparsePackage: true,
            isWindowsClassicMenuEnabled: false,
            currentlyRegisteredMode: ExplorerIntegrationMode.ClassicRegistry);

        var detectClassicOverride = ExplorerIntegrationPolicy.ResolvePreferredMode(
            supportsSparsePackage: true,
            isWindowsClassicMenuEnabled: true);

        var defaultModern = ExplorerIntegrationPolicy.ResolvePreferredMode(
            supportsSparsePackage: true,
            isWindowsClassicMenuEnabled: false);

        Assert.Equal(ExplorerIntegrationMode.ClassicRegistry, explicitClassic);
        Assert.Equal(ExplorerIntegrationMode.ClassicRegistry, keepCurrentClassic);
        Assert.Equal(ExplorerIntegrationMode.ClassicRegistry, detectClassicOverride);
        Assert.Equal(ExplorerIntegrationMode.SparsePackage, defaultModern);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void ShouldConfirmModeSwitch_RequiresConfirmationOnlyWhenRegisteredAndChangingMode(
        bool hasAnyRegistration,
        bool isRegisteredInTargetMode,
        bool expected)
    {
        var actual = ExplorerIntegrationPolicy.ShouldConfirmModeSwitch(hasAnyRegistration, isRegisteredInTargetMode);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(false, ExplorerIntegrationMode.ClassicRegistry, true, true, false)]
    [InlineData(true, ExplorerIntegrationMode.ClassicRegistry, false, false, false)]
    [InlineData(true, ExplorerIntegrationMode.ClassicRegistry, true, false, true)]
    [InlineData(true, ExplorerIntegrationMode.SparsePackage, false, false, false)]
    [InlineData(true, ExplorerIntegrationMode.SparsePackage, true, false, false)]
    [InlineData(true, ExplorerIntegrationMode.SparsePackage, true, true, true)]
    public void WillModeSwitchRequireAppRestart_MatchesDetachedPackageRemovalCases(
        bool supportsSparsePackage,
        ExplorerIntegrationMode targetMode,
        bool hasRemovablePackage,
        bool requiresCleanRemoval,
        bool expected)
    {
        var actual = ExplorerIntegrationPolicy.WillModeSwitchRequireAppRestart(
            supportsSparsePackage,
            targetMode,
            hasRemovablePackage,
            requiresCleanRemoval);

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("modern", true, ExplorerIntegrationMode.SparsePackage)]
    [InlineData("SPARSE", true, ExplorerIntegrationMode.SparsePackage)]
    [InlineData("classic", true, ExplorerIntegrationMode.ClassicRegistry)]
    [InlineData("Registry", true, ExplorerIntegrationMode.ClassicRegistry)]
    [InlineData("auto", false, ExplorerIntegrationMode.SparsePackage)]
    [InlineData("", false, ExplorerIntegrationMode.SparsePackage)]
    [InlineData(null, false, ExplorerIntegrationMode.SparsePackage)]
    public void ExplorerIntegrationModeNames_TryParse_HandlesSupportedValues(
        string? input,
        bool expectedParsed,
        ExplorerIntegrationMode expectedMode)
    {
        var parsed = ExplorerIntegrationModeNames.TryParse(input, out var actualMode);

        Assert.Equal(expectedParsed, parsed);
        if (expectedParsed)
        {
            Assert.Equal(expectedMode, actualMode);
        }
    }

    [Fact]
    public void UserPathEditor_AddDirectory_AppendsOnceAndPreservesExistingEntries()
    {
        var initial = @"%USERPROFILE%\bin;C:\Tools\";
        var added = UserPathEditor.AddDirectory(initial, @"C:\Users\demo\AppData\Local\AgentHere\bin");
        var addedAgain = UserPathEditor.AddDirectory(added, @"c:\users\demo\appdata\local\agenthere\bin\");

        Assert.Equal(@"%USERPROFILE%\bin;C:\Tools\;C:\Users\demo\AppData\Local\AgentHere\bin", added);
        Assert.Equal(added, addedAgain);
        Assert.True(UserPathEditor.ContainsDirectory(added, @"C:\Users\demo\AppData\Local\AgentHere\bin\"));
    }

    [Fact]
    public void UserPathEditor_AddDirectory_HandlesEmptyCurrentPath()
    {
        var added = UserPathEditor.AddDirectory(null, @"C:\Users\demo\AppData\Local\AgentHere\bin");

        Assert.Equal(@"C:\Users\demo\AppData\Local\AgentHere\bin", added);
    }

    [Fact]
    public void UserPathEditor_RemoveDirectory_RemovesAllCaseInsensitiveVariants()
    {
        var raw = @"%USERPROFILE%\bin;C:\Users\demo\AppData\Local\AgentHere\bin\;C:\Tools;c:/users/demo/appdata/local/agenthere/bin";
        var cleaned = UserPathEditor.RemoveDirectory(raw, @"C:\Users\demo\AppData\Local\AgentHere\bin");

        Assert.Equal(@"%USERPROFILE%\bin;C:\Tools", cleaned);
        Assert.False(UserPathEditor.ContainsDirectory(cleaned, @"C:\Users\demo\AppData\Local\AgentHere\bin"));
    }
}
