# Security and License Audit

## Vulnerability Scan Result

Command executed across all 10 projects in `Ocria.NET.sln` (`net8.0` and `net10.0`):

```bash
dotnet list Ocria.NET.sln package --vulnerable --include-transitive
```

Result: **0 known vulnerable packages** across `Ocria.NET`, `Ocria.NET.Onnx`, `Ocria.NET.Documents`, `Ocria.NET.Cli`, `Ocria.NET.Sample.Console`, `Ocria.NET.Sample.AspNetCore`, `Ocria.NET.UnitTests`, `Ocria.NET.IntegrationTests`, `Ocria.NET.ParityTests`, and `Ocria.NET.Benchmarks`.

## Production Package Dependency and License Inventory

### `Ocria.NET` (Core Contracts)

- **Direct & transitive NuGet dependencies:** None (pure .NET BCL).

### `Ocria.NET.Onnx` (ONNX Inference Runtime)

| Package | Version | Kind | License | Notes |
| --- | --- | --- | --- | --- |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | `8.0.2` | Direct | MIT | DI registration extensions |
| `Microsoft.ML.OnnxRuntime` | `1.32.0` | Direct | MIT | Native ONNX Runtime CPU execution |
| `Microsoft.ML.OnnxRuntime.Managed` | `1.32.0` | Transitive | MIT | Managed bindings |
| `System.Numerics.Tensors` | `9.0.0` | Transitive | MIT | Tensor primitives |

### `Ocria.NET.Documents` (PDF & Image Ingestion)

| Package | Version | Kind | License | Notes |
| --- | --- | --- | --- | --- |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | `8.0.2` | Direct | MIT | DI registration extensions |
| `PdfPig` | `0.1.16` | Direct | Apache-2.0 | Native PDF text layer extraction |
| `PDFtoImage` | `5.4.0` | Direct | MIT | PDF rasterization wrapper |
| `bblanchon.PDFium.Linux` | `152.0.7961` | Transitive | Apache-2.0 / BSD-3-Clause | Native PDFium (`linux-x64`) |
| `bblanchon.PDFium.macOS` | `152.0.7961` | Transitive | Apache-2.0 / BSD-3-Clause | Native PDFium (`osx-arm64`) |
| `bblanchon.PDFium.Win32` | `152.0.7961` | Transitive | Apache-2.0 / BSD-3-Clause | Native PDFium (`win-x64`) |
| `SkiaSharp` | `4.158.0` | Direct | MIT | Image decoding & EXIF normalization |
| `SkiaSharp.NativeAssets.Linux.NoDependencies` | `4.158.0` | Direct | MIT | Linux native Skia without `libfontconfig1` |
| `SkiaSharp.NativeAssets.macOS` | `4.158.0` | Transitive | MIT | macOS native Skia |
| `SkiaSharp.NativeAssets.Win32` | `4.158.0` | Transitive | MIT | Windows native Skia |

## Upstream Model Licensing Disposition

- **SDK source code (`Ocria.NET`, `Ocria.NET.Onnx`, `Ocria.NET.Documents`):** Apache License 2.0 ([LICENSE](../LICENSE)). Zero model weights are bundled in NuGet packages or committed to the repository.
- **Upstream reference algorithms:** Ported from `run-llama/liteparse` (`820d7ded1c59168d88a3f1a8376ebae90e39012e`), Apache License 2.0.
- **Upstream model weights (`llamaindex/OCRia-nano-1`, `v1.0.0`, `e11dd1bc9fd346baaa8aa619f735341673ff6578`):** Governed by the separate `OCRia-nano-1 MODEL LICENSE` (Modified Open RAIL-M v0.1). Attachment A imposes commercial restrictions for organizations with > USD 2,000,000 gross revenue or funding and restricts Competing Services. Enterprise consumers must review [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md) and obtain appropriate rights from LlamaIndex before production deployment.

## Security Findings Disposition

| Control | Verification | Status |
| --- | --- | --- |
| Silent model download prevention | `MissingModelDirectory_FailsClosedOnOcrDocumentWithoutSilentDownload` | Verified — fails closed with `ModelArtifactMissing` |
| Artifact SHA-256 verification | `ArtifactIntegrityVerifier` + `ModelDirectoryAndIntegrityTests` | Verified — fails closed with `ModelArtifactIntegrityFailed` |
| Manifest path traversal & non-HTTPS rejection | `HostileInputSecurityTests` (`../`, `/etc/passwd`, `http://`, `file:///`) | Verified — rejected with `IncompatibleModelManifest` |
| Pixel bomb protection (pre-allocation) | `CraftedPngPixelBomb_RejectedBeforeAllocation` (`100000x100000`) | Verified — rejected before bitmap allocation |
| Non-seekable oversize stream bound | `OversizedNonSeekableStream_AbortsEarlyAtMaxInputBytes` | Verified — aborts at `MaxInputBytes` |
| Magic-byte validation (ignores `FileNameHint`) | `SpoofedFileNameHint_DoesNotBypassMagicByteSnifferAndDoesNotLeakSecretText` | Verified — rejected with `UnsupportedFormat` |
| Truncated / corrupt inputs | `TruncatedOrEmptyPayloads_RejectedCleanly` | Verified — fails closed with typed `OcriaException` |
| Document text redaction in errors/diagnostics | Verified in `HostileInputSecurityTests` and `RealEndToEndConsumerTests` | Verified — zero document text in exception messages or `ParseDiagnostic` |
| Bounded concurrency & timeout cancellation | `BoundedConcurrency_EnforcesMaxConcurrentDocuments`, `Timeout_ThrowsInputLimitExceededWithoutLeakingDocumentText`, `Cancellation_PropagatesAndRecordsCancelledTelemetry` | Verified |
| Hard boundary check (no LLM, Python, cloud, or `DocumentExtract.NET`) | `ContractBoundaryTests` | Verified |
