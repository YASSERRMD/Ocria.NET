namespace Ocria.NET;

/// <summary>
/// Defines structured error codes returned by Ocria.NET exceptions and diagnostics.
/// </summary>
public enum OcriaErrorCode
{
    /// <summary>
    /// An unclassified or unexpected error occurred.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// One or more caller-supplied options failed validation.
    /// </summary>
    InvalidOptions = 1,

    /// <summary>
    /// The input format is unsupported or cannot be identified.
    /// </summary>
    UnsupportedFormat = 2,

    /// <summary>
    /// The input document is corrupt, truncated, or malformed.
    /// </summary>
    CorruptDocument = 3,

    /// <summary>
    /// The input exceeded a configured size, page, pixel, or time limit.
    /// </summary>
    InputLimitExceeded = 4,

    /// <summary>
    /// A required local OCRia model file or dictionary was not found.
    /// </summary>
    ModelArtifactMissing = 5,

    /// <summary>
    /// A local model artifact failed SHA-256 integrity verification.
    /// </summary>
    ModelArtifactIntegrityFailed = 6,

    /// <summary>
    /// The local model manifest is incompatible with this SDK version or runtime.
    /// </summary>
    IncompatibleModelManifest = 7,

    /// <summary>
    /// ONNX inference or post-processing failed for the input document.
    /// </summary>
    InferenceFailed = 8,

    /// <summary>
    /// The requested parsing operation was cancelled.
    /// </summary>
    OperationCancelled = 9,

    /// <summary>
    /// The requested feature or operation is not supported by the active model or platform.
    /// </summary>
    UnsupportedOperation = 10
}
