namespace Ocria.NET;

/// <summary>
/// Well-known version identifiers for the SDK-owned document JSON result schema.
/// </summary>
public static class OcriaSchemaVersions
{
    /// <summary>
    /// Frozen version 1.0.0 identifier for the SDK-owned document JSON result schema.
    /// </summary>
    public const string V1 = "1.0.0";

    /// <summary>
    /// Current default schema version emitted by <see cref="DocumentParseResult"/>.
    /// </summary>
    public const string Current = V1;

    /// <summary>
    /// Legacy provisional schema version identifier used prior to the v1.0.0 schema freeze.
    /// </summary>
    public const string CurrentDraft = "0.1.0-draft";
}

/// <summary>
/// Represents the parsed text, geometry, layout blocks, and tables for a single document page.
/// </summary>
public sealed record PageResult
{
    /// <summary>
    /// Gets the zero-based page index within the parsed document.
    /// </summary>
    public required int PageIndex { get; init; }

    /// <summary>
    /// Gets the one-based page number corresponding to <see cref="PageIndex"/>.
    /// </summary>
    public int PageNumber => PageIndex + 1;

    /// <summary>
    /// Gets the physical or raster dimensions of the page.
    /// </summary>
    public required PageDimensions Dimensions { get; init; }

    /// <summary>
    /// Gets the coordinate system in which all bounding boxes on this page are defined.
    /// </summary>
    public required CoordinateSpace CoordinateSpace { get; init; }

    /// <summary>
    /// Gets how text on this page was obtained (OCR, native PDF text, or hybrid).
    /// </summary>
    public required PageContentSource ContentSource { get; init; }

    /// <summary>
    /// Gets the raw unnormalized text for this page.
    /// </summary>
    public required string RawText { get; init; }

    /// <summary>
    /// Gets the normalized text representation for this page.
    /// </summary>
    public required string NormalizedText { get; init; }

    /// <summary>
    /// Gets the ordered list of recognized or extracted text items on this page.
    /// </summary>
    public required IReadOnlyList<TextItem> TextItems { get; init; }

    /// <summary>
    /// Gets the detected layout blocks on this page, an empty list when layout analysis ran and found none,
    /// or <see langword="null"/> when layout analysis was disabled or unavailable.
    /// </summary>
    public IReadOnlyList<LayoutBlock>? Blocks { get; init; }

    /// <summary>
    /// Gets the detected tables on this page, an empty list when table extraction ran and found none,
    /// or <see langword="null"/> when table extraction was disabled or unavailable.
    /// </summary>
    public IReadOnlyList<TableResult>? Tables { get; init; }
}

/// <summary>
/// Immutable result returned by <see cref="IOcriaParser.ParseAsync"/>.
/// </summary>
public sealed record DocumentParseResult
{
    /// <summary>
    /// Gets a stable identifier for this parsed document result.
    /// </summary>
    public required string DocumentId { get; init; }

    /// <summary>
    /// Gets the lowercase SHA-256 hex digest of the raw input document bytes.
    /// </summary>
    public required string ContentSha256 { get; init; }

    /// <summary>
    /// Gets the SDK-owned document result schema version.
    /// </summary>
    public string SchemaVersion { get; init; } = OcriaSchemaVersions.Current;

    /// <summary>
    /// Gets the total number of pages included in <see cref="Pages"/>.
    /// </summary>
    public int PageCount => Pages.Count;

    /// <summary>
    /// Gets the ordered read-only collection of parsed pages.
    /// </summary>
    public required IReadOnlyList<PageResult> Pages { get; init; }

    /// <summary>
    /// Gets the full raw text across all parsed pages.
    /// </summary>
    public required string RawText { get; init; }

    /// <summary>
    /// Gets the full normalized text across all parsed pages.
    /// </summary>
    public required string NormalizedText { get; init; }

    /// <summary>
    /// Gets any non-fatal diagnostics collected while parsing the document.
    /// </summary>
    public required IReadOnlyList<ParseDiagnostic> Diagnostics { get; init; }

    /// <summary>
    /// Gets provenance metadata describing the model and runtime used, or <see langword="null"/> if unavailable
    /// (for example, when pure native PDF text extraction was used without invoking ONNX models).
    /// </summary>
    public ModelProvenance? Provenance { get; init; }
}
