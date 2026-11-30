# Platform Compatibility Matrix

Ocria.NET advertises support **only** for Runtime Identifiers (RIDs) with executed build, native-asset, and test verification evidence.

## Verified Platform Matrix

| RID | Architecture | CI Runner / Host | `.NET 8` & `.NET 10` | Native Assets Verified | Real OCRia Model Verification | Status |
| --- | --- | --- | --- | --- | --- | --- |
| `win-x64` | x64 | GitHub Actions `windows-latest` | Yes | SkiaSharp, PDFium (`PDFtoImage`), ONNX Runtime `SessionOptions` | Offline unit, ingestion, and integration tests verified in CI (`PR #4`–`PR #8`); real model inference requires locally provisioned `OCRia-nano-1` weights | **Verified (CI offline + native load)** |
| `linux-x64` | x64 | GitHub Actions `ubuntu-latest` (glibc) | Yes | `SkiaSharp.NativeAssets.Linux.NoDependencies`, PDFium (`PDFtoImage`), ONNX Runtime `SessionOptions` | Offline unit, ingestion, and integration tests verified in CI (`PR #4`–`PR #8`); real model inference requires locally provisioned `OCRia-nano-1` weights | **Verified (CI offline + native load)** |
| `osx-arm64` | Arm64 | Apple M4 (`macOS 26.5.2`) & GitHub Actions `macos-latest` | Yes | SkiaSharp, PDFium (`PDFtoImage`), ONNX Runtime `1.32.0` | **Full real `OCRia-nano-1` v1.0.0 inference verified** (detector, router, 4 recognizers, TableNet, PDFium OCR, CER/WER/table parity, latency & memory benchmarks) | **Verified (Full real inference + CI)** |

## Windows x64 Verification Notes

- Verified across `net8.0` and `net10.0` on GitHub Actions `windows-latest` (`Build, Test, and Pack (windows-latest)` passing on PRs #4, #5, #6, #7, and #8).
- `SkiaImageDecoder` (`SkiaSharp 4.158.0`), `PdfRenderAdapter` (`PDFtoImage 5.4.0` / PDFium), and `OcriaOnnxSessionFactory` (`Microsoft.ML.OnnxRuntime 1.32.0`) load natively without manual DLL installation.
- Consumer package smoke test installs packed `Ocria.NET` packages from the local feed and executes cleanly on Windows x64.

## Linux x64 Verification Notes

- Verified across `net8.0` and `net10.0` on GitHub Actions `ubuntu-latest` (`Build, Test, and Pack (ubuntu-latest)` passing on PRs #4, #5, #6, #7, and #8).
- `SkiaSharp.NativeAssets.Linux.NoDependencies 4.158.0` eliminates the `libfontconfig1` runtime requirement on minimal Debian/Ubuntu containers.
- `PdfRenderAdapter` (PDFium) and `OcriaOnnxSessionFactory` (ONNX Runtime) load natively on glibc Linux x64 without extra apt packages.

## macOS arm64 Verification Notes

- Verified locally on Apple M4 (`osx-arm64`, 10 logical cores, 16 GB RAM, `.NET 10.0.10`, `ONNX Runtime 1.32.0`) across the entire offline and real-model test suite (`Ocria.NET.UnitTests`, `Ocria.NET.IntegrationTests`, `Ocria.NET.ParityTests`, and `Ocria.NET.Benchmarks`), plus GitHub Actions `macos-latest` CI.
- All 14 pinned `OCRia-nano-1` v1.0.0 artifacts verified by SHA-256 and executed locally with zero Python and zero network access during inference.

## Untested and Unadvertised Platforms

The following targets have **not** been tested and are **not advertised as supported** in `0.1.0`:

- `linux-arm64`, `linux-musl-x64` (Alpine), `linux-musl-arm64`
- `win-arm64`, `win-x86`
- `osx-x64` (Intel macOS)
- Mobile / browser targets (`android`, `ios`, `browser-wasm`)
- GPU / NPU ONNX execution providers (CUDA, DirectML, CoreML, TensorRT) — deterministic CPU execution is the only verified baseline.
