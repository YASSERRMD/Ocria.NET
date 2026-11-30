using System.Security.Cryptography;

namespace Ocria.NET.Documents;

/// <summary>
/// Holds bounded raw document bytes and their lowercase SHA-256 content digest.
/// </summary>
public sealed record BoundedDocumentBuffer
{
    /// <summary>
    /// Gets the raw document bytes read within configured limits.
    /// </summary>
    public required ReadOnlyMemory<byte> Bytes { get; init; }

    /// <summary>
    /// Gets the lowercase 64-character SHA-256 hex digest of <see cref="Bytes"/>.
    /// </summary>
    public required string ContentSha256 { get; init; }

    /// <summary>
    /// Gets the length of the document in bytes.
    /// </summary>
    public int Length => Bytes.Length;
}

/// <summary>
/// Reads untrusted input streams under an explicit maximum byte ceiling and computes SHA-256 incrementally.
/// </summary>
public static class BoundedStreamReader
{
    /// <summary>
    /// Reads <paramref name="input"/> up to <paramref name="maxBytes"/> bytes, failing closed on empty or oversized streams.
    /// </summary>
    /// <param name="input">Readable input stream.</param>
    /// <param name="maxBytes">Strict maximum byte limit (must be positive and fit within array bounds).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="BoundedDocumentBuffer"/> containing the read bytes and SHA-256 digest.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="input"/> is <see langword="null"/>.</exception>
    /// <exception cref="OcriaException">
    /// Thrown with <see cref="OcriaErrorCode.InvalidOptions"/>, <see cref="OcriaErrorCode.InputLimitExceeded"/>,
    /// or <see cref="OcriaErrorCode.CorruptDocument"/>.
    /// </exception>
    public static async Task<BoundedDocumentBuffer> ReadAsync(
        Stream input,
        long maxBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);

        if (!input.CanRead)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "Input stream must be readable.");
        }

        if (maxBytes <= 0 || maxBytes > int.MaxValue - 1)
        {
            throw new OcriaException(
                OcriaErrorCode.InvalidOptions,
                "MaxInputBytes must be between 1 and 2,147,483,646 bytes.");
        }

        if (input.CanSeek)
        {
            var remaining = input.Length - input.Position;
            if (remaining > maxBytes)
            {
                throw new OcriaException(
                    OcriaErrorCode.InputLimitExceeded,
                    $"Input stream length ({remaining} bytes) exceeds MaxInputBytes ({maxBytes} bytes).");
            }
        }

        using var memory = new MemoryStream(input.CanSeek
            ? (int)Math.Min(Math.Max(0L, input.Length - input.Position), Math.Min(maxBytes, 1024L * 1024L))
            : 8192);
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        var buffer = new byte[Math.Min(81920, (int)Math.Min(maxBytes + 1, 81920))];
        long totalRead = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var toRead = (int)Math.Min(buffer.Length, (maxBytes - totalRead) + 1);
            var read = await input.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
            if (totalRead > maxBytes)
            {
                throw new OcriaException(
                    OcriaErrorCode.InputLimitExceeded,
                    $"Input stream exceeded MaxInputBytes ({maxBytes} bytes).");
            }

            hasher.AppendData(buffer, 0, read);
            memory.Write(buffer, 0, read);
        }

        if (totalRead == 0)
        {
            throw new OcriaException(OcriaErrorCode.CorruptDocument, "Input stream is empty.");
        }

        var sha256 = Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
        return new BoundedDocumentBuffer
        {
            Bytes = memory.ToArray(),
            ContentSha256 = sha256
        };
    }
}
