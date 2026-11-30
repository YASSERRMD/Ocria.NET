# Ocria.NET Architecture

## Overview

Ocria.NET is a standalone .NET SDK targeting local CPU inference with the **OCRia-nano-1** model family. It converts PDF and image streams into immutable, strongly typed document representations containing text, bounding boxes, coordinate space metadata, reading order, layout blocks, tables (where upstream models support them), diagnostics, and model provenance.

## Module Boundaries

| Project | Role | Allowed Project Dependencies |
| --- | --- | --- |
| `src/Ocria.NET` | Public facade, `IOcriaParser`, options, immutable result records, structured error codes/exceptions | None (pure contracts) |
| `src/Ocria.NET.Onnx` | Local model manifest verification, ONNX Runtime session lifecycle, detection, script routing, recognition, table inference | `Ocria.NET` |
| `src/Ocria.NET.Documents` | Bounded input stream reader, image decoding, PDF rasterization, native PDF text extraction, page rotation/coordinate transforms | `Ocria.NET` |
| `src/Ocria.NET.Cli` | Optional command-line tool for explicit model acquisition and local document parsing | `Ocria.NET`, `Ocria.NET.Onnx`, `Ocria.NET.Documents` |
| `tests/Ocria.NET.UnitTests` | Contract, boundary, validation, and unit tests | `Ocria.NET`, `Ocria.NET.Onnx`, `Ocria.NET.Documents` |

### Explicit Non-Goals

- No LLM integration or generative post-processing.
- No domain-specific semantic extraction (such as invoice line-item parsing).
- No dependency on `DocumentExtract.NET`.
- No Python runtime or hidden CLI subprocess dependency in the production SDK.
- No network access during inference.

## Public Contract Design

### Entry Point

```csharp
public interface IOcriaParser
{
    Task<DocumentParseResult> ParseAsync(
        Stream input,
        DocumentInputOptions options,
        CancellationToken cancellationToken = default);
}
```

### Nullability and Metadata Semantics

Contracts explicitly separate **unavailable metadata** from **empty results** and **zero values**:

- `TextItem.Confidence` is `double?`: `null` means the upstream model or native PDF layer did not emit a confidence score; `0.0` is an actual zero score. Confidence is never invented.
- `TextItem.Script` is `string?`: `null` means script classification was unavailable.
- `TableCell.RowSpan`, `TableCell.ColumnSpan`, and `TableCell.IsHeader` are nullable (`int?` / `bool?`): spans are never fabricated when upstream does not provide them, and `TableResult.SupportsCellSpans` records capability explicitly.
- `PageResult.Blocks` and `PageResult.Tables` are nullable read-only lists: `null` means the stage was disabled or unavailable, whereas an empty list (`[]`) means the stage ran and detected zero items.
- Both `RawText` and `NormalizedText` are preserved on `DocumentParseResult`, `PageResult`, `TextItem`, and `TableCell`.

### Coordinate System and Provenance

- Every `PageResult` declares explicit `PageDimensions` (`Width`, `Height`, `Unit`) and `CoordinateSpace` (`Unit`, `Origin`, `RotationDegrees` constrained to `0`, `90`, `180`, or `270`).
- Every text item, layout block, table, and table cell carries an ID stable within the containing `DocumentParseResult`.
- `DocumentParseResult.Provenance` records the model identifier, pinned revision, manifest version, runtime name/version, and verified SHA-256 artifact digests where applicable.

## Security and Resource Controls

Untrusted documents are processed under `OcriaResourceLimits`:

- Bounded stream reading (`MaxInputBytes`), page count caps (`MaxPageCount`), decoded pixel caps (`MaxImagePixels`), per-document wall-clock deadlines (`PerDocumentTimeout`), and bounded concurrency (`MaxConcurrentDocuments`).
- Fail-closed typed exceptions (`OcriaException`, `OcriaMissingArtifactException`, `OcriaIncompatibleManifestException`, `OcriaUnsupportedFormatException`) with structured `OcriaErrorCode` values.
- Explicit local model directory (`OcriaRuntimeOptions.ModelDirectory`) with mandatory SHA-256 verification enabled by default.

## Planned Phased Delivery

1. **Phase 01 (Current):** Solution foundation, multi-targeting, centralized locked dependencies, public contracts, baseline unit tests, CI, and documentation.
2. **Phase 02:** Upstream revision pinning, ONNX tensor/dictionary inventory, manifest contract, SHA-256 verification, and explicit acquisition tooling.
3. **Phase 03:** Bounded ingestion, image decoding, PDF rendering/native text adapters, scanned page policy, rotation and coordinate transforms.
4. **Phase 04:** Reusable ONNX sessions, text detector, crop transforms, and script router with parity testing.
5. **Phase 05:** Multilingual recognition (Latin, World, RTL/Arabic, CJK), sequence decoding, coordinate backprojection, and reading order.
6. **Phase 06:** Table model inference/post-processing, layout association, JSON/text/Markdown export, and schema publication.
7. **Phase 07:** Full SDK pipeline assembly, lifecycle/concurrency/cancellation, DI extensions, CLI, samples, and consumer tests.
8. **Phase 08:** Benchmark harness, accuracy/latency/memory measurements, OS/RID validation, hostile-input testing, and dependency audit.
9. **Phase 09:** API review, schema freeze, NuGet metadata/SourceLink, local-feed verification, and authorized release gate.
