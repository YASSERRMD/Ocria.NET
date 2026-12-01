# Comprehensive Testing Phase Report (T1–T9)

## Executive Summary

All nine testing phases defined in [testing-plan.md](testing-plan.md) were executed end-to-end against **Ocria.NET** across `.NET 8` (`net8.0`) and `.NET 10` (`net10.0`), exercising both offline contract/hostile-input/HTTP/CLI paths and real local **OCRia-nano-1** (`v1.0.0`, revision `e11dd1bc9fd346baaa8aa619f735341673ff6578`) ONNX inference with zero Python and zero network access during inference.

- **Total test executions (local `osx-arm64`, Apple M4):** **118/118 passed on `net10.0`** and **118/118 passed on `net8.0`** (**236 total executions, 0 failed, 0 skipped**).
- **Defects discovered and fixed during testing:** **2** (both resolved with automated regression tests).
- **Formatting / Build / Vulnerabilities:** 0 formatting diffs, 0 warnings, 0 errors, **0 vulnerable packages** across all 10 projects.

## Real Defects Discovered and Fixed

1. **Native PDF ascender/descender word splitting & ligatures (`NativePdfTextAdapter`):**
   - *Symptom:* Quantizing `BoundingBox.Top` to 4pt bands placed short words (`"a"`, `"page"`) on a separate visual line from tall words (`"This"`, `"contains"`), and preserved raw `ﬁ` ligatures in `NormalizedText`.
   - *Fix:* Replaced top-band rounding with vertical Y-overlap visual line clustering (`BelongsToVisualLine`), assigned `LineId` per visual line, and applied `NormalizationForm.FormKC` to `NormalizedText` (preserving `RawText`).
   - *Verification:* `NativePdf_PreservesExactVisualLinesAndNormalizesLigatures` asserts exact `0.0000` CER/WER on `digital_multipage.pdf`.
2. **180-degree upside-down page recovery (`OcriaDocumentParser`):**
   - *Symptom:* `router.onnx` computed `PageRoutingDecision.FlipPage180`, but `OcriaDocumentParser.ParseOcrPage` did not rotate upside-down pages before recognition.
   - *Fix:* When `routing.FlipPage180` is `true`, rotate the page 180° via `OcriaImageOps.Rot90CounterClockwise(pixels, 2)`, re-detect/re-crop/re-route, update `CoordinateSpace.RotationDegrees`, and emit an informational `ParseDiagnostic`.
   - *Verification:* `UpsideDown180DegreePage_AutomaticallyRecoversAndMeetsCerThreshold` achieved **CER = 0.0000, WER = 0.0000** on `english_rotated_180.png`.

## Phase-by-Phase Execution Results (T1–T9)

| Phase | Suite / Command | Executed Cases | Measured Outcome | Status |
| --- | --- | --- | --- | --- |
| **T1: Multi-Format, Ranges & Geometry** | `MultiFormatAndRangeTests` | PNG, JPEG, WebP, BMP, blank PNG, 180° PNG, Cyrillic PNG, format mismatch, PDF ranges (`1..1`, `2..2`, out-of-range), native PDF lines | **12/12 passed** (`net8.0` & `net10.0`); exact native PDF line text | Pass |
| **T2: Orientation & 180° Flip Recovery** | `OrientationAndMultilingualTests` | `english_rotated_180.png` (real `det.onnx` + `router.onnx` + `rec_latin.onnx`) | `rotation=180`, **CER = 0.0000, WER = 0.0000**, informational diagnostic emitted | Pass |
| **T3: Multilingual & Multi-Format OCR** | `OrientationAndMultilingualTests` + `OcrAccuracyParityTests` | English (PNG/JPG/WebP/BMP), Arabic RTL + digits, Cyrillic + digits, 2-page PDFium OCR, blank page | PNG/JPG/WebP/BMP/Arabic/PDF OCR: **CER = 0.0000**; Cyrillic: **CER = 0.0152** (routed to `latin` European charset); Blank page: 0 items | Pass |
| **T4: Schema v1.0.0 & Export Conformance** | `SchemaAndExportConformanceTests` + `TableStructureParityTests` | Root & `BoundingBox` strict property checks, `schemaVersion == "1.0.0"`, pipe escaping, list/heading/multi-page export, 4x4 TableNet | **100% schema conformance**; TableNet **4x4 exact (16/16 cells, F1 = 1.0000)** | Pass |
| **T5: CLI End-to-End Subprocess** | `CliEndToEndTests` | Usage/unknown/missing-file exit codes, offline native PDF JSON/Markdown/page-range, real `models verify` (14 artifacts) & `parse` table Markdown | **4/4 passed** (`net8.0` & `net10.0`) | Pass |
| **T6: ASP.NET Core HTTP Integration** | `AspNetCoreHttpTests` | Real loopback Kestrel server: `GET /health`, `POST /parse` JSON/Markdown, `415` redaction, `422` corrupt PDF, real OCR table upload | **2/2 passed** (`net8.0` & `net10.0`), zero secret text in error ProblemDetails | Pass |
| **T7: Concurrency, Determinism & Soak** | `StressAndDeterminismTests` | 20 concurrent native PDFs; 12 concurrent real OCRia parses (3 fixtures x 4 repeats, `MaxConcurrentDocuments=2`); 20-doc soak | **100% bit-for-bit JSON determinism**; 20-doc soak managed heap delta **-0.16 MB** (`3.51 MB -> 3.35 MB`) | Pass |
| **T8: Fault Injection & Security** | `FaultInjectionTests` + `HostileInputSecurityTests` | 1-byte tampered artifact SHA-256 rejection, missing required artifact, corrupt manifest JSON, double-dispose & post-dispose safety, pixel bombs, oversize non-seekable streams, path traversal | **18/18 passed** (`net8.0` & `net10.0`), all fail closed with exact `OcriaErrorCode` | Pass |
| **T9: Packaging, Consumer & Security Audit** | Full solution build, test, pack, `inspect-packages.sh`, `verify-local-packages.sh`, vulnerability scan | 3 `.nupkg` + 3 `.snupkg`, native asset audit, isolated external consumer with real OCRia inference, `dotnet list package --vulnerable` | **118/118 tests passed** (`net10.0` & `net8.0`), **0 warnings**, **0 errors**, **0 vulnerable packages**, external consumer passed Native PDF + Real Table + Real Arabic/RTL | Pass |

## Verification Command Summary

```bash
dotnet restore Ocria.NET.sln --locked-mode
dotnet format Ocria.NET.sln --verify-no-changes --no-restore
dotnet build Ocria.NET.sln -c Release --no-restore
dotnet test Ocria.NET.sln -c Release --no-build
dotnet pack src/Ocria.NET/Ocria.NET.csproj -c Release --no-build -o artifacts/packages
dotnet pack src/Ocria.NET.Documents/Ocria.NET.Documents.csproj -c Release --no-build -o artifacts/packages
dotnet pack src/Ocria.NET.Onnx/Ocria.NET.Onnx.csproj -c Release --no-build -o artifacts/packages
./scripts/inspect-packages.sh artifacts/packages
./scripts/verify-local-packages.sh artifacts/packages .ocria-cache/ocria-nano-1
dotnet list Ocria.NET.sln package --vulnerable --include-transitive
```

All commands exited with status `0`.
