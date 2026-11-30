using System.Globalization;
using System.Text;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Detection;
using Ocria.NET.Onnx.Imaging;
using Ocria.NET.Onnx.Layout;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Recognition;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Pipeline;

/// <summary>
/// Full local OCRia-nano-1 document parsing pipeline implementing <see cref="IOcriaParser"/>.
/// Combines decoupled document ingestion with ONNX detection, script routing, multilingual CTC recognition,
/// reading-order reconstruction, and optional TableNet layout/table extraction.
/// </summary>
public sealed class OcriaDocumentParser : IOcriaParser, IDisposable
{
    private readonly OcriaRuntimeOptions _runtimeOptions;
    private readonly IOcriaDocumentIngestor _ingestor;
    private readonly object _initGate = new();
    private ResolvedModelArtifacts? _resolvedArtifacts;
    private IReadOnlyDictionary<string, string>? _verifiedDigests;
    private OcriaOnnxSessionFactory? _sessionFactory;
    private OcriaDetector? _detector;
    private OcriaScriptRouter? _router;
    private OcriaRecognizerSet? _recognizers;
    private OcriaTableLayoutModel? _tableModel;
    private bool _disposed;

    /// <summary>
    /// Initializes a new <see cref="OcriaDocumentParser"/> with validated runtime options and a document ingestor.
    /// Models are never downloaded silently during construction or inference.
    /// </summary>
    /// <param name="runtimeOptions">Runtime and local model directory options.</param>
    /// <param name="ingestor">Document ingestor responsible for PDF/image decoding.</param>
    public OcriaDocumentParser(
        OcriaRuntimeOptions runtimeOptions,
        IOcriaDocumentIngestor ingestor)
    {
        ArgumentNullException.ThrowIfNull(runtimeOptions);
        ArgumentNullException.ThrowIfNull(ingestor);
        runtimeOptions.Validate();

        _runtimeOptions = runtimeOptions;
        _ingestor = ingestor;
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

        var ingested = await _ingestor.IngestDocumentAsync(input, options, cancellationToken).ConfigureAwait(false);

        var diagnostics = new List<ParseDiagnostic>();
        var pageResults = new List<PageResult>(ingested.Pages.Count);
        var docRaw = new StringBuilder();
        var docNorm = new StringBuilder();
        var usedOcr = false;

        foreach (var page in ingested.Pages)
        {
            cancellationToken.ThrowIfCancellationRequested();

            PageResult parsedPage;
            if (!page.RequiresOcr)
            {
                parsedPage = BuildNativePageResult(page, options);
            }
            else
            {
                usedOcr = true;
                await EnsureModelsLoadedAsync(cancellationToken).ConfigureAwait(false);
                parsedPage = ParseOcrPage(page, options, diagnostics, cancellationToken);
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

        var provenance = BuildProvenance(usedOcr);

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

    private async Task EnsureModelsLoadedAsync(CancellationToken cancellationToken)
    {
        if (_detector is not null)
        {
            return;
        }

        var resolved = ModelDirectoryResolver.Resolve(_runtimeOptions);
        IReadOnlyDictionary<string, string>? verifiedDigests = null;
        if (_runtimeOptions.VerifyArtifactHashes)
        {
            verifiedDigests = await ArtifactIntegrityVerifier.VerifyAllAsync(resolved, cancellationToken).ConfigureAwait(false);
        }

        lock (_initGate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_detector is not null)
            {
                return;
            }

            var factory = new OcriaOnnxSessionFactory(_runtimeOptions);
            OcriaDetector? det = null;
            OcriaScriptRouter? router = null;
            OcriaRecognizerSet? recs = null;
            OcriaTableLayoutModel? table = null;

            try
            {
                det = new OcriaDetector(resolved, factory);
                router = new OcriaScriptRouter(resolved, factory);
                recs = new OcriaRecognizerSet(resolved, factory);
                if (resolved.ArtifactPaths.ContainsKey(OcriaModelArtifactRole.TableLayoutOnnx))
                {
                    table = new OcriaTableLayoutModel(resolved, factory);
                }
            }
            catch
            {
                table?.Dispose();
                recs?.Dispose();
                router?.Dispose();
                det?.Dispose();
                throw;
            }

            _resolvedArtifacts = resolved;
            _verifiedDigests = verifiedDigests;
            _sessionFactory = factory;
            _detector = det;
            _router = router;
            _recognizers = recs;
            _tableModel = table;
        }
    }

    private PageResult ParseOcrPage(
        OcriaIngestedPage page,
        DocumentInputOptions options,
        List<ParseDiagnostic> diagnostics,
        CancellationToken cancellationToken)
    {
        if (page.Rgb24Bytes is null || page.PixelWidth <= 0 || page.PixelHeight <= 0)
        {
            throw new OcriaException(
                OcriaErrorCode.CorruptDocument,
                $"Ingested OCR page {page.PageIndex} did not contain valid RGB24 raster data.");
        }

        var pixels = new OcriaPixelBuffer(page.PixelWidth, page.PixelHeight, 3, page.Rgb24Bytes);
        var quads = _detector!.Detect(pixels, cancellationToken: cancellationToken);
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
                Blocks = [],
                Tables = []
            };
        }

        cancellationToken.ThrowIfCancellationRequested();
        var crops = new OcriaPixelBuffer[quads.Count];
        for (var i = 0; i < quads.Count; i++)
        {
            crops[i] = LineCropExtractor.CropLine(pixels, quads[i]);
        }

        var routing = _router!.Route(crops, cancellationToken);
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
            cancellationToken.ThrowIfCancellationRequested();
            var recognizer = _recognizers!.GetRecognizer(group);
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

        var (items, rawText, normText) = ReadingOrderReconstructor.Reconstruct(page.PageIndex, validCandidates);
        var effectiveRawText = options.PreserveRawText ? rawText : normText;
        IReadOnlyList<TableResult> tables = [];
        IReadOnlyList<LayoutBlock> blocks;

        var runTableNet = (options.EnableTableExtraction || options.EnableLayoutAnalysis) && items.Count > 0;
        if (runTableNet && _tableModel is not null)
        {
            const int MaxTableNetUnits = 1500;
            if (items.Count > MaxTableNetUnits)
            {
                diagnostics.Add(new ParseDiagnostic
                {
                    Code = OcriaErrorCode.UnsupportedOperation,
                    Severity = DiagnosticSeverity.Warning,
                    Message = $"TableNet layout extraction was skipped on page {page.PageIndex} because unit count ({items.Count}) exceeds TableNet maximum ({MaxTableNetUnits}).",
                    PageIndex = page.PageIndex
                });
                blocks = options.EnableLayoutAnalysis ? BuildFallbackBlocks(page.PageIndex, items) : [];
            }
            else
            {
                cancellationToken.ThrowIfCancellationRequested();
                var tnInputs = TableNetPreprocessor.Prepare(items, pixels.Width, pixels.Height, pixels);
                var rawLogits = _tableModel.Infer(tnInputs, cancellationToken);
                var decoded = TableNetPostprocessor.Decode(rawLogits);
                tables = options.EnableTableExtraction
                    ? TableGridMapper.MapTables(page.PageIndex, items, decoded)
                    : [];
                blocks = options.EnableLayoutAnalysis
                    ? LayoutBlockAssembler.AssembleBlocks(page.PageIndex, items, decoded, tables)
                    : [];
            }
        }
        else
        {
            if (runTableNet && _tableModel is null)
            {
                diagnostics.Add(new ParseDiagnostic
                {
                    Code = OcriaErrorCode.ModelArtifactMissing,
                    Severity = DiagnosticSeverity.Warning,
                    Message = "Optional tablenet.onnx artifact is absent; returning reading-order blocks without table extraction.",
                    PageIndex = page.PageIndex
                });
            }

            blocks = options.EnableLayoutAnalysis ? BuildFallbackBlocks(page.PageIndex, items) : [];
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
        var blocks = options.EnableLayoutAnalysis ? BuildFallbackBlocks(page.PageIndex, items) : [];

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
            Tables = []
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

    private ModelProvenance? BuildProvenance(bool usedOcr)
    {
        if (!usedOcr || _resolvedArtifacts is null)
        {
            return null;
        }

        var runtimeVersion = typeof(Microsoft.ML.OnnxRuntime.InferenceSession).Assembly.GetName().Version?.ToString();
        return new ModelProvenance
        {
            ModelName = _resolvedArtifacts.Manifest.ModelName,
            ModelRevision = _resolvedArtifacts.Manifest.ModelRevision,
            ManifestVersion = _resolvedArtifacts.Manifest.ManifestSchemaVersion,
            RuntimeName = "ONNX Runtime",
            RuntimeVersion = runtimeVersion,
            ArtifactSha256Digests = _verifiedDigests
        };
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_initGate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _tableModel?.Dispose();
            _recognizers?.Dispose();
            _router?.Dispose();
            _detector?.Dispose();
            _tableModel = null;
            _recognizers = null;
            _router = null;
            _detector = null;
            _sessionFactory = null;
        }
    }
}
