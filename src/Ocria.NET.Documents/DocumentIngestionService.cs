namespace Ocria.NET.Documents;

/// <summary>
/// Represents a single ingested document page prepared for native extraction or OCRia ONNX inference.
/// </summary>
public sealed record IngestedPage
{
    /// <summary>
    /// Gets the zero-based page index within the source document.
    /// </summary>
    public required int PageIndex { get; init; }

    /// <summary>
    /// Gets the page dimensions in declared units.
    /// </summary>
    public required PageDimensions Dimensions { get; init; }

    /// <summary>
    /// Gets the coordinate space of this page.
    /// </summary>
    public required CoordinateSpace CoordinateSpace { get; init; }

    /// <summary>
    /// Gets the extraction strategy decided for this page.
    /// </summary>
    public required PageExtractionStrategy Strategy { get; init; }

    /// <summary>
    /// Gets the decoded or rasterized RGB24 image when <see cref="Strategy"/> is <see cref="PageExtractionStrategy.RequireOcr"/>,
    /// or <see langword="null"/> when native PDF text was selected without rasterization.
    /// </summary>
    public RasterImage? RasterImage { get; init; }

    /// <summary>
    /// Gets the native PDF text metadata when extracted from a PDF page, or <see langword="null"/> for image inputs.
    /// </summary>
    public NativePdfPageInfo? NativePdfPage { get; init; }
}

/// <summary>
/// Represents a validated, bounded, and ingested document ready for OCR or native result assembly.
/// </summary>
public sealed record IngestedDocument
{
    /// <summary>
    /// Gets the detected concrete format of the input document.
    /// </summary>
    public required DocumentInputFormat Format { get; init; }

    /// <summary>
    /// Gets the lowercase SHA-256 hex digest of the raw document stream.
    /// </summary>
    public required string ContentSha256 { get; init; }

    /// <summary>
    /// Gets the total page count of the source document before page-range slicing.
    /// </summary>
    public required int SourcePageCount { get; init; }

    /// <summary>
    /// Gets the ingested pages matching the requested page range.
    /// </summary>
    public required IReadOnlyList<IngestedPage> Pages { get; init; }
}

/// <summary>
/// Coordinates bounded stream reading, format validation, timeout/cancellation enforcement, and PDF/image ingestion.
/// </summary>
public sealed class DocumentIngestionService : IOcriaDocumentIngestor
{
    private readonly OcriaResourceLimits _defaultLimits;

    /// <summary>
    /// Initializes a new <see cref="DocumentIngestionService"/> with default resource bounds.
    /// </summary>
    /// <param name="defaultLimits">Default resource limits applied when not overridden per document.</param>
    public DocumentIngestionService(OcriaResourceLimits? defaultLimits = null)
    {
        _defaultLimits = defaultLimits ?? OcriaResourceLimits.Default;
        _defaultLimits.Validate();
    }

    /// <summary>
    /// Reads, validates, and ingests a PDF or image stream under strict size, page, pixel, and deadline limits.
    /// </summary>
    /// <param name="input">Readable input document stream.</param>
    /// <param name="options">Per-document options.</param>
    /// <param name="cancellationToken">Caller cancellation token.</param>
    /// <returns>The ingested document pages and metadata.</returns>
    public async Task<IngestedDocument> IngestAsync(
        Stream input,
        DocumentInputOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();

        var effectiveLimits = ResolveEffectiveLimits(_defaultLimits, options.ResourceLimitsOverride);

        using var timeoutCts = new CancellationTokenSource(effectiveLimits.PerDocumentTimeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
        var token = linkedCts.Token;

        try
        {
            var buffer = await BoundedStreamReader.ReadAsync(input, effectiveLimits.MaxInputBytes, token).ConfigureAwait(false);
            var format = DocumentFormatSniffer.DetectAndValidate(buffer.Bytes.Span, options.Format);

            return format == DocumentInputFormat.Pdf
                ? IngestPdf(buffer, options, effectiveLimits, token)
                : IngestImage(buffer, format, options, effectiveLimits, token);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new OcriaException(
                OcriaErrorCode.InputLimitExceeded,
                $"Document ingestion exceeded PerDocumentTimeout ({effectiveLimits.PerDocumentTimeout}).");
        }
    }

    /// <inheritdoc />
    public async Task<OcriaIngestedDocument> IngestDocumentAsync(
        Stream input,
        DocumentInputOptions options,
        CancellationToken cancellationToken = default)
    {
        var ingested = await IngestAsync(input, options, cancellationToken).ConfigureAwait(false);
        var mappedPages = new List<OcriaIngestedPage>(ingested.Pages.Count);

        foreach (var page in ingested.Pages)
        {
            var requiresOcr = page.Strategy == PageExtractionStrategy.RequireOcr;
            mappedPages.Add(new OcriaIngestedPage
            {
                PageIndex = page.PageIndex,
                Dimensions = page.Dimensions,
                CoordinateSpace = page.CoordinateSpace,
                RequiresOcr = requiresOcr,
                Rgb24Bytes = page.RasterImage?.RgbBytes,
                PixelWidth = page.RasterImage?.Width ?? 0,
                PixelHeight = page.RasterImage?.Height ?? 0,
                NativeTextItems = requiresOcr ? null : page.NativePdfPage?.TextItems,
                NativeRawText = requiresOcr ? null : page.NativePdfPage?.RawText,
                NativeNormalizedText = requiresOcr ? null : page.NativePdfPage?.NormalizedText
            });
        }

        return new OcriaIngestedDocument
        {
            Format = ingested.Format,
            ContentSha256 = ingested.ContentSha256,
            SourcePageCount = ingested.SourcePageCount,
            Pages = mappedPages
        };
    }

    private static IngestedDocument IngestImage(
        BoundedDocumentBuffer buffer,
        DocumentInputFormat format,
        DocumentInputOptions options,
        OcriaResourceLimits limits,
        CancellationToken cancellationToken)
    {
        if (options.StartPage is > 1)
        {
            throw new OcriaException(
                OcriaErrorCode.InvalidOptions,
                $"StartPage ({options.StartPage}) exceeds single-page image count (1).");
        }

        var raster = SkiaImageDecoder.Decode(buffer.Bytes, limits.MaxImagePixels, cancellationToken);
        var page = new IngestedPage
        {
            PageIndex = 0,
            Dimensions = new PageDimensions(raster.Width, raster.Height, CoordinateUnit.Pixels),
            CoordinateSpace = new CoordinateSpace(CoordinateUnit.Pixels, CoordinateOrigin.TopLeft, raster.RotationDegrees),
            Strategy = PageExtractionStrategy.RequireOcr,
            RasterImage = raster,
            NativePdfPage = null
        };

        return new IngestedDocument
        {
            Format = format,
            ContentSha256 = buffer.ContentSha256,
            SourcePageCount = 1,
            Pages = [page]
        };
    }

    private static IngestedDocument IngestPdf(
        BoundedDocumentBuffer buffer,
        DocumentInputOptions options,
        OcriaResourceLimits limits,
        CancellationToken cancellationToken)
    {
        var (totalPages, nativePages) = NativePdfTextAdapter.ExtractPages(
            buffer.Bytes,
            limits.MaxPageCount,
            options.StartPage,
            options.EndPage,
            cancellationToken);

        var pages = new List<IngestedPage>(nativePages.Count);

        foreach (var nativePage in nativePages)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var strategy = ScannedPagePolicy.Evaluate(nativePage, options.PdfTextMode);
            if (strategy == PageExtractionStrategy.UseNativeText)
            {
                pages.Add(new IngestedPage
                {
                    PageIndex = nativePage.PageIndex,
                    Dimensions = nativePage.Dimensions,
                    CoordinateSpace = new CoordinateSpace(
                        CoordinateUnit.Points,
                        CoordinateOrigin.TopLeft,
                        nativePage.RotationDegrees),
                    Strategy = strategy,
                    RasterImage = null,
                    NativePdfPage = nativePage
                });
            }
            else
            {
                var raster = PdfRenderAdapter.RenderPage(
                    buffer.Bytes,
                    nativePage.PageIndex,
                    limits.MaxImagePixels,
                    PdfRenderAdapter.DefaultRenderDpi,
                    cancellationToken);

                pages.Add(new IngestedPage
                {
                    PageIndex = nativePage.PageIndex,
                    Dimensions = new PageDimensions(raster.Width, raster.Height, CoordinateUnit.Pixels),
                    CoordinateSpace = new CoordinateSpace(
                        CoordinateUnit.Pixels,
                        CoordinateOrigin.TopLeft,
                        raster.RotationDegrees),
                    Strategy = strategy,
                    RasterImage = raster,
                    NativePdfPage = nativePage
                });
            }
        }

        return new IngestedDocument
        {
            Format = DocumentInputFormat.Pdf,
            ContentSha256 = buffer.ContentSha256,
            SourcePageCount = totalPages,
            Pages = pages
        };
    }

    private static OcriaResourceLimits ResolveEffectiveLimits(
        OcriaResourceLimits baseline,
        OcriaResourceLimits? perDocumentOverride)
    {
        if (perDocumentOverride is null)
        {
            return baseline;
        }

        perDocumentOverride.Validate();
        return new OcriaResourceLimits
        {
            MaxInputBytes = Math.Min(baseline.MaxInputBytes, perDocumentOverride.MaxInputBytes),
            MaxPageCount = Math.Min(baseline.MaxPageCount, perDocumentOverride.MaxPageCount),
            MaxImagePixels = Math.Min(baseline.MaxImagePixels, perDocumentOverride.MaxImagePixels),
            PerDocumentTimeout = perDocumentOverride.PerDocumentTimeout < baseline.PerDocumentTimeout
                ? perDocumentOverride.PerDocumentTimeout
                : baseline.PerDocumentTimeout,
            MaxConcurrentDocuments = Math.Min(baseline.MaxConcurrentDocuments, perDocumentOverride.MaxConcurrentDocuments)
        };
    }
}
