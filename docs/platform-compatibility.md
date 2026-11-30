# Platform Compatibility Matrix

Ocria.NET advertises support **only** for Runtime Identifiers (RIDs) with executed build, native-asset, and test verification evidence.

## Verified Platform Matrix

| RID | Architecture | CI Runner / Host | `.NET 8` & `.NET 10` | Native Assets Verified | Real OCRia Model Verification | Status |
| --- | --- | --- | --- | --- | --- | --- |
| `win-x64` | x64 | GitHub Actions `windows-latest` | Yes | SkiaSharp, PDFium (`PDFtoImage`), ONNX Runtime `SessionOptions` | Offline unit, ingestion, and integration tests verified in CI (`PR #4`–`PR #8`); real model inference requires locally provisioned `OCRia-nano-1` weights | **Verified (CI offline + native load)** |

## Windows x64 Verification Notes

- Verified across `net8.0` and `net10.0` on GitHub Actions `windows-latest` (`Build, Test, and Pack (windows-latest)` passing on PRs #4, #5, #6, #7, and #8).
- `SkiaImageDecoder` (`SkiaSharp 4.158.0`), `PdfRenderAdapter` (`PDFtoImage 5.4.0` / PDFium), and `OcriaOnnxSessionFactory` (`Microsoft.ML.OnnxRuntime 1.32.0`) load natively without manual DLL installation.
- Consumer package smoke test installs packed `Ocria.NET` packages from the local feed and executes cleanly on Windows x64.
