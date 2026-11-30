# Ocria.NET Benchmarks

## Measured Baseline Run

All numbers below were measured by executing `Ocria.NET.ParityTests` and `Ocria.NET.Benchmarks` against locally provisioned, SHA-256 verified `llamaindex/OCRia-nano-1` (`v1.0.0`) weights with zero Python and zero network access during inference.

### Environment and Provenance

| Property | Measured Value |
| --- | --- |
| **Hardware** | Apple M4, 10 logical cores, 16 GB RAM (deterministic CPU execution) |
| **Operating System & RID** | `macOS 26.5.2` (`osx-arm64`) |
| **.NET Runtime / SDK** | `.NET 10.0.10` / SDK `10.0.302` (`Release` configuration) |
| **ONNX Runtime** | `Microsoft.ML.OnnxRuntime 1.32.0` (`1.32.0.0`) |
| **Model Repository & Version** | `llamaindex/OCRia-nano-1` `v1.0.0` |
| **Pinned Model Revision** | `e11dd1bc9fd346baaa8aa619f735341673ff6578` |
| **Pinned LiteParse Reference** | `run-llama/liteparse` `820d7ded1c59168d88a3f1a8376ebae90e39012e` |
| **Execution Configuration** | `DeterministicCpuExecution = true`, `InterOpNumThreads = 1`, `IntraOpNumThreads = default`, `VerifyArtifactHashes = true`, single-document warm loop (`10` iterations) |
| **Corpus** | `ocria-net-synthetic-v1` ([benchmarks/corpus-manifest.json](../benchmarks/corpus-manifest.json), Apache-2.0, 5 documents / 6 pages) |

## OCR Accuracy (CER and WER)

| Corpus ID | Format / Mode | Pages | Scripts | Declared Tolerance | Measured CER | Measured WER | Status |
| --- | --- | ---: | --- | --- | ---: | ---: | --- |
| `english-upright-png` | PNG / OCR | 1 | Latin | CER <= 0.02, WER <= 0.05 | **0.0000** | **0.0000** | Pass |
| `arabic-bilingual-rtl-png` | PNG / OCR | 1 | RTL + Latin | CER <= 0.05, WER <= 0.10 | **0.0000** | **0.0000** | Pass |
| `ruled-table-png` | PNG / OCR | 1 | Latin | CER <= 0.02, WER <= 0.05 | **0.0000** | **0.0000** | Pass |
| `digital-multipage-pdf-ocr` | PDF / `OcrOnly` (PDFium 300 DPI) | 2 | Latin | CER <= 0.02, WER <= 0.05 | **0.0000** | **0.0000** | Pass |
| `english-untagged-rotated-90-png` | PNG / OCR (untagged 90° sideways) | 1 | Latin | Known unsupported | **0.7808** | **2.1000** | Known limitation |

> **Honest Limitation Note:** `OCRia-nano-1` (`det.onnx` + `router.onnx`) handles upright text, 180-degree flipped pages, EXIF-rotated JPEGs, and PDF `/Rotate` metadata. Raw 90-degree sideways rasters without EXIF orientation metadata are outside the upstream router's 0°/180° orientation head and exhibit high error rates unless pre-rotated by the caller.

## Table Structure Accuracy (`tablenet.onnx`)

| Corpus ID | Expected Grid | Actual Grid | Exact Cells | Cell Precision | Cell Recall | Cell F1 | Mean Cell CER | Status |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | --- |
| `ruled-table-png` | 4 x 4 | 4 x 4 | 16 / 16 | **1.0000** | **1.0000** | **1.0000** | **0.0000** | Pass |

## Latency and Memory (`osx-arm64`, Apple M4)

- **Cold Startup (`WarmUpAsync` — SHA-256 verification + `det`/`router`/`tablenet` ONNX session initialization):** **1261.54 ms**

| Document | Pages | Cold First Run (ms) | Warm p50 (ms) | Warm p95 (ms) | Warm p99 (ms) | Mean Alloc (MB/doc) | Working Set (MB) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `english_sample.png` | 1 | 684.95 | 27.49 | 29.70 | 29.70 | 16.27 | 225.3 |
| `arabic_sample.png` | 1 | 27.02 | 21.68 | 23.56 | 23.56 | 13.72 | 253.4 |
| `table_sample.png` | 1 | 38.13 | 34.04 | 40.83 | 40.83 | 23.20 | 277.6 |
| `digital_multipage.pdf (Native)` | 2 | 170.86 | 1.04 | 1.18 | 1.18 | 0.62 | 283.9 |
| `digital_multipage.pdf (OcrOnly)` | 2 | 726.30 | 204.71 | 237.47 | 237.47 | 106.88 | 705.7 |

> Note: `Cold First Run` for `english_sample.png` includes lazy first-use initialization of `rec_latin.onnx` and JIT warmup; `arabic_sample.png` includes lazy `rec_rtl.onnx` initialization. `digital_multipage.pdf (OcrOnly)` includes 300 DPI PDFium rasterization of two US Letter pages (2550x3300 px each) plus full OCRia detection, routing, recognition, and TableNet inference.

## Reproducing Locally

```bash
dotnet run --project benchmarks/Ocria.NET.Benchmarks/Ocria.NET.Benchmarks.csproj \
  -f net10.0 -c Release -- <model-directory> tests/Fixtures 10

dotnet test tests/Ocria.NET.ParityTests/Ocria.NET.ParityTests.csproj \
  -f net10.0 -c Release --logger "console;verbosity=detailed"
```

## Platform Coverage

See [Platform Compatibility Matrix](platform-compatibility.md) and [Security and License Audit](security-and-license-audit.md).
