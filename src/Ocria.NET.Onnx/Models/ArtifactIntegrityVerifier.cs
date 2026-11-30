using System.Security.Cryptography;
using Ocria.NET.Models;

namespace Ocria.NET.Onnx.Models;

/// <summary>
/// Verifies exact file sizes and SHA-256 digests of local OCRia-nano-1 model artifacts against a pinned manifest.
/// </summary>
public static class ArtifactIntegrityVerifier
{
    /// <summary>
    /// Computes the lowercase 64-character SHA-256 hex digest of a local file without loading the entire file into memory.
    /// </summary>
    /// <param name="filePath">Path to the file to hash.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The lowercase SHA-256 hex digest.</returns>
    public static async Task<string> ComputeFileSha256Async(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        await using var stream = new FileStream(
            filePath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            useAsync: true);

        var hashBytes = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    /// <summary>
    /// Verifies a single file against its expected <see cref="OcriaModelArtifactDescriptor"/> byte size and SHA-256 digest.
    /// </summary>
    /// <param name="filePath">Path to the local artifact file.</param>
    /// <param name="descriptor">Pinned artifact descriptor.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The verified lowercase SHA-256 hex digest.</returns>
    /// <exception cref="OcriaMissingArtifactException">Thrown when the file does not exist.</exception>
    /// <exception cref="OcriaException">
    /// Thrown with <see cref="OcriaErrorCode.ModelArtifactIntegrityFailed"/> when size or SHA-256 does not match.
    /// </exception>
    public static async Task<string> VerifyFileAsync(
        string filePath,
        OcriaModelArtifactDescriptor descriptor,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(descriptor);

        if (!File.Exists(filePath))
        {
            throw new OcriaMissingArtifactException(
                $"OCRia artifact '{descriptor.FileName}' was not found.",
                descriptor.FileName);
        }

        var fileInfo = new FileInfo(filePath);
        if (fileInfo.Length != descriptor.SizeBytes)
        {
            throw new OcriaException(
                OcriaErrorCode.ModelArtifactIntegrityFailed,
                $"OCRia artifact '{descriptor.FileName}' failed size verification: found {fileInfo.Length} bytes, expected {descriptor.SizeBytes} bytes.");
        }

        var actualSha256 = await ComputeFileSha256Async(filePath, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(actualSha256, descriptor.Sha256, StringComparison.Ordinal))
        {
            throw new OcriaException(
                OcriaErrorCode.ModelArtifactIntegrityFailed,
                $"OCRia artifact '{descriptor.FileName}' failed SHA-256 integrity verification.");
        }

        return actualSha256;
    }

    /// <summary>
    /// Verifies all present artifacts (and guarantees all required artifacts exist) in <paramref name="resolved"/>.
    /// </summary>
    /// <param name="resolved">Resolved local model artifacts.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A read-only map of logical artifact file names to verified lowercase SHA-256 digests.</returns>
    public static async Task<IReadOnlyDictionary<string, string>> VerifyAllAsync(
        ResolvedModelArtifacts resolved,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        resolved.Manifest.Validate();

        var verifiedDigests = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var descriptor in resolved.Manifest.Artifacts)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!resolved.ArtifactPaths.TryGetValue(descriptor.Role, out var path))
            {
                if (descriptor.Required)
                {
                    throw new OcriaMissingArtifactException(
                        $"Required OCRia model artifact '{descriptor.FileName}' is missing.",
                        descriptor.FileName);
                }

                continue;
            }

            var digest = await VerifyFileAsync(path, descriptor, cancellationToken).ConfigureAwait(false);
            verifiedDigests[descriptor.FileName] = digest;
        }

        return verifiedDigests;
    }
}
