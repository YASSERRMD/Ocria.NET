using System.Globalization;
using System.Text;
using Ocria.NET.Onnx.Detection;
using Ocria.NET.Onnx.Imaging;
using Ocria.NET.Onnx.Layout;
using Ocria.NET.Onnx.Recognition;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Pipeline;

/// <summary>
/// Full local OCRia-nano-1 document parsing pipeline implementing <see cref="IOcriaParser"/>.
/// Combines decoupled document ingestion with reusable ONNX sessions managed by <see cref="OcriaSessionManager"/>.
/// </summary>
public sealed class OcriaDocumentParser : IOcriaParser, IDisposable
{
    private const int MaxTableNetUnits = 1500;

    private readonly OcriaSessionManager _sessionManager;
    private readonly bool _ownsSessionManager;
    private readonly IOcriaDocumentIngestor _ingestor;
    private readonly OcriaConcurrencyGate _concurrencyGate;
    private volatile bool _disposed;

    /// <summary>
    /// Initializes a new <see cref="OcriaDocumentParser"/> that owns its <see cref="OcriaSessionManager"/>.
    /// Models are never downloaded silently during construction or inference.
    /// </summary>
    /// <param name="runtimeOptions">Validated runtime and local model directory options.</param>
    /// <param name="ingestor">Document ingestor responsible for PDF/image decoding.</param>
    public OcriaDocumentParser(
        OcriaRuntimeOptions runtimeOptions,
        IOcriaDocumentIngestor ingestor)
        : this(new OcriaSessionManager(runtimeOptions), ingestor, ownsSessionManager: true)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="OcriaDocumentParser"/> backed by an externally managed <see cref="OcriaSessionManager"/>.
    /// </summary>
    /// <param name="sessionManager">Shared reusable ONNX session manager.</param>
    /// <param name="ingestor">Document ingestor responsible for PDF/image decoding.</param>
    /// <param name="ownsSessionManager">
    /// <see langword="true"/> to dispose <paramref name="sessionManager"/> when this parser is disposed;
    /// <see langword="false"/> when lifetime is managed by a DI container.
    /// </param>
    public OcriaDocumentParser(
        OcriaSessionManager sessionManager,
        IOcriaDocumentIngestor ingestor,
        bool ownsSessionManager = false)
    {
        ArgumentNullException.ThrowIfNull(sessionManager);
        ArgumentNullException.ThrowIfNull(ingestor);

        _sessionManager = sessionManager;
        _ingestor = ingestor;
        _ownsSessionManager = ownsSessionManager;
        _concurrencyGate = new OcriaConcurrencyGate(sessionManager.Options.ResourceLimits.MaxConcurrentDocuments);
    }

    /// <summary>
    /// Gets the runtime options associated with this parser.
    /// </summary>
    public OcriaRuntimeOptions RuntimeOptions => _sessionManager.Options;

    /// <summary>
    /// Gets the number of document parse operations currently executing inside the bounded concurrency gate.
    /// </summary>
    public int ActiveDocumentCount => _concurrencyGate.ActiveCount;

    /// <summary>
    /// Eagerly verifies local model artifacts and warms up reusable ONNX inference sessions.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task WarmUpAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        await _sessionManager.WarmUpAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<DocumentParseResult> ParseAsync(
        Stream input,
        DocumentInputOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        ObjectDisposedException.ThrowIf(_disposed, this);
        options.Validate();

        using var cancellationScope = OcriaCancellationScope.Create(
            RuntimeOptions.ResourceLimits,
            options.ResourceLimitsOverride,
            cancellationToken);
        var effectiveToken = cancellationScope.Token;
        var currentStage = "concurrency_wait";

        try
        {
            cancellationScope.ThrowIfCancelledOrTimedOut(currentStage);
            using var concurrencyLease = await _concurrencyGate.AcquireAsync(effectiveToken).ConfigureAwait(false);

            currentStage = "ingestion";
            cancellationScope.ThrowIfCancelledOrTimedOut(currentStage);
            var ingested = await _ingestor.IngestDocumentAsync(input, options, effectiveToken).ConfigureAwait(false);

            var diagnostics = new List<ParseDiagnostic>();
            var pageResults = new List<PageResult>(ingested.Pages.Count);
            var docRaw = new StringBuilder();
            var docNorm = new StringBuilder();
            ModelProvenance? provenance = null;

            foreach (var page in ingested.Pages)
            {
                currentStage = "page_dispatch";
                cancellationScope.ThrowIfCancelledOrTimedOut(currentStage);

                PageResult parsedPage;
                if (!page.RequiresOcr)
                {
                    parsedPage = BuildNativePageResult(page, options);
                }
                else
                {
                    currentStage = "model_initialization";
                    var bundle = await _sessionManager.GetOrInitializeAsync(effectiveToken).ConfigureAwait(false);
                    provenance = bundle.Provenance;

                    currentStage = "ocr_inference";
                    parsedPage = ParseOcrPage(page, options, bundle, diagnostics, cancellationScope);
                }

                pageResults.Add(parsedPage);

                if (docRaw.Length > 0 && !string.IsNullOrEmpty(parsedPage.RawText))
                {
                    docRaw.Append("\n\n");
                }

                if (!string.IsNullOrEmpty(parsedPage.RawText))
                {
                    docRaw.Append(parsedPage.RawText);
                }

                if (docNorm.Length > 0 && !string.IsNullOrEmpty(parsedPage.NormalizedText))
                {
                    docNorm.Append("\n\n");
                }

                if (!string.IsNullOrEmpty(parsedPage.NormalizedText))
                {
                    docNorm.Append(parsedPage.NormalizedText);
                }
            }

            return new DocumentParseResult
            {
                SchemaVersion = OcriaSchemaVersions.CurrentDraft,
                DocumentId = DocumentIdGenerator.CreateDocumentId(ingested.ContentSha256),
                ContentSha256 = ingested.ContentSha256,
                Pages = pageResults,
                RawText = docRaw.ToString(),
                NormalizedText = docNorm.ToString(),
                Diagnostics = diagnostics,
                Provenance = provenance
            };
        }
        catch (OperationCanceledException) when (cancellationScope.IsTimedOut)
        {
            throw cancellationScope.CreateTimeoutException(currentStage);
        }
    }

    private static PageResult ParseOcrPage(
        OcriaIngestedPage page,
        DocumentInputOptions options,
        OcriaSessionBundle bundle,
        List<ParseDiagnostic> diagnostics,
        OcriaCancellationScope cancellationScope)
    {
        var cancellationToken = cancellationScope.Token;
        if (page.Rgb24Bytes is null || page.PixelWidth <= 0 || page.PixelHeight <= 0)
        {
            throw new OcriaException(
                OcriaErrorCode.CorruptDocument,
                $"Ingested OCR page {page.PageIndex} did not contain valid RGB24 raster data.");
        }

        cancellationScope.ThrowIfCancelledOrTimedOut("detection");
        var pixels = new OcriaPixelBuffer(page.PixelWidth, page.PixelHeight, 3, page.Rgb24Bytes);
        var quads = bundle.Detector.Detect(pixels, cancellationToken: cancellationToken);
        if (quads.Count == 0)
        {
            return new PageResult
            {
                PageIndex = page.PageIndex,
                Dimensions = page.Dimensions,
                CoordinateSpace = page.CoordinateSpace,
                ContentSource = PageContentSource.Ocr,
                RawText = string.Empty,
                NormalizedText = string.Empty,
                TextItems = [],
                Blocks = options.EnableLayoutAnalysis ? [] : null,
                Tables = options.EnableTableExtraction ? [] : null
            };
        }

        cancellationScope.ThrowIfCancelledOrTimedOut("line_cropping");
        var crops = new OcriaPixelBuffer[quads.Count];
        for (var i = 0; i < quads.Count; i++)
        {
            crops[i] = LineCropExtractor.CropLine(pixels, quads[i]);
        }

        cancellationScope.ThrowIfCancelledOrTimedOut("script_routing");
        var routing = bundle.Router.Route(crops, cancellationToken);
        var lineGroups = routing.LineGroups;

        var groupedIndices = new Dictionary<OcriaScriptGroup, List<int>>();
        for (var i = 0; i < lineGroups.Count; i++)
        {
            var group = lineGroups[i];
            if (!groupedIndices.TryGetValue(group, out var list))
            {
                list = [];
                groupedIndices[group] = list;
            }

            list.Add(i);
        }

        var recognizedByLine = new RecognizedLineCandidate?[quads.Count];
        foreach (var (group, indices) in groupedIndices)
        {
            cancellationScope.ThrowIfCancelledOrTimedOut("recognition");
            var recognizer = bundle.Recognizers.GetRecognizer(group);
            var batchCrops = new OcriaPixelBuffer[indices.Count];
            for (var j = 0; j < indices.Count; j++)
            {
                batchCrops[j] = crops[indices[j]];
            }

            var (decodedLines, _) = recognizer.Recognize(batchCrops, cancellationToken);
            for (var j = 0; j < indices.Count; j++)
            {
                var lineIndex = indices[j];
                var decodedLine = decodedLines[j];
                var confidence = ConfidenceMapper.ComputeLineConfidence(decodedLine.EmittedStepConfidences);
                if (ConfidenceMapper.IsLikelyJunk(decodedLine.NormalizedText, confidence))
                {
                    continue;
                }

                recognizedByLine[lineIndex] = new RecognizedLineCandidate
                {
                    RawText = decodedLine.RawText,
                    NormalizedText = decodedLine.NormalizedText,
                    Bounds = quads[lineIndex].ToBoundingBox(),
                    Confidence = confidence,
                    Script = group
                };
            }
        }

        var validCandidates = new List<RecognizedLineCandidate>(quads.Count);
        foreach (var candidate in recognizedByLine)
        {
            if (candidate is not null)
            {
                validCandidates.Add(candidate);
            }
        }

        cancellationScope.ThrowIfCancelledOrTimedOut("reading_order");
        var (items, rawText, normText) = ReadingOrderReconstructor.Reconstruct(page.PageIndex, validCandidates);
        var effectiveRawText = options.PreserveRawText ? rawText : normText;
        IReadOnlyList<TableResult>? tables = options.EnableTableExtraction ? [] : null;
        IReadOnlyList<LayoutBlock>? blocks;

        var runTableNet = (options.EnableTableExtraction || options.EnableLayoutAnalysis) && items.Count > 0;
        if (runTableNet && bundle.TableModel is not null)
        {
            if (items.Count > MaxTableNetUnits)
            {
                diagnostics.Add(new ParseDiagnostic
                {
                    Code = OcriaErrorCode.UnsupportedOperation,
                    Severity = DiagnosticSeverity.Warning,
                    Message = $"TableNet layout extraction was skipped on page {page.PageIndex} because unit count ({items.Count}) exceeds TableNet maximum ({MaxTableNetUnits}).",
                    PageIndex = page.PageIndex
                });
                blocks = options.EnableLayoutAnalysis ? BuildFallbackBlocks(page.PageIndex, items) : null;
            }
            else
            {
                cancellationScope.ThrowIfCancelledOrTimedOut("table_layout");
                var tnInputs = TableNetPreprocessor.Prepare(items, pixels.Width, pixels.Height, pixels);
                var rawLogits = bundle.TableModel.Infer(tnInputs, cancellationToken);
                var decoded = TableNetPostprocessor.Decode(rawLogits);
                tables = options.EnableTableExtraction
                    ? TableGridMapper.MapTables(page.PageIndex, items, decoded)
                    : null;
                blocks = options.EnableLayoutAnalysis
                    ? LayoutBlockAssembler.AssembleBlocks(page.PageIndex, items, decoded, tables ?? [])
                    : null;
            }
        }
        else
        {
            if (runTableNet && bundle.TableModel is null)
            {
                diagnostics.Add(new ParseDiagnostic
                {
                    Code = OcriaErrorCode.ModelArtifactMissing,
                    Severity = DiagnosticSeverity.Warning,
                    Message = "Optional tablenet.onnx artifact is absent; returning reading-order blocks without table extraction.",
                    PageIndex = page.PageIndex
                });
            }

            blocks = options.EnableLayoutAnalysis ? BuildFallbackBlocks(page.PageIndex, items) : null;
        }

        return new PageResult
        {
            PageIndex = page.PageIndex,
            Dimensions = page.Dimensions,
            CoordinateSpace = page.CoordinateSpace,
            ContentSource = PageContentSource.Ocr,
            RawText = effectiveRawText,
            NormalizedText = normText,
            TextItems = items,
            Blocks = blocks,
            Tables = tables
        };
    }

    private static PageResult BuildNativePageResult(OcriaIngestedPage page, DocumentInputOptions options)
    {
        var items = page.NativeTextItems ?? [];
        var normText = page.NativeNormalizedText ?? string.Empty;
        var rawText = options.PreserveRawText ? (page.NativeRawText ?? normText) : normText;
        var blocks = options.EnableLayoutAnalysis ? BuildFallbackBlocks(page.PageIndex, items) : null;

        return new PageResult
        {
            PageIndex = page.PageIndex,
            Dimensions = page.Dimensions,
            CoordinateSpace = page.CoordinateSpace,
            ContentSource = PageContentSource.NativeText,
            RawText = rawText,
            NormalizedText = normText,
            TextItems = items,
            Blocks = blocks,
            Tables = options.EnableTableExtraction ? [] : null
        };
    }

    private static IReadOnlyList<LayoutBlock> BuildFallbackBlocks(int pageIndex, IReadOnlyList<TextItem> items)
    {
        if (items.Count == 0)
        {
            return [];
        }

        var minX = items.Min(static it => it.Bounds.X);
        var minY = items.Min(static it => it.Bounds.Y);
        var maxR = items.Max(static it => it.Bounds.Right);
        var maxB = items.Max(static it => it.Bounds.Bottom);

        return
        [
            new LayoutBlock
            {
                Id = string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-blk0"),
                PageIndex = pageIndex,
                Kind = LayoutBlockKind.Paragraph,
                Bounds = new BoundingBox(minX, minY, Math.Max(0.0, maxR - minX), Math.Max(0.0, maxB - minY)),
                ReadingOrderIndex = 0,
                TextItemIds = items.Select(static it => it.Id).ToArray()
            }
        ];
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _concurrencyGate.Dispose();
        if (_ownsSessionManager)
        {
            _sessionManager.Dispose();
        }
    }
}
