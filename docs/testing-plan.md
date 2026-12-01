# Comprehensive Testing Phase Plan (T1–T9)

This document defines the structured testing phases executed to validate **Ocria.NET** end-to-end across contracts, ingestion, ONNX inference, CLI execution, ASP.NET Core hosting, concurrency, determinism, security, and NuGet packaging.

## Testing Phases Overview

| Phase | Name | Scope | Execution Mode | Pass Criteria |
| --- | --- | --- | --- | --- |
| **T1** | Multi-Format Ingestion & Geometry | PNG, JPEG, WebP, BMP, blank page, digital/scanned PDF, `StartPage`/`EndPage` slicing, native PDF visual line grouping | Offline + Real Models | All declared formats decode cleanly; native PDF line grouping achieves exact text order; out-of-range slices rejected with `InvalidOptions` |
| **T2** | Orientation & 180° Flip Recovery | Upside-down 180° raster fixture processed by `router.onnx` flip vote + full page rotation recovery | Real Models | Automatic 180° flip recovery produces `CER <= 0.02` and `WER <= 0.05` with informational diagnostic |
| **T3** | Multilingual & Multi-Script OCR | Latin (`rec_latin`), Arabic RTL + embedded digits (`rec_rtl`), Cyrillic/World (`rec_world`), mixed bilingual | Real Models | Expected scripts routed and recognized accurately; RTL digits preserved |
| **T4** | Layout, Tables, Schema v1.0.0 & Export | Strict structural validation against `schemas/document-result.schema.json`, option toggles (`PreserveRawText`, `EnableLayoutAnalysis`, `EnableTableExtraction`), Markdown pipe/newline escaping | Offline | 100% schema conformance (`additionalProperties: false`, `schemaVersion == "1.0.0"`) and deterministic Markdown/text export |
| **T5** | CLI End-to-End Subprocess | Real `Ocria.NET.Cli` process invocations (`models verify`, `parse` across text/markdown/json, `--output`, `--pdf-mode`, `--start-page`/`--end-page`, `--no-tables`, invalid-arg exit codes) | Offline + Real Models | Exit code `0` on valid runs, non-zero structured errors on invalid inputs, exact formatted outputs |
| **T6** | ASP.NET Core HTTP Integration | Live loopback HTTP server running `samples/AspNetCore` (`GET /health`, `POST /parse` JSON/Markdown/text, `415`/`422`/`503` ProblemDetails) | Offline + Real Models | Exact HTTP status codes, content types, valid payloads, zero leaked document content in error responses |
| **T7** | Concurrency, Determinism & Soak Stress | High-contention parallel parsing under `MaxConcurrentDocuments`, bit-for-bit deterministic output verification, 20-run soak stability | Offline + Real Models | Zero race conditions, 100% deterministic repeated outputs, bounded memory behavior |
| **T8** | Fault Injection & Security Boundaries | 1-byte tampered artifact SHA-256 failure, malformed manifest JSON, missing required artifact, pixel bomb, oversize non-seekable stream, path traversal, double-dispose & post-dispose safety | Offline | All fault and hostile-input cases fail closed with exact `OcriaErrorCode` or `ObjectDisposedException` |
| **T9** | Packaging, Local-Feed Consumer & CI Matrix | Locked restore, format check, Release build, `.nupkg`/`.snupkg` audit, external local-feed consumer with real OCRia inference, vulnerability scan, GitHub Actions Linux/Windows/macOS matrix | Offline + Real Models + CI | 0 warnings, 0 errors, 0 vulnerabilities, 100% pass across local + 7/7 CI/Pack workflows |

## Verification Findings & Defect Tracking

Any defect uncovered during T1–T9 is fixed directly in source with a dedicated regression test and recorded in [testing-phase-report.md](testing-phase-report.md).
