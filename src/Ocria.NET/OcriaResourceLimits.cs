namespace Ocria.NET;

/// <summary>
/// Defines safety bounds applied when reading and parsing untrusted documents.
/// </summary>
public sealed record OcriaResourceLimits
{
    /// <summary>
    /// Default maximum input size in bytes (50 MiB).
    /// </summary>
    public const long DefaultMaxInputBytes = 50L * 1024L * 1024L;

    /// <summary>
    /// Default maximum number of pages processed per document.
    /// </summary>
    public const int DefaultMaxPageCount = 200;

    /// <summary>
    /// Default maximum pixel count per decoded or rasterized page image (40 megapixels).
    /// </summary>
    public const long DefaultMaxImagePixels = 40_000_000L;

    /// <summary>
    /// Default maximum wall-clock duration allowed for parsing a single document (2 minutes).
    /// </summary>
    public static readonly TimeSpan DefaultPerDocumentTimeout = TimeSpan.FromMinutes(2);

    /// <summary>
    /// Gets the default resource limits instance.
    /// </summary>
    public static OcriaResourceLimits Default { get; } = new();

    /// <summary>
    /// Gets the maximum allowed input stream size in bytes.
    /// </summary>
    public long MaxInputBytes { get; init; } = DefaultMaxInputBytes;

    /// <summary>
    /// Gets the maximum allowed number of pages in a single document.
    /// </summary>
    public int MaxPageCount { get; init; } = DefaultMaxPageCount;

    /// <summary>
    /// Gets the maximum allowed total pixels (width multiplied by height) for a single page image.
    /// </summary>
    public long MaxImagePixels { get; init; } = DefaultMaxImagePixels;

    /// <summary>
    /// Gets the maximum wall-clock duration permitted for a single document parse operation.
    /// </summary>
    public TimeSpan PerDocumentTimeout { get; init; } = DefaultPerDocumentTimeout;

    /// <summary>
    /// Gets the maximum number of concurrent document parse operations permitted by a shared runtime instance.
    /// </summary>
    public int MaxConcurrentDocuments { get; init; } = 1;

    /// <summary>
    /// Validates all configured bounds and throws a typed <see cref="OcriaException"/> on invalid values.
    /// </summary>
    /// <exception cref="OcriaException">
    /// Thrown with <see cref="OcriaErrorCode.InvalidOptions"/> when any limit is non-positive.
    /// </exception>
    public void Validate()
    {
        if (MaxInputBytes <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "MaxInputBytes must be greater than zero.");
        }

        if (MaxPageCount <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "MaxPageCount must be greater than zero.");
        }

        if (MaxImagePixels <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "MaxImagePixels must be greater than zero.");
        }

        if (PerDocumentTimeout <= TimeSpan.Zero)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "PerDocumentTimeout must be greater than zero.");
        }

        if (MaxConcurrentDocuments <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "MaxConcurrentDocuments must be greater than zero.");
        }
    }
}
