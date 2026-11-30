namespace Ocria.NET.Models;

/// <summary>
/// Describes a single pinned model weight, dictionary, or metadata file in an <see cref="OcriaModelManifest"/>.
/// </summary>
public sealed record OcriaModelArtifactDescriptor
{
    /// <summary>
    /// Gets the relative file name inside the local model directory (must not contain path separators or traversal segments).
    /// </summary>
    public required string FileName { get; init; }

    /// <summary>
    /// Gets the functional role of this artifact.
    /// </summary>
    public required OcriaModelArtifactRole Role { get; init; }

    /// <summary>
    /// Gets the exact expected size in bytes.
    /// </summary>
    public required long SizeBytes { get; init; }

    /// <summary>
    /// Gets the expected lowercase 64-character SHA-256 hex digest.
    /// </summary>
    public required string Sha256 { get; init; }

    /// <summary>
    /// Gets a value indicating whether this artifact is mandatory for ONNX Runtime inference.
    /// </summary>
    public bool Required { get; init; } = true;

    /// <summary>
    /// Gets the optional expected dictionary entry count for recognizer charset JSON files.
    /// </summary>
    public int? DictionaryEntries { get; init; }
}
