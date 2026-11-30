namespace Ocria.NET;

/// <summary>
/// Per-document input and parsing options supplied to <see cref="IOcriaParser.ParseAsync"/>.
/// </summary>
public sealed record DocumentInputOptions
{
    /// <summary>
    /// Gets a default instance with standard format auto-detection and layout/table extraction enabled.
    /// </summary>
    public static DocumentInputOptions Default { get; } = new();

    /// <summary>
    /// Gets the declared input format, or <see cref="DocumentInputFormat.Auto"/> to detect from stream headers.
    /// </summary>
    public DocumentInputFormat Format { get; init; } = DocumentInputFormat.Auto;

    /// <summary>
    /// Gets an optional file name hint (never trusted over stream signature validation and never executed).
    /// </summary>
    public string? FileNameHint { get; init; }

    /// <summary>
    /// Gets an optional 1-based inclusive start page for multi-page documents.
    /// </summary>
    public int? StartPage { get; init; }

    /// <summary>
    /// Gets an optional 1-based inclusive end page for multi-page documents.
    /// </summary>
    public int? EndPage { get; init; }

    /// <summary>
    /// Gets the policy controlling native PDF text extraction versus OCR rasterization.
    /// </summary>
    public PdfTextExtractionMode PdfTextMode { get; init; } = PdfTextExtractionMode.Auto;

    /// <summary>
    /// Gets a value indicating whether layout block grouping should be produced where supported.
    /// </summary>
    public bool EnableLayoutAnalysis { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether table structure detection and cell extraction should run where supported.
    /// </summary>
    public bool EnableTableExtraction { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether raw unnormalized OCR text should be preserved alongside normalized text.
    /// </summary>
    public bool PreserveRawText { get; init; } = true;

    /// <summary>
    /// Gets optional per-document resource limit overrides.
    /// </summary>
    public OcriaResourceLimits? ResourceLimitsOverride { get; init; }

    /// <summary>
    /// Validates per-document options and throws a typed <see cref="OcriaException"/> on invalid configuration.
    /// </summary>
    /// <exception cref="OcriaException">
    /// Thrown with <see cref="OcriaErrorCode.InvalidOptions"/> when any option is out of range or inconsistent.
    /// </exception>
    public void Validate()
    {
        if (!Enum.IsDefined(Format))
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "Format specifies an unrecognized DocumentInputFormat value.");
        }

        if (!Enum.IsDefined(PdfTextMode))
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "PdfTextMode specifies an unrecognized PdfTextExtractionMode value.");
        }

        if (StartPage is <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "StartPage must be greater than or equal to 1.");
        }

        if (EndPage is <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "EndPage must be greater than or equal to 1.");
        }

        if (StartPage.HasValue && EndPage.HasValue && EndPage.Value < StartPage.Value)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "EndPage must be greater than or equal to StartPage.");
        }

        ResourceLimitsOverride?.Validate();
    }
}
