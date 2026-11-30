# Quick Start and Error Handling

This guide shows how to provision verified local **OCRia-nano-1** model artifacts, run document parsing through `IOcriaParser` (direct or via .NET Dependency Injection), invoke the CLI, and handle typed `OcriaException` errors safely.

## 1. Provision Verified Local Model Artifacts

Ocria.NET **never** downloads model weights implicitly during library construction or inference. Download and verify pinned `llamaindex/OCRia-nano-1` (`v1.0.0`, commit `e11dd1bc9fd346baaa8aa619f735341673ff6578`) artifacts once into a local directory:

```bash
dotnet run --project src/Ocria.NET.Cli/Ocria.NET.Cli.csproj -c Release -- \
  models pull --dir ./ocria-models

dotnet run --project src/Ocria.NET.Cli/Ocria.NET.Cli.csproj -c Release -- \
  models verify --dir ./ocria-models
```

All required artifacts are SHA-256 verified against the pinned manifest (`OcriaNano1PinnedManifest`) before they are moved into place. Once provisioned, inference runs 100% offline with zero network calls and no Python runtime.

## 2. Parse Documents via Dependency Injection (Recommended)

Register `Ocria.NET.Documents` and `Ocria.NET.Onnx` as singletons so ONNX sessions are initialized once and reused across requests with bounded concurrency:

```csharp
using Microsoft.Extensions.DependencyInjection;
using Ocria.NET;
using Ocria.NET.Documents;
using Ocria.NET.Export;
using Ocria.NET.Onnx;

var services = new ServiceCollection();
services
    .AddOcriaDocuments()
    .AddOcriaParser(new OcriaRuntimeOptions
    {
        ModelDirectory = "./ocria-models",
        VerifyArtifactHashes = true,
        ResourceLimits = OcriaResourceLimits.Default with
        {
            MaxConcurrentDocuments = 2,
            PerDocumentTimeout = TimeSpan.FromMinutes(2)
        }
    });

await using var provider = services.BuildServiceProvider();
var parser = provider.GetRequiredService<IOcriaParser>();

await using var stream = File.OpenRead("document.pdf");
var result = await parser.ParseAsync(
    stream,
    new DocumentInputOptions
    {
        PdfTextMode = PdfTextExtractionMode.Auto,
        EnableLayoutAnalysis = true,
        EnableTableExtraction = true
    },
    cancellationToken);

string markdown = DocumentExporter.ToMarkdown(result);
```

See runnable samples in:
- [samples/Console/Program.cs](../samples/Console/Program.cs)
- [samples/AspNetCore/Program.cs](../samples/AspNetCore/Program.cs)

## 3. Parse Documents via CLI

```bash
# Export GFM Markdown (default)
dotnet run --project src/Ocria.NET.Cli/Ocria.NET.Cli.csproj -c Release -- \
  parse --input tests/Fixtures/table_sample.png --models ./ocria-models --format markdown

# Export structured JSON to a file
dotnet run --project src/Ocria.NET.Cli/Ocria.NET.Cli.csproj -c Release -- \
  parse --input tests/Fixtures/digital_multipage.pdf --models ./ocria-models \
  --pdf-mode auto --format json --output out.json

# Force OCR rasterization on a PDF page range
dotnet run --project src/Ocria.NET.Cli/Ocria.NET.Cli.csproj -c Release -- \
  parse --input tests/Fixtures/digital_multipage.pdf --models ./ocria-models \
  --pdf-mode ocr --start-page 1 --end-page 2 --format text
```

## 4. Session Lifetime, Threading, and Diagnostics

- **Reuse sessions:** Register `OcriaSessionManager` and `IOcriaParser` as singletons (or hold one `OcriaDocumentParser` instance for the application lifetime) and call `Dispose()` on shutdown. Avoid creating a new parser per request.
- **Optional eager warm-up:** Call `await parser.WarmUpAsync(ct)` during service startup to pay SHA-256 verification and ONNX session initialization cost before serving traffic.
- **Structured diagnostics:** Register an `IOcriaDiagnosticsObserver` singleton to observe per-stage latency (`concurrency_wait`, `ingestion`, `model_initialization`, `page_native`, `detection`, `script_routing`, `recognition`, `table_layout`, `document_complete`) and non-fatal `ParseDiagnostic` entries. Diagnostic messages never include raw document text.

## 5. Error Handling

All predictable SDK failures throw `OcriaException` (or a derived exception) carrying a structured `OcriaErrorCode`. Caller cancellation throws standard `OperationCanceledException`.

| `OcriaErrorCode` | Typical HTTP Status | Cause | Recommended Action |
| --- | --- | --- | --- |
| `InvalidOptions` | `400 Bad Request` | Invalid page range, thread count, or limit configuration | Fix caller options before retrying |
| `UnsupportedFormat` | `415 Unsupported Media Type` | Input stream signature is not PDF, PNG, JPEG, WebP, TIFF, or BMP | Reject unsupported upload |
| `CorruptDocument` | `422 Unprocessable Entity` | Truncated, malformed, or undecodable PDF/image payload | Return validation error; do not retry blindly |
| `InputLimitExceeded` | `413 Payload Too Large` | Exceeded `MaxInputBytes`, `MaxPageCount`, `MaxImagePixels`, or `PerDocumentTimeout` | Reject oversized payload or adjust configured limits |
| `ModelArtifactMissing` | `503 Service Unavailable` | Required local model/charset file absent | Run `ocria models pull --dir <dir>` |
| `ModelArtifactIntegrityFailed` | `503 Service Unavailable` | Local file SHA-256 mismatch against pinned manifest | Re-provision clean verified model artifacts |
| `IncompatibleModelManifest` | `503 Service Unavailable` | Unsupported manifest schema version or unsafe entry | Align local manifest with SDK-supported version |
| `InferenceFailed` | `500 Internal Server Error` | ONNX Runtime execution error | Inspect stage telemetry and platform runtime libraries |
| `UnsupportedOperation` | `501 Not Implemented` | Feature or platform capability unavailable | Check [Platform Dependencies](platform-dependencies.md) |
| `OperationCancelled` | `499 Client Closed Request` | Caller cancelled via `CancellationToken` | Propagate cancellation cleanly |
