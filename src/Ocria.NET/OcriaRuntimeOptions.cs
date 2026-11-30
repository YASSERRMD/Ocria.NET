namespace Ocria.NET;

/// <summary>
/// Configures local OCRia-nano-1 model resolution, ONNX runtime threading, and global resource bounds.
/// </summary>
public sealed record OcriaRuntimeOptions
{
    /// <summary>
    /// Default manifest file name expected in the model directory.
    /// </summary>
    public const string DefaultManifestFileName = "ocria-manifest.json";

    /// <summary>
    /// Gets the local filesystem directory containing verified OCRia-nano-1 model artifacts and dictionaries.
    /// Models are never downloaded silently during construction or inference.
    /// </summary>
    public required string ModelDirectory { get; init; }

    /// <summary>
    /// Gets the manifest file name resolved inside <see cref="ModelDirectory"/>.
    /// </summary>
    public string ManifestFileName { get; init; } = DefaultManifestFileName;

    /// <summary>
    /// Gets a value indicating whether SHA-256 checksums from the pinned manifest must be verified before loading models.
    /// </summary>
    public bool VerifyArtifactHashes { get; init; } = true;

    /// <summary>
    /// Gets the optional ONNX intra-operator thread count. When <see langword="null"/>, the runtime selects a bounded default.
    /// </summary>
    public int? IntraOpNumThreads { get; init; }

    /// <summary>
    /// Gets the optional ONNX inter-operator thread count. Defaults to <c>1</c> to avoid thread over-subscription.
    /// </summary>
    public int? InterOpNumThreads { get; init; } = 1;

    /// <summary>
    /// Gets a value indicating whether deterministic CPU execution settings should be enabled where supported.
    /// </summary>
    public bool DeterministicCpuExecution { get; init; } = true;

    /// <summary>
    /// Gets the default resource limits enforced for documents parsed by this runtime.
    /// </summary>
    public OcriaResourceLimits ResourceLimits { get; init; } = OcriaResourceLimits.Default;

    /// <summary>
    /// Validates runtime configuration and throws a typed <see cref="OcriaException"/> when invalid.
    /// </summary>
    /// <exception cref="OcriaException">
    /// Thrown with <see cref="OcriaErrorCode.InvalidOptions"/> when any option is invalid.
    /// </exception>
    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ModelDirectory))
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "ModelDirectory must be a non-empty local path.");
        }

        if (string.IsNullOrWhiteSpace(ManifestFileName))
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "ManifestFileName must be non-empty.");
        }

        if (IntraOpNumThreads is <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "IntraOpNumThreads must be greater than zero when specified.");
        }

        if (InterOpNumThreads is <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "InterOpNumThreads must be greater than zero when specified.");
        }

        if (ResourceLimits is null)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "ResourceLimits must not be null.");
        }

        ResourceLimits.Validate();
    }
}
