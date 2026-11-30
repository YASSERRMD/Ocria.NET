namespace Ocria.NET;

/// <summary>
/// Base exception type thrown by Ocria.NET when parsing, validation, or model lifecycle operations fail.
/// </summary>
public class OcriaException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaException"/> class.
    /// </summary>
    public OcriaException()
        : this(OcriaErrorCode.Unknown, "An Ocria.NET error occurred.")
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaException"/> class with a message.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    public OcriaException(string message)
        : this(OcriaErrorCode.Unknown, message)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaException"/> class with a message and inner exception.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    /// <param name="innerException">The underlying exception, if any.</param>
    public OcriaException(string message, Exception? innerException)
        : this(OcriaErrorCode.Unknown, message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaException"/> class with a structured error code.
    /// </summary>
    /// <param name="errorCode">The structured Ocria error code.</param>
    /// <param name="message">A non-sensitive error description.</param>
    /// <param name="innerException">The underlying exception, if any.</param>
    public OcriaException(OcriaErrorCode errorCode, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
    }

    /// <summary>
    /// Gets the structured error code classifying this failure.
    /// </summary>
    public OcriaErrorCode ErrorCode { get; }
}

/// <summary>
/// Exception thrown when a required local OCRia model artifact or dictionary file is missing.
/// </summary>
public sealed class OcriaMissingArtifactException : OcriaException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaMissingArtifactException"/> class.
    /// </summary>
    public OcriaMissingArtifactException()
        : this("A required OCRia model artifact is missing.", artifactName: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaMissingArtifactException"/> class with a message.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    public OcriaMissingArtifactException(string message)
        : this(message, artifactName: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaMissingArtifactException"/> class with a message and inner exception.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    /// <param name="innerException">The underlying exception, if any.</param>
    public OcriaMissingArtifactException(string message, Exception? innerException)
        : base(OcriaErrorCode.ModelArtifactMissing, message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaMissingArtifactException"/> class with artifact metadata.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    /// <param name="artifactName">The logical file name of the missing artifact, if known.</param>
    /// <param name="innerException">The underlying exception, if any.</param>
    public OcriaMissingArtifactException(string message, string? artifactName, Exception? innerException = null)
        : base(OcriaErrorCode.ModelArtifactMissing, message, innerException)
    {
        ArtifactName = artifactName;
    }

    /// <summary>
    /// Gets the logical name of the missing artifact, if available.
    /// </summary>
    public string? ArtifactName { get; }
}

/// <summary>
/// Exception thrown when a local model manifest does not match supported schema or model versions.
/// </summary>
public sealed class OcriaIncompatibleManifestException : OcriaException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaIncompatibleManifestException"/> class.
    /// </summary>
    public OcriaIncompatibleManifestException()
        : this("The OCRia model manifest is incompatible with this SDK version.", manifestVersion: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaIncompatibleManifestException"/> class with a message.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    public OcriaIncompatibleManifestException(string message)
        : this(message, manifestVersion: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaIncompatibleManifestException"/> class with a message and inner exception.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    /// <param name="innerException">The underlying exception, if any.</param>
    public OcriaIncompatibleManifestException(string message, Exception? innerException)
        : base(OcriaErrorCode.IncompatibleModelManifest, message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaIncompatibleManifestException"/> class with manifest version details.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    /// <param name="manifestVersion">The incompatible manifest version encountered, if known.</param>
    /// <param name="innerException">The underlying exception, if any.</param>
    public OcriaIncompatibleManifestException(string message, string? manifestVersion, Exception? innerException = null)
        : base(OcriaErrorCode.IncompatibleModelManifest, message, innerException)
    {
        ManifestVersion = manifestVersion;
    }

    /// <summary>
    /// Gets the manifest version encountered, if available.
    /// </summary>
    public string? ManifestVersion { get; }
}

/// <summary>
/// Exception thrown when an input document format is unsupported or cannot be safely identified.
/// </summary>
public sealed class OcriaUnsupportedFormatException : OcriaException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaUnsupportedFormatException"/> class.
    /// </summary>
    public OcriaUnsupportedFormatException()
        : this("The provided document format is not supported.", detectedFormat: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaUnsupportedFormatException"/> class with a message.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    public OcriaUnsupportedFormatException(string message)
        : this(message, detectedFormat: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaUnsupportedFormatException"/> class with a message and inner exception.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    /// <param name="innerException">The underlying exception, if any.</param>
    public OcriaUnsupportedFormatException(string message, Exception? innerException)
        : base(OcriaErrorCode.UnsupportedFormat, message, innerException)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OcriaUnsupportedFormatException"/> class with format details.
    /// </summary>
    /// <param name="message">A non-sensitive error description.</param>
    /// <param name="detectedFormat">The media type or format label encountered, if any.</param>
    /// <param name="innerException">The underlying exception, if any.</param>
    public OcriaUnsupportedFormatException(string message, string? detectedFormat, Exception? innerException = null)
        : base(OcriaErrorCode.UnsupportedFormat, message, innerException)
    {
        DetectedFormat = detectedFormat;
    }

    /// <summary>
    /// Gets the unsupported format label or media type, if available.
    /// </summary>
    public string? DetectedFormat { get; }
}
