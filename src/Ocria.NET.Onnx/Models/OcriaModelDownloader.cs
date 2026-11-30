using System.Security.Cryptography;
using Ocria.NET.Models;

namespace Ocria.NET.Onnx.Models;

/// <summary>
/// Reports progress during explicit OCRia-nano-1 model acquisition.
/// </summary>
public sealed record OcriaModelDownloadProgress
{
    /// <summary>
    /// Gets the artifact file name currently being processed.
    /// </summary>
    public required string FileName { get; init; }

    /// <summary>
    /// Gets the one-based index of the current artifact.
    /// </summary>
    public required int ArtifactIndex { get; init; }

    /// <summary>
    /// Gets the total number of artifacts scheduled for acquisition.
    /// </summary>
    public required int TotalArtifacts { get; init; }

    /// <summary>
    /// Gets a value indicating whether an already-verified local file was reused.
    /// </summary>
    public required bool SkippedExisting { get; init; }
}

/// <summary>
/// Explicit, opt-in model acquisition client that downloads pinned OCRia-nano-1 artifacts and verifies exact byte sizes and SHA-256 checksums.
/// </summary>
public sealed class OcriaModelDownloader : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;

    /// <summary>
    /// Initializes a new <see cref="OcriaModelDownloader"/> with an internally managed <see cref="HttpClient"/>.
    /// </summary>
    public OcriaModelDownloader()
        : this(CreateDefaultHttpClient(), ownsHttpClient: true)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="OcriaModelDownloader"/> using a caller-supplied <see cref="HttpClient"/>.
    /// </summary>
    /// <param name="httpClient">Configured HTTP client used for artifact downloads.</param>
    public OcriaModelDownloader(HttpClient httpClient)
        : this(httpClient ?? throw new ArgumentNullException(nameof(httpClient)), ownsHttpClient: false)
    {
    }

    private OcriaModelDownloader(HttpClient httpClient, bool ownsHttpClient)
    {
        _httpClient = httpClient;
        _ownsHttpClient = ownsHttpClient;
    }

    /// <summary>
    /// Explicitly downloads and SHA-256 verifies all required (and optionally non-required) artifacts declared in <paramref name="manifest"/>,
    /// then writes <see cref="OcriaRuntimeOptions.DefaultManifestFileName"/> into <paramref name="destinationDirectory"/>.
    /// </summary>
    /// <param name="destinationDirectory">Local target directory where verified artifacts will be written.</param>
    /// <param name="manifest">Optional manifest to acquire; defaults to <see cref="OcriaNano1PinnedManifest.CreateDefault"/>.</param>
    /// <param name="includeOptionalArtifacts">When <see langword="true"/>, optional artifacts such as <c>tablenet.bin</c> are also downloaded.</param>
    /// <param name="progress">Optional progress callback.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The resolved and verified <see cref="ResolvedModelArtifacts"/>.</returns>
    public async Task<ResolvedModelArtifacts> DownloadAsync(
        string destinationDirectory,
        OcriaModelManifest? manifest = null,
        bool includeOptionalArtifacts = false,
        IProgress<OcriaModelDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);

        var targetManifest = manifest ?? OcriaNano1PinnedManifest.CreateDefault();
        targetManifest.Validate();

        var fullDirectory = Path.GetFullPath(destinationDirectory);
        Directory.CreateDirectory(fullDirectory);

        var artifactsToFetch = targetManifest.Artifacts
            .Where(a => a.Required || includeOptionalArtifacts)
            .ToArray();

        var baseUrl = targetManifest.BaseDownloadUrl.TrimEnd('/');

        for (var i = 0; i < artifactsToFetch.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var artifact = artifactsToFetch[i];
            var targetPath = Path.Combine(fullDirectory, artifact.FileName);

            if (await IsExistingFileValidAsync(targetPath, artifact, cancellationToken).ConfigureAwait(false))
            {
                progress?.Report(new OcriaModelDownloadProgress
                {
                    FileName = artifact.FileName,
                    ArtifactIndex = i + 1,
                    TotalArtifacts = artifactsToFetch.Length,
                    SkippedExisting = true
                });
                continue;
            }

            var downloadUri = new Uri($"{baseUrl}/{Uri.EscapeDataString(artifact.FileName)}", UriKind.Absolute);
            await DownloadAndVerifyArtifactAsync(downloadUri, targetPath, artifact, cancellationToken).ConfigureAwait(false);

            progress?.Report(new OcriaModelDownloadProgress
            {
                FileName = artifact.FileName,
                ArtifactIndex = i + 1,
                TotalArtifacts = artifactsToFetch.Length,
                SkippedExisting = false
            });
        }

        var manifestPath = Path.Combine(fullDirectory, OcriaRuntimeOptions.DefaultManifestFileName);
        await File.WriteAllTextAsync(manifestPath, targetManifest.ToJson(), cancellationToken).ConfigureAwait(false);

        var resolved = ModelDirectoryResolver.ResolveWithManifest(fullDirectory, targetManifest);
        _ = await ArtifactIntegrityVerifier.VerifyAllAsync(resolved, cancellationToken).ConfigureAwait(false);
        return resolved;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }

    private async Task DownloadAndVerifyArtifactAsync(
        Uri sourceUri,
        string targetPath,
        OcriaModelArtifactDescriptor descriptor,
        CancellationToken cancellationToken)
    {
        var tempPath = $"{targetPath}.{Guid.NewGuid():N}.part";
        try
        {
            using var response = await _httpClient.GetAsync(
                sourceUri,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                throw new OcriaException(
                    OcriaErrorCode.ModelArtifactMissing,
                    $"Failed to download OCRia artifact '{descriptor.FileName}': HTTP {(int)response.StatusCode}.");
            }

            if (response.Content.Headers.ContentLength is { } contentLength && contentLength != descriptor.SizeBytes)
            {
                throw new OcriaException(
                    OcriaErrorCode.ModelArtifactIntegrityFailed,
                    $"Remote Content-Length for '{descriptor.FileName}' was {contentLength} bytes, expected {descriptor.SizeBytes} bytes.");
            }

            await using var remoteStream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            long totalRead = 0;
            var buffer = new byte[81920];

            await using (var fileStream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true))
            {
                while (true)
                {
                    var bytesRead = await remoteStream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
                    if (bytesRead == 0)
                    {
                        break;
                    }

                    totalRead += bytesRead;
                    if (totalRead > descriptor.SizeBytes)
                    {
                        throw new OcriaException(
                            OcriaErrorCode.ModelArtifactIntegrityFailed,
                            $"Downloaded stream for '{descriptor.FileName}' exceeded expected size of {descriptor.SizeBytes} bytes.");
                    }

                    hasher.AppendData(buffer, 0, bytesRead);
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken).ConfigureAwait(false);
                }

                await fileStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            if (totalRead != descriptor.SizeBytes)
            {
                throw new OcriaException(
                    OcriaErrorCode.ModelArtifactIntegrityFailed,
                    $"Downloaded stream for '{descriptor.FileName}' was {totalRead} bytes, expected {descriptor.SizeBytes} bytes.");
            }

            var actualSha256 = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
            if (!string.Equals(actualSha256, descriptor.Sha256, StringComparison.Ordinal))
            {
                throw new OcriaException(
                    OcriaErrorCode.ModelArtifactIntegrityFailed,
                    $"Downloaded artifact '{descriptor.FileName}' failed SHA-256 verification.");
            }

            File.Move(tempPath, targetPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (IOException)
                {
                    // Best-effort cleanup of incomplete temporary artifact.
                }
            }
        }
    }

    private static async Task<bool> IsExistingFileValidAsync(
        string filePath,
        OcriaModelArtifactDescriptor descriptor,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(filePath))
        {
            return false;
        }

        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length != descriptor.SizeBytes)
        {
            return false;
        }

        var actual = await ArtifactIntegrityVerifier.ComputeFileSha256Async(filePath, cancellationToken).ConfigureAwait(false);
        return string.Equals(actual, descriptor.Sha256, StringComparison.Ordinal);
    }

    private static HttpClient CreateDefaultHttpClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromMinutes(10)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Ocria.NET/0.1.0");
        return client;
    }
}
