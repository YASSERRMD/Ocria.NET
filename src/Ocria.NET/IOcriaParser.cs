namespace Ocria.NET;

/// <summary>
/// Parses supported PDF and image streams using a local OCRia-nano-1 pipeline.
/// </summary>
public interface IOcriaParser
{
    /// <summary>
    /// Parses the provided document stream and returns a structured, immutable document result.
    /// </summary>
    /// <param name="input">A readable stream containing a supported PDF or image document.</param>
    /// <param name="options">Per-document input and parsing options.</param>
    /// <param name="cancellationToken">Token used to cancel parsing before or during execution.</param>
    /// <returns>A task producing the parsed <see cref="DocumentParseResult"/>.</returns>
    /// <exception cref="ArgumentNullException">
    /// Thrown when <paramref name="input"/> or <paramref name="options"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="OcriaException">
    /// Thrown when input validation, format detection, model loading, or inference fails.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    /// Thrown when the operation is cancelled via <paramref name="cancellationToken"/>.
    /// </exception>
    Task<DocumentParseResult> ParseAsync(
        Stream input,
        DocumentInputOptions options,
        CancellationToken cancellationToken = default);
}
