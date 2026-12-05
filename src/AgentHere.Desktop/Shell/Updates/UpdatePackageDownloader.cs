using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using AgentHere.Core.Diagnostics;

namespace AgentHere.Desktop.Shell.Updates;

internal readonly record struct UpdateDownloadProgress(long ReceivedBytes, long? TotalBytes, bool IsVerifying);

internal sealed record DownloadedInstaller(string Path, string Sha256, string Version);

internal static class UpdatePackageDownloader
{
    private const long MaxChecksumsBytes = 64 * 1024;
    private const long MaxInstallerBytes = 512L * 1024 * 1024;
    private const int BufferSize = 81920;
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(120);
    private static readonly HttpClient Http = CreateClient();

    public static string UpdatesDirectory => Path.Combine(Path.GetTempPath(), "AgentHere", "updates");

    /// <summary>Removes partial downloads and installers that are not worth keeping.</summary>
    /// <param name="targetVersion">Version being downloaded; <c>null</c> keeps installers newer than the running app.</param>
    public static void CleanupStale(string currentVersion, string? targetVersion)
    {
        try
        {
            if (!Directory.Exists(UpdatesDirectory))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(UpdatesDirectory))
            {
                if (UpdateDownloadCleanup.ShouldDelete(Path.GetFileName(file), currentVersion, targetVersion))
                {
                    TryDelete(file);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static void TryDelete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static async Task<DownloadedInstaller> DownloadAsync(
        ReleaseCheckResult release,
        IProgress<UpdateDownloadProgress> progress,
        CancellationToken cancellationToken)
    {
        var installer = release.Installer ?? throw new UpdateFailureException(UpdateProblem.DownloadFailed);
        var checksums = release.Checksums ?? throw new UpdateFailureException(UpdateProblem.ChecksumMissing);
        var version = release.LatestVersion ?? throw new UpdateFailureException(UpdateProblem.DownloadFailed);

        try
        {
            Directory.CreateDirectory(UpdatesDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new UpdateFailureException(UpdateProblem.DownloadFailed, exception.Message, exception);
        }

        CleanupStale(release.CurrentVersion, version);
        var expectedHash = await FetchExpectedHashAsync(checksums, installer.Name, cancellationToken);

        // The asset name was matched against the expected installer file name, so it is a plain file name.
        var finalPath = Path.Combine(UpdatesDirectory, installer.Name);
        if (File.Exists(finalPath))
        {
            var existingSize = new FileInfo(finalPath).Length;
            progress.Report(new UpdateDownloadProgress(existingSize, existingSize, IsVerifying: true));
            try
            {
                await UpdatePackageVerifier.VerifyAsync(finalPath, expectedHash, cancellationToken);
                return new DownloadedInstaller(finalPath, expectedHash, version);
            }
            catch (UpdateFailureException)
            {
                TryDelete(finalPath);
            }
        }

        var partialPath = finalPath + UpdateDownloadCleanup.PartialSuffix;
        long receivedBytes;
        try
        {
            (var actualHash, receivedBytes) = await DownloadToFileAsync(installer, partialPath, progress, cancellationToken);
            if (!Sha256Sums.HashesEqual(expectedHash, actualHash))
            {
                throw new UpdateFailureException(UpdateProblem.ChecksumMismatch);
            }

            File.Move(partialPath, finalPath, overwrite: true);
        }
        catch
        {
            TryDelete(partialPath);
            throw;
        }

        progress.Report(new UpdateDownloadProgress(receivedBytes, receivedBytes, IsVerifying: true));
        try
        {
            await Task.Run(() => UpdatePackageVerifier.VerifySignature(finalPath), cancellationToken);
        }
        catch
        {
            TryDelete(finalPath);
            throw;
        }

        return new DownloadedInstaller(finalPath, expectedHash, version);
    }

    private static async Task<string> FetchExpectedHashAsync(
        ReleaseAsset checksums,
        string installerName,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(StallTimeout);
        try
        {
            using var response = await Http.GetAsync(checksums.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new UpdateFailureException(UpdateProblem.DownloadFailed, $"HTTP {(int)response.StatusCode}");
            }

            if (response.Content.Headers.ContentLength > MaxChecksumsBytes)
            {
                throw new UpdateFailureException(UpdateProblem.ChecksumMissing);
            }

            var content = await response.Content.ReadAsStringAsync(timeout.Token);
            return Sha256Sums.FindHash(content, installerName)
                ?? throw new UpdateFailureException(UpdateProblem.ChecksumMissing);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateFailureException(UpdateProblem.DownloadStalled);
        }
        catch (HttpRequestException exception)
        {
            throw new UpdateFailureException(UpdateProblem.DownloadFailed, exception.Message, exception);
        }
    }

    private static async Task<(string Sha256, long ReceivedBytes)> DownloadToFileAsync(
        ReleaseAsset asset,
        string partialPath,
        IProgress<UpdateDownloadProgress> progress,
        CancellationToken cancellationToken)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stall.CancelAfter(StallTimeout);
        try
        {
            using var response = await Http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, stall.Token);
            if (!response.IsSuccessStatusCode)
            {
                throw new UpdateFailureException(UpdateProblem.DownloadFailed, $"HTTP {(int)response.StatusCode}");
            }

            var totalBytes = response.Content.Headers.ContentLength ?? (asset.Size > 0 ? asset.Size : null);
            if (totalBytes > MaxInstallerBytes)
            {
                throw new UpdateFailureException(UpdateProblem.DownloadFailed);
            }

            await using var source = await response.Content.ReadAsStreamAsync(stall.Token);
            await using var target = new FileStream(
                partialPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                BufferSize,
                FileOptions.Asynchronous);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            var buffer = new byte[BufferSize];
            long received = 0;
            var sinceReport = Stopwatch.StartNew();
            progress.Report(new UpdateDownloadProgress(0, totalBytes, IsVerifying: false));
            while (true)
            {
                var read = await source.ReadAsync(buffer, stall.Token);
                if (read == 0)
                {
                    break;
                }

                stall.CancelAfter(StallTimeout);
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                hash.AppendData(buffer, 0, read);
                received += read;
                if (received > MaxInstallerBytes)
                {
                    throw new UpdateFailureException(UpdateProblem.DownloadFailed);
                }

                if (sinceReport.Elapsed >= ProgressInterval)
                {
                    progress.Report(new UpdateDownloadProgress(received, totalBytes, IsVerifying: false));
                    sinceReport.Restart();
                }
            }

            progress.Report(new UpdateDownloadProgress(received, totalBytes, IsVerifying: false));
            if ((totalBytes is long expectedLength && received != expectedLength) || received == 0)
            {
                throw new UpdateFailureException(UpdateProblem.DownloadFailed);
            }

            return (Convert.ToHexStringLower(hash.GetHashAndReset()), received);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateFailureException(UpdateProblem.DownloadStalled);
        }
        catch (HttpRequestException exception)
        {
            throw new UpdateFailureException(UpdateProblem.DownloadFailed, exception.Message, exception);
        }
        catch (IOException exception)
        {
            throw new UpdateFailureException(UpdateProblem.DownloadFailed, exception.Message, exception);
        }
    }

    private static HttpClient CreateClient()
    {
        // Proxy stays at the default, which follows the system proxy settings.
        var client = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        client.DefaultRequestHeaders.UserAgent.Add(ReleaseUpdateService.UserAgent);
        return client;
    }
}
