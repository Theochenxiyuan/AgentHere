using AgentHere.Core.Diagnostics;
using Xunit;

namespace AgentHere.Core.Tests;

public sealed class UpdateRulesTests
{
    private const string Hash = "3f2c1a9b8e7d6c5b4a39281706f5e4d3c2b1a09f8e7d6c5b4a39281706f5e4d3";

    private static string ReleaseJson(string tag, params (string Name, string Url, long Size)[] assets)
    {
        var assetJson = string.Join(",", assets.Select(a =>
            $$"""{"name":"{{a.Name}}","browser_download_url":"{{a.Url}}","size":{{a.Size}}}"""));
        return $$"""
            {
              "tag_name": "{{tag}}",
              "html_url": "https://github.com/Theochenxiyuan/AgentHere/releases/tag/{{tag}}",
              "draft": false,
              "prerelease": false,
              "assets": [{{assetJson}}]
            }
            """;
    }

    [Fact]
    public void ParseLatestRelease_FindsInstallerAndChecksums()
    {
        var json = ReleaseJson(
            "v1.2.0",
            ("SHA256SUMS.txt", "https://github.com/x/y/releases/download/v1.2.0/SHA256SUMS.txt", 90),
            ("AgentHere-Setup-1.2.0-win-x64.exe", "https://github.com/x/y/releases/download/v1.2.0/AgentHere-Setup-1.2.0-win-x64.exe", 123456));

        var result = ReleaseVersionComparer.ParseLatestReleaseJson(json, "1.1.0");

        Assert.True(result.HasUpdate);
        Assert.True(result.HasInstallableAssets);
        Assert.Equal("AgentHere-Setup-1.2.0-win-x64.exe", result.Installer!.Name);
        Assert.Equal(123456, result.Installer.Size);
        Assert.EndsWith("/SHA256SUMS.txt", result.Checksums!.DownloadUrl);
    }

    [Fact]
    public void ParseLatestRelease_MissingChecksumsIsNotInstallable()
    {
        var json = ReleaseJson(
            "v1.2.0",
            ("AgentHere-Setup-1.2.0-win-x64.exe", "https://example.com/AgentHere-Setup-1.2.0-win-x64.exe", 1));

        var result = ReleaseVersionComparer.ParseLatestReleaseJson(json, "1.1.0");

        Assert.True(result.HasUpdate);
        Assert.NotNull(result.Installer);
        Assert.Null(result.Checksums);
        Assert.False(result.HasInstallableAssets);
    }

    [Fact]
    public void ParseLatestRelease_InstallerForOtherVersionOrHttpIsIgnored()
    {
        var json = ReleaseJson(
            "v1.2.0",
            ("AgentHere-Setup-1.1.9-win-x64.exe", "https://example.com/AgentHere-Setup-1.1.9-win-x64.exe", 1),
            ("AgentHere-Setup-1.2.0-win-arm64.exe", "https://example.com/a.exe", 1),
            ("SHA256SUMS.txt", "http://example.com/SHA256SUMS.txt", 1));

        var result = ReleaseVersionComparer.ParseLatestReleaseJson(json, "1.1.0");

        Assert.Null(result.Installer);
        Assert.Null(result.Checksums);
        Assert.False(result.HasInstallableAssets);
    }

    [Fact]
    public void ParseLatestRelease_NoAssetsArrayStillReportsVersion()
    {
        const string json = """{"tag_name":"v1.2.0","html_url":"https://example.com/r","draft":false,"prerelease":false}""";

        var result = ReleaseVersionComparer.ParseLatestReleaseJson(json, "1.1.0");

        Assert.True(result.HasUpdate);
        Assert.Equal("1.2.0", result.LatestVersion);
        Assert.False(result.HasInstallableAssets);
    }

    [Fact]
    public void Sha256Sums_ParsesCommonFormats()
    {
        var content = "\uFEFF" + Hash.ToUpperInvariant() + "  AgentHere-Setup-1.2.0-win-x64.exe\r\n" +
            new string('a', 64) + " *other.zip\n" +
            "not-a-hash  broken.exe\n";

        var parsed = Sha256Sums.Parse(content);

        Assert.Equal(2, parsed.Count);
        Assert.Equal(Hash, parsed["agenthere-setup-1.2.0-win-x64.exe"]);
        Assert.Equal(new string('a', 64), parsed["other.zip"]);
        Assert.Null(Sha256Sums.FindHash(content, "missing.exe"));
    }

    [Fact]
    public void Sha256Sums_HashesEqualIsCaseInsensitive()
    {
        Assert.True(Sha256Sums.HashesEqual(Hash, Hash.ToUpperInvariant()));
        Assert.False(Sha256Sums.HashesEqual(Hash, new string('0', 64)));
        Assert.False(Sha256Sums.HashesEqual(null, Hash));
    }

    [Fact]
    public void SignerTrust_ParsesAndComparesThumbprints()
    {
        var trusted = UpdateSignerTrust.ParseThumbprints(
            "aa bb cc dd ee ff 00 11 22 33 44 55 66 77 88 99 aa bb cc dd;0123456789ABCDEF0123456789ABCDEF01234567, invalid;0123456789abcdef0123456789abcdef01234567");

        Assert.Equal(2, trusted.Count);
        Assert.True(UpdateSignerTrust.IsTrusted("AABBCCDDEEFF00112233445566778899AABBCCDD", trusted));
        Assert.True(UpdateSignerTrust.IsTrusted("\u200E0123456789abcdef0123456789abcdef01234567", trusted));
        Assert.False(UpdateSignerTrust.IsTrusted("FFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF", trusted));
        Assert.False(UpdateSignerTrust.IsTrusted(null, trusted));
        Assert.Empty(UpdateSignerTrust.ParseThumbprints(null));
        Assert.False(UpdateSignerTrust.IsTrusted("0123456789ABCDEF0123456789ABCDEF01234567", []));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(unchecked((int)0x800B0109), true)]
    [InlineData(unchecked((int)0x800B010A), true)]
    [InlineData(unchecked((int)0x800B0101), true)]
    [InlineData(unchecked((int)0x80096010), false)]
    [InlineData(unchecked((int)0x800B0100), false)]
    [InlineData(unchecked((int)0x800B0111), false)]
    public void AuthenticodeVerdicts_AcceptOnlyIntactSignatures(int result, bool expected)
    {
        Assert.Equal(expected, AuthenticodeVerdicts.IsSignatureIntact(result));
    }

    [Fact]
    public void CheckSchedule_RunsAtMostOncePerDay()
    {
        var now = new DateTimeOffset(2026, 12, 5, 10, 0, 0, TimeSpan.Zero);

        Assert.True(UpdateCheckSchedule.IsAutoCheckDue(null, now));
        Assert.False(UpdateCheckSchedule.IsAutoCheckDue(now.AddHours(-23.9), now));
        Assert.True(UpdateCheckSchedule.IsAutoCheckDue(now.AddHours(-24), now));
        Assert.True(UpdateCheckSchedule.IsAutoCheckDue(now.AddHours(2), now));
    }

    [Fact]
    public void CheckSchedule_SkippedVersionOnlySilencesAutomaticChecks()
    {
        Assert.False(UpdateCheckSchedule.ShouldNotify("1.2.0", "v1.2.0", isManualCheck: false));
        Assert.True(UpdateCheckSchedule.ShouldNotify("1.2.0", "1.2.0", isManualCheck: true));
        Assert.True(UpdateCheckSchedule.ShouldNotify("1.2.1", "1.2.0", isManualCheck: false));
        Assert.True(UpdateCheckSchedule.ShouldNotify("1.2.0", null, isManualCheck: false));
        Assert.False(UpdateCheckSchedule.ShouldNotify(null, null, isManualCheck: true));
    }

    [Theory]
    [InlineData(@"C:\Program Files\AgentHere\", @"C:\Program Files\AgentHere", true)]
    [InlineData(@"c:\program files\agenthere", @"C:\Program Files\AgentHere\", true)]
    [InlineData(@"""C:\Program Files\AgentHere\""", @"C:\Program Files\AgentHere\", true)]
    [InlineData(@"C:\Program Files\AgentHere", @"D:\Dev\artifacts\explorer-integration\Release\", false)]
    [InlineData(null, @"C:\Program Files\AgentHere\", false)]
    [InlineData("AgentHere", @"C:\AgentHere\", false)]
    public void InstallLocation_ComparesNormalizedDirectories(string? installLocation, string baseDirectory, bool expected)
    {
        Assert.Equal(expected, UpdateInstallLocation.IsSameDirectory(installLocation, baseDirectory));
    }

    [Fact]
    public void DownloadCleanup_KeepsOnlyRelevantInstallers()
    {
        Assert.True(UpdateDownloadCleanup.ShouldDelete("AgentHere-Setup-1.1.0-win-x64.exe", "1.1.0", null));
        Assert.True(UpdateDownloadCleanup.ShouldDelete("AgentHere-Setup-1.0.1-win-x64.exe", "1.1.0", null));
        Assert.False(UpdateDownloadCleanup.ShouldDelete("AgentHere-Setup-1.2.0-win-x64.exe", "1.1.0", null));
        Assert.True(UpdateDownloadCleanup.ShouldDelete("AgentHere-Setup-1.2.0-win-x64.exe.download", "1.1.0", null));
        Assert.True(UpdateDownloadCleanup.ShouldDelete("notes.txt", "1.1.0", null));

        Assert.False(UpdateDownloadCleanup.ShouldDelete("AgentHere-Setup-1.3.0-win-x64.exe", "1.1.0", "1.3.0"));
        Assert.True(UpdateDownloadCleanup.ShouldDelete("AgentHere-Setup-1.2.0-win-x64.exe", "1.1.0", "1.3.0"));
    }

    [Fact]
    public void UpdateState_RoundTripsAndToleratesCorruption()
    {
        var state = new UpdateState
        {
            LastCheckUtc = new DateTimeOffset(2026, 12, 5, 8, 30, 0, TimeSpan.Zero),
            SkippedVersion = "1.2.0",
        };

        var restored = UpdateState.Parse(state.Serialize());
        Assert.Equal(state, restored);

        Assert.Equal(new UpdateState(), UpdateState.Parse("{ not json"));
        Assert.Equal(new UpdateState(), UpdateState.Parse(""));
        Assert.Equal("1.3.0", UpdateState.Parse("""{"skippedVersion":"v1.3.0"}""").SkippedVersion);
    }

    [Theory]
    [InlineData(0, UpdateInstallerExitKind.Succeeded)]
    [InlineData(2, UpdateInstallerExitKind.Canceled)]
    [InlineData(5, UpdateInstallerExitKind.Canceled)]
    [InlineData(1223, UpdateInstallerExitKind.Canceled)]
    [InlineData(1, UpdateInstallerExitKind.Failed)]
    [InlineData(4, UpdateInstallerExitKind.Failed)]
    public void InstallerExit_ClassifiesInnoExitCodes(int exitCode, UpdateInstallerExitKind expected) =>
        Assert.Equal(expected, UpdateInstallerExit.Classify(exitCode));

    [Fact]
    public void InstallerExit_ArgumentsRequestSilentRelaunch()
    {
        Assert.Contains("/SILENT", UpdateInstallerExit.Arguments);
        Assert.Contains("/NORESTART", UpdateInstallerExit.Arguments);
        Assert.EndsWith(UpdateInstallerExit.RelaunchSwitch, UpdateInstallerExit.Arguments);
    }
}
