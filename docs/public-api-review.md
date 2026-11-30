# Public API Review (`v0.1.0`)

This document records the finalized public API surface reviewed for the `0.1.0` release candidate across the three publishable NuGet packages. All public types and members carry mandatory XML documentation (`CS1591` enforced as an error during Release builds).

## 1. `Ocria.NET` (Core Contracts — Zero External Dependencies)

| Namespace | Exported Types |
| --- | --- |
| `Ocria.NET` | `IOcriaParser`, `IOcriaDocumentIngestor`, `IOcriaDiagnosticsObserver`, `NullOcriaDiagnosticsObserver`, `OcriaStageTelemetry`, `OcriaRuntimeOptions`, `OcriaResourceLimits`, `DocumentInputOptions`, `DocumentInputFormat`, `PdfTextExtractionMode`, `DocumentParseResult`, `PageResult`, `PageContentSource`, `TextItem`, `LayoutBlock`, `LayoutBlockKind`, `TableResult`, `TableCell`, `BoundingBox`, `PageDimensions`, `CoordinateSpace`, `CoordinateUnit`, `CoordinateOrigin`, `ParseDiagnostic`, `DiagnosticSeverity`, `ModelProvenance`, `OcriaErrorCode`, `OcriaException`, `OcriaMissingArtifactException`, `OcriaIncompatibleManifestException`, `OcriaUnsupportedFormatException`, `OcriaIngestedDocument`, `OcriaIngestedPage`, `DocumentIdGenerator`, `OcriaSchemaVersions`, `OcriaSdkInfo` |
| `Ocria.NET.Models` | `OcriaModelManifest`, `OcriaModelArtifactDescriptor`, `OcriaModelArtifactRole`, `OcriaNano1PinnedManifest` |
| `Ocria.NET.Serialization` | `OcriaDocumentJsonSerializer` |
| `Ocria.NET.Export` | `DocumentExporter` |

## 2. `Ocria.NET.Documents` (PDF & Image Ingestion)

- **Primary entry points:** `AddOcriaDocuments(...)` (`OcriaDocumentsServiceCollectionExtensions`), `DocumentIngestionService : IOcriaDocumentIngestor`.
- **Supporting adapters:** `DocumentFormatSniffer`, `BoundedStreamReader`, `SkiaImageDecoder`, `PdfRenderAdapter`, `NativePdfTextAdapter`, `ScannedPagePolicy`, `PageRotationMapper`, `CoordinateConverter`, `RasterImage`.

## 3. `Ocria.NET.Onnx` (Local OCRia-nano-1 ONNX Runtime)

- **Primary entry points:** `AddOcriaParser(...)` (`OcriaOnnxServiceCollectionExtensions`), `OcriaDocumentParser : IOcriaParser, IDisposable`, `OcriaSessionManager : IDisposable`, `OcriaModelDownloader : IDisposable`, `ModelDirectoryResolver`, `ArtifactIntegrityVerifier`.
- **Modular pipeline stages:** `OcriaOnnxSessionFactory`, `OcriaConcurrencyGate`, `OcriaCancellationScope`, `OcriaDetector`, `DetectorPreprocessor`, `DetectorPostprocessor`, `LineCropExtractor`, `OcriaScriptRouter`, `RouterPreprocessor`, `ScriptRoutingPolicy`, `OcriaRecognizerSet`, `OcriaLineRecognizer` (+ Latin/CJK/RTL/World recognizers), `CtcSequenceDecoder`, `RtlBidiReorderer`, `ConfidenceMapper`, `CoordinateBackprojector`, `ReadingOrderReconstructor`, `OcriaTableLayoutModel`, `TableNetModelContract`, `TableNetPreprocessor`, `TableNetPostprocessor`, `TableGridMapper`, `LayoutBlockAssembler`.

## Review Checklist

- [x] Core contracts package `Ocria.NET` has zero third-party NuGet dependencies.
- [x] `Ocria.NET.Onnx` and `Ocria.NET.Documents` stay decoupled from each other (enforced by `ContractBoundaryTests`).
- [x] Exported type snapshot of `Ocria.NET` locked by `PublicApiSurfaceTests`.
- [x] Every async API accepts `CancellationToken` with a default value.
- [x] Every result record is immutable and JSON round-trip safe.
- [x] Zero LLM, Python, cloud inference, invoice-domain, or `DocumentExtract.NET` types.
