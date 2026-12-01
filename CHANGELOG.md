# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.1.0] - Release Candidate

### Added

- Phase 01 (Foundation):
  - Initialized `Ocria.NET.sln` with `Ocria.NET`, `Ocria.NET.Onnx`, `Ocria.NET.Documents`, `Ocria.NET.Cli`, and `Ocria.NET.UnitTests`.
  - Configured multi-targeting (`net8.0;net10.0`), nullable reference types, .NET analyzers, deterministic builds, warnings as errors, XML API documentation, and `.editorconfig`.
  - Added central package management (`Directory.Packages.props`) and reproducible `packages.lock.json` lock files.
  - Added `.gitignore`, `.gitattributes`, `THIRD-PARTY-NOTICES.md`, and `SECURITY.md`.
  - Defined public contracts: `IOcriaParser`, `OcriaErrorCode`, typed `OcriaException` hierarchy, `DocumentInputOptions`, `OcriaRuntimeOptions`, `OcriaResourceLimits`, and immutable `DocumentParseResult` records.
  - Added unit tests covering package boundaries, option validation, geometry invariants, nullability semantics, and structured exceptions.
  - Configured SHA-pinned GitHub Actions CI across `ubuntu-latest`, `windows-latest`, and `macos-latest` with locked restore, format check, build, test, pack, local consumer smoke test, vulnerability scan, and repository hygiene checks.
  - Added `README.md`, `CONTRIBUTING.md`, `AGENTS.md`, `docs/architecture.md`, `docs/benchmarks.md`, and draft `schemas/document-result.schema.json`.
- Phase 02 (Upstream Verification and Model Assets):
  - Pinned upstream `llamaindex/OCRia-nano-1` (`v1.0.0`, `e11dd1bc9fd346baaa8aa619f735341673ff6578`) and `run-llama/liteparse` (`820d7ded1c59168d88a3f1a8376ebae90e39012e`).
  - Documented complete artifact inventory, inspected ONNX tensor input/output contracts, and preprocessing/decoding specifications under `docs/upstream/`.
  - Implemented `OcriaModelManifest`, `OcriaNano1PinnedManifest`, `ModelDirectoryResolver`, `ArtifactIntegrityVerifier`, explicit opt-in `OcriaModelDownloader`, and CLI `models pull` / `models verify` commands.
  - Added unit tests for manifest validation, missing/corrupt artifacts, and offline mock HTTP download verification.
  - Added original Apache-2.0 synthetic reference fixtures under `tests/Fixtures/` and updated licensing/reproducibility documentation.
- Phase 03 (Document Ingestion and Geometry):
  - Implemented magic-byte `DocumentFormatSniffer` (PDF, PNG, JPEG, WebP, TIFF, BMP) and `BoundedStreamReader` with incremental SHA-256 and strict byte limits.
  - Added `SkiaImageDecoder` (`SkiaSharp 4.158.0`) with pre-allocation pixel limit enforcement and EXIF orientation normalization.
  - Added `PdfRenderAdapter` (`PDFtoImage 5.4.0` / PDFium), `NativePdfTextAdapter` (`PdfPig 0.1.16`), and `ScannedPagePolicy` for trustworthy native text vs. OCR fallback.
  - Implemented `PageRotationMapper`, `CoordinateConverter`, and `DocumentIngestionService` with linked timeout cancellation and limit enforcement.
  - Added fixture and hostile-input tests covering PNG, multi-page digital PDF, PDFium rendering, limits, corrupt files, rotation, and coordinate conversion.
  - Documented native runtime dependencies in `docs/platform-dependencies.md` and `THIRD-PARTY-NOTICES.md`.
- Phase 04 (OCR Detection and Routing):
  - Integrated `Microsoft.ML.OnnxRuntime 1.32.0` via deterministic CPU `OcriaOnnxSessionFactory`.
  - Ported OpenCV-compatible image primitives (`OcriaImageOps`), `DetectorPreprocessor`, `OcriaDetector`, `DetectorPostprocessor`, and `LineCropExtractor` from pinned LiteParse (`820d7ded1c59168d88a3f1a8376ebae90e39012e`).
  - Ported `RouterPreprocessor`, `OcriaScriptRouter`, and `ScriptRoutingPolicy` (`Latin`, `Cjk`, `Rtl`, `World` + 180-degree flip voting).
  - Added offline unit tests and real `det.onnx` + `router.onnx` parity and timing tests.
  - Documented upstream parity alignment and measured stage timings in `docs/upstream/parity-notes.md`.
- Phase 05 (Recognition and Reading Order):
  - Implemented pinned vocabulary loader (`RecognitionCharsetLoader`) validating dictionary entry counts and `visual_rtl` metadata.
  - Ported reusable width-sorted batched CTC line recognizer (`OcriaLineRecognizer`) and all four script recognizers (`LatinRecognizer`, `WorldRecognizer`, `RtlRecognizer`, `CjkRecognizer`, `OcriaRecognizerSet`).
  - Implemented `RtlBidiReorderer` for visual-to-logical Arabic/RTL reordering preserving embedded LTR digit and Latin runs.
  - Ported `CtcSequenceDecoder`, `ConfidenceMapper` (distinguishing unavailable from zero), `CoordinateBackprojector`, and direction-aware `ReadingOrderReconstructor`.
  - Added offline recognition unit tests and real end-to-end multilingual parity tests achieving 0 character errors on English, Arabic/RTL+digits, and table fixtures.
  - Documented supported scripts and limitations in `docs/supported-scripts.md`.
- Phase 06 (Layout, Tables, and Document JSON):
  - Implemented `TableNetModelContract` inspecting `tablenet.onnx` embedded `liteparse.tablenet` metadata and 13 upstream layout classes.
  - Ported 68-feature unit preprocessing, dark-ink ruling-line detection, pairwise rule features, and 1024x1024 grey-ink canvas preparation (`TableNetPreprocessor`).
  - Implemented `OcriaTableLayoutModel`, `TableNetPostprocessor`, `TableGridMapper`, and `LayoutBlockAssembler`.
  - Implemented deterministic `DocumentIdGenerator`, `OcriaDocumentJsonSerializer`, `DocumentExporter` (plain text and GFM Markdown tables), and upstream field mapping (`docs/upstream/json-field-mapping.md`).
  - Added offline unit tests and real `tablenet.onnx` table extraction regression tests verifying exact 4x4 table + heading layout extraction and Markdown/JSON export.
  - Published aligned versioned `schemas/document-result.schema.json`.
- Phase 07 (SDK Runtime and Integration):
  - Assembled full local `OcriaDocumentParser` implementing `IOcriaParser` over decoupled `IOcriaDocumentIngestor` contracts.
  - Implemented `OcriaSessionManager` (single-flight SHA-256 verification, reusable ONNX sessions, `WarmUpAsync`, deterministic disposal), `OcriaConcurrencyGate` (`MaxConcurrentDocuments`), and `OcriaCancellationScope` (caller cancellation vs. `PerDocumentTimeout`).
  - Added non-sensitive structured stage telemetry and diagnostics via `IOcriaDiagnosticsObserver` and `OcriaDiagnosticsCollector`.
  - Added Dependency Injection extensions `AddOcriaDocuments()` and `AddOcriaParser(...)`.
  - Added CLI `parse` command supporting text, Markdown, and JSON outputs, PDF extraction modes, and page ranges.
  - Added Console (`samples/Console`) and ASP.NET Core Minimal API (`samples/AspNetCore`) consumer samples.
  - Added `tests/Ocria.NET.IntegrationTests` covering offline DI/concurrency/cancellation/timeout/fail-closed behavior and real end-to-end multilingual + table + PDFium OCR parsing.
  - Published [docs/quickstart.md](docs/quickstart.md) and updated `README.md`.
- Phase 08 (Benchmarks, Security, and Compatibility):
  - Added licensed benchmark corpus manifest (`benchmarks/corpus-manifest.json`) with declared CER/WER and table tolerances.
  - Added `tests/Ocria.NET.ParityTests` implementing Levenshtein CER/WER, table structure cell F1, and full corpus parity tests (measured `0.0000` CER/WER on upright English, Arabic/RTL+digits, ruled 4x4 table, and 2-page PDFium OCR; `1.0000` table cell F1; honest reporting of untagged 90-degree sideways raster limitation).
  - Added `benchmarks/Ocria.NET.Benchmarks` deterministic latency and memory runner and published measured Apple M4 (`osx-arm64`) cold/warm p50/p95/p99 and memory metrics in `docs/benchmarks.md`.
  - Added `PlatformCompatibilityTests` and `docs/platform-compatibility.md` documenting verified `win-x64`, `linux-x64`, and `osx-arm64` coverage alongside unadvertised RIDs.
  - Added `HostileInputSecurityTests` covering pixel bombs, non-seekable oversize streams, truncated/corrupt payloads, spoofed filename hints, path traversal, non-HTTPS manifests, and text redaction.
  - Published `docs/security-and-license-audit.md` recording 0 vulnerable packages across all 10 projects, full transitive license inventory, and security control dispositions.
- Phase 09 (Packaging and First Release):
  - Finalized and locked the `Ocria.NET` public API surface (`tests/Ocria.NET.UnitTests/PublicApiSurfaceTests.cs`, `docs/public-api-review.md`).
  - Froze the SDK-owned document result JSON schema at `1.0.0` (`OcriaSchemaVersions.V1`, `OcriaSchemaVersions.Current`, `schemas/document-result.schema.json`).
  - Finalized NuGet metadata, SourceLink commit provenance, portable `.snupkg` symbols, package validation, and bundled `README.md` + `THIRD-PARTY-NOTICES.md`.
  - Added SHA-pinned package build verification workflow (`.github/workflows/pack.yml`) and protected tag-gated release workflow (`.github/workflows/release.yml`).
  - Added local-feed consumer verification and package/native-asset inspection scripts (`scripts/verify-local-packages.sh`, `scripts/inspect-packages.sh`).
  - Finalized `README.md`, `THIRD-PARTY-NOTICES.md`, `CHANGELOG.md`, and `docs/releases/v0.1.0.md`.
- Phase 10 (Comprehensive Testing Phase T1–T9):
  - Published structured testing phase plan (`docs/testing-plan.md`) and executed report (`docs/testing-phase-report.md`).
  - Fixed native PDF visual line grouping and Unicode compatibility ligature normalization in `NativePdfTextAdapter`.
  - Wired automatic 180-degree upside-down page recovery via `router.onnx` `FlipPage180` in `OcriaDocumentParser` (verified `0.0000` CER/WER on `english_rotated_180.png`).
  - Added Apache-2.0 synthetic fixtures for JPEG, WebP, BMP, blank page, 180-degree rotated page, and Cyrillic text (`tests/Fixtures/`).
  - Expanded automated coverage to 118 tests per TFM (`net8.0` and `net10.0`) covering multi-format ingestion, page ranges, orientation recovery, Cyrillic OCR, JSON schema v1.0.0 conformance, real CLI subprocess execution, live ASP.NET Core HTTP endpoints, parallel determinism, 20-document soak stability, and artifact tamper/fault injection.
