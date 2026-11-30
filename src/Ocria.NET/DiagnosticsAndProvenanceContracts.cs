namespace Ocria.NET;

/// <summary>
/// Severity level for non-fatal parse diagnostics.
/// </summary>
public enum DiagnosticSeverity
{
    /// <summary>
    /// Informational diagnostic message.
    /// </summary>
    Information = 0,

    /// <summary>
    /// Warning indicating a degraded or unsupported feature without failing the entire document.
    /// </summary>
    Warning = 1,

    /// <summary>
    /// Error-level diagnostic associated with a page or stage failure.
    /// </summary>
    Error = 2
}

/// <summary>
/// Structured diagnostic entry emitted during document parsing without leaking raw document contents.
/// </summary>
public sealed record ParseDiagnostic
{
    /// <summary>
    /// Gets the structured error or diagnostic code.
    /// </summary>
    public required OcriaErrorCode Code { get; init; }

    /// <summary>
    /// Gets the diagnostic severity level.
    /// </summary>
    public required DiagnosticSeverity Severity { get; init; }

    /// <summary>
    /// Gets a non-sensitive human-readable diagnostic message.
    /// </summary>
    public required string Message { get; init; }

    /// <summary>
    /// Gets the optional zero-based page index associated with this diagnostic, or <see langword="null"/> for document-level events.
    /// </summary>
    public int? PageIndex { get; init; }
}

/// <summary>
/// Records the model revision, manifest, and runtime metadata that produced a <see cref="DocumentParseResult"/>.
/// </summary>
public sealed record ModelProvenance
{
    /// <summary>
    /// Gets the model identifier (for example, <c>llamaindex/OCRia-nano-1</c>).
    /// </summary>
    public required string ModelName { get; init; }

    /// <summary>
    /// Gets the pinned upstream model revision or commit SHA, or <see langword="null"/> if unavailable.
    /// </summary>
    public string? ModelRevision { get; init; }

    /// <summary>
    /// Gets the manifest schema version used to load the model artifacts, or <see langword="null"/> if unavailable.
    /// </summary>
    public string? ManifestVersion { get; init; }

    /// <summary>
    /// Gets the inference runtime name (for example, <c>ONNX Runtime</c>).
    /// </summary>
    public required string RuntimeName { get; init; }

    /// <summary>
    /// Gets the inference runtime version string, or <see langword="null"/> if unavailable.
    /// </summary>
    public string? RuntimeVersion { get; init; }

    /// <summary>
    /// Gets an optional read-only map of logical artifact file names to lowercase SHA-256 hex digests,
    /// or <see langword="null"/> when artifact verification metadata is unavailable.
    /// </summary>
    public IReadOnlyDictionary<string, string>? ArtifactSha256Digests { get; init; }
}
