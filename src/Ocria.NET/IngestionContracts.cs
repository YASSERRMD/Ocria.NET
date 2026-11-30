namespace Ocria.NET;

/// <summary>
/// Represents a single ingested document page normalized for native text passthrough or OCRia-nano-1 inference.
/// </summary>
public sealed record OcriaIngestedPage
{
    /// <summary>
    /// Gets the zero-based page index within the source document.
    /// </summary>
    public required int PageIndex { get; init; }

    /// <summary>
    /// Gets the page dimensions in declared coordinate units.
    /// </summary>
    public required PageDimensions Dimensions { get; init; }

    /// <summary>
    /// Gets the coordinate space metadata for this page.
    /// </summary>
    public required CoordinateSpace CoordinateSpace { get; init; }

    /// <summary>
    /// Gets a value indicating whether this page requires OCRia ONNX inference (<see langword="true"/>)
    /// or uses extracted native PDF text (<see langword="false"/>).
    /// </summary>
    public required bool RequiresOcr { get; init; }

    /// <summary>
    /// Gets the interleaved RGB24 pixel buffer when <see cref="RequiresOcr"/> is <see langword="true"/>,
    /// or <see langword="null"/> for native-text PDF pages.
    /// </summary>
    public byte[]? Rgb24Bytes { get; init; }

    /// <summary>
    /// Gets the raster pixel width when <see cref="RequiresOcr"/> is <see langword="true"/>.
    /// </summary>
    public int PixelWidth { get; init; }

    /// <summary>
    /// Gets the raster pixel height when <see cref="RequiresOcr"/> is <see langword="true"/>.
    /// </summary>
    public int PixelHeight { get; init; }

    /// <summary>
    /// Gets the native PDF text items when <see cref="RequiresOcr"/> is <see langword="false"/>.
    /// </summary>
    public IReadOnlyList<TextItem>? NativeTextItems { get; init; }

    /// <summary>
    /// Gets the raw native page text when <see cref="RequiresOcr"/> is <see langword="false"/>.
    /// </summary>
    public string? NativeRawText { get; init; }

    /// <summary>
    /// Gets the whitespace-normalized native page text when <see cref="RequiresOcr"/> is <see langword="false"/>.
    /// </summary>
    public string? NativeNormalizedText { get; init; }
}

/// <summary>
/// Represents a validated and ingested document passed from document ingestion to the OCRia parsing pipeline.
/// </summary>
public sealed record OcriaIngestedDocument
{
    /// <summary>
    /// Gets the concrete detected input format.
    /// </summary>
    public required DocumentInputFormat Format { get; init; }

    /// <summary>
    /// Gets the lowercase SHA-256 hex digest of the raw document stream.
    /// </summary>
    public required string ContentSha256 { get; init; }

    /// <summary>
    /// Gets the total page count of the source document prior to page-range filtering.
    /// </summary>
    public required int SourcePageCount { get; init; }

    /// <summary>
    /// Gets the ordered list of ingested pages matching the requested range.
    /// </summary>
    public required IReadOnlyList<OcriaIngestedPage> Pages { get; init; }
}

/// <summary>
/// Abstraction that decodes and normalizes PDF and image streams for the OCRia parsing pipeline
/// while keeping document ingestion decoupled from ONNX inference.
/// </summary>
public interface IOcriaDocumentIngestor
{
    /// <summary>
    /// Reads, validates, and ingests a PDF or image stream under the effective resource limits.
    /// </summary>
    /// <param name="input">Readable input document stream.</param>
    /// <param name="options">Per-document parsing options.</param>
    /// <param name="cancellationToken">Token used to cancel ingestion.</param>
    /// <returns>The normalized <see cref="OcriaIngestedDocument"/>.</returns>
    Task<OcriaIngestedDocument> IngestDocumentAsync(
        Stream input,
        DocumentInputOptions options,
        CancellationToken cancellationToken = default);
}
