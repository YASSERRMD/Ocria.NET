# Document JSON Field Mapping to Upstream OCRia / LiteParse

`Ocria.NET` owns and versions its document JSON schema (`schemas/document-result.schema.json`). The table below maps each SDK field to its upstream `run-llama/liteparse` (`820d7ded1c59168d88a3f1a8376ebae90e39012e`) and `llamaindex/OCRia-nano-1` (`v1.0.0`) origin.

| SDK JSON Field | Upstream Origin | Semantics |
| --- | --- | --- |
| `documentId` | SDK-owned (`DocumentIdGenerator`) | Deterministic ID derived from input SHA-256 |
| `contentSha256` | SDK-owned (`BoundedStreamReader`) | Lowercase SHA-256 hex digest of raw input stream |
| `schemaVersion` | SDK-owned (`OcriaSchemaVersions`) | Schema version string (`1.0.0` once frozen in Phase 09) |
| `pages[].pageIndex` / `pageNumber` | LiteParse page index (0-based / 1-based) | Page index in source document |
| `pages[].dimensions` | PDFium / SkiaSharp page dimensions | Exact width, height, and `CoordinateUnit` (`Pixels` or `Points`) |
| `pages[].coordinateSpace` | SDK-owned geometry descriptor | Explicit `unit`, `origin` (`TopLeft`/`BottomLeft`), `rotationDegrees` |
| `pages[].contentSource` | `ScannedPagePolicy` | `Ocr`, `NativeText`, `Hybrid`, or `Unknown` |
| `pages[].textItems[].rawText` | `CtcSequenceDecoder` / `PdfPig` | Unnormalized recognized or extracted text |
| `pages[].textItems[].normalizedText` | SDK text normalization | Whitespace-normalized representation |
| `pages[].textItems[].bounds` | `det.onnx` quad / `PdfPig` word box | Axis-aligned `{x, y, width, height}` in `coordinateSpace` |
| `pages[].textItems[].confidence` | `rec_*.onnx` `conf` output mean | `double?` in `[0, 1]`, or `null` for native PDF text / unavailable |
| `pages[].textItems[].script` | `router.onnx` `group` (`latin`/`cjk`/`rtl`/`world`) | Routed script label, or `null` when unavailable |
| `pages[].blocks[]` | `tablenet.onnx` `cls` (13 classes) + `same_block` | `LayoutBlock` list (`null` if layout disabled, `[]` if none found) |
| `pages[].tables[]` | `tablenet.onnx` `node` + `pair` (`same_table`/`row`/`col`/`cell`) | `TableResult` list (`null` if table extraction disabled, `[]` if none found) |
| `pages[].tables[].cells[].rowSpan` / `columnSpan` | `TableGridMapper` grid coverage | Actual spanned track count, or `null` when unsupported |
| `pages[].tables[].cells[].isHeader` | `tablenet.onnx` `node[:, 1]` (`header`) | `bool?` header classification |
| `provenance` | `OcriaModelManifest` + `ArtifactIntegrityVerifier` | Pinned model name, revision, manifest version, ORT version, SHA-256 digests |
