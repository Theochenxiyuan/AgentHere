using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using AgentHere.Core.Diagnostics;

namespace AgentHere.Desktop.Shell.Updates;

internal enum UpdateProblem
{
    None,
    DownloadFailed,
    DownloadStalled,
    ChecksumMissing,
    ChecksumMismatch,
    SignatureInvalid,
    SignerUntrusted,
    InstallCanceled,
    InstallFailed,
}

internal sealed class UpdateFailureException(UpdateProblem problem, string? detail = null, Exception? inner = null)
    : Exception(detail ?? problem.ToString(), inner)
{
    public UpdateProblem Problem { get; } = problem;
    public string? Detail { get; } = detail;
}

internal static class UpdatePackageVerifier
{
    private static readonly Lazy<IReadOnlyList<string>> TrustedThumbprints = new(LoadTrustedThumbprints);

    /// <summary>Builds without a configured signer cannot verify installers, so in-app install stays off.</summary>
    public static bool HasTrustedSigners => TrustedThumbprints.Value.Count > 0;

    public static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexStringLower(hash);
    }

    public static void VerifySignature(string path)
    {
        var result = AuthenticodeInspector.Inspect(path);
        if (!AuthenticodeVerdicts.IsSignatureIntact(result.TrustResult))
        {
            throw new UpdateFailureException(UpdateProblem.SignatureInvalid, $"0x{result.TrustResult:X8}");
        }

        if (!UpdateSignerTrust.IsTrusted(result.SignerThumbprint, TrustedThumbprints.Value))
        {
            throw new UpdateFailureException(UpdateProblem.SignerUntrusted, result.SignerThumbprint);
        }
    }

    public static async Task VerifyAsync(string path, string expectedSha256, CancellationToken cancellationToken)
    {
        var actual = await ComputeSha256Async(path, cancellationToken);
        if (!Sha256Sums.HashesEqual(expectedSha256, actual))
        {
            throw new UpdateFailureException(UpdateProblem.ChecksumMismatch);
        }

        await Task.Run(() => VerifySignature(path), cancellationToken);
    }

    private static IReadOnlyList<string> LoadTrustedThumbprints() =>
        UpdateSignerTrust.ParseThumbprints(
            typeof(UpdatePackageVerifier).Assembly
                .GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => string.Equals(a.Key, UpdateSignerTrust.MetadataKey, StringComparison.Ordinal))?
                .Value);
}
