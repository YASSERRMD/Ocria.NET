# Supported Scripts, Recognition Models, and Limitations

Ocria.NET routes each detected text line across the four pinned `llamaindex/OCRia-nano-1` (`v1.0.0`, `e11dd1bc9fd346baaa8aa619f735341673ff6578`) CTC line recognizers.

## Recognizer Inventory

| Script Group | ONNX Model | Dictionary File | Vocabulary Size | Probed Stride | Visual RTL Flag |
| --- | --- | --- | ---: | ---: | --- |
| `Latin` | `rec_latin.onnx` | `rec_latin.charset.json` | 791 | 4 | `false` |
| `Cjk` | `rec_cjk.onnx` | `rec_cjk.charset.json` | 6,213 | 8 | `false` |
| `Rtl` | `rec_rtl.onnx` | `rec_rtl.charset.json` + `rec_rtl.meta.json` | 323 | 4 | `true` |
| `World` | `rec_world.onnx` | `rec_world.charset.json` | 1,711 | 4 | `false` |

## Verified Multilingual Results (Phase 05)

Measured locally on macOS arm64 (`.NET 10.0.10`, `Microsoft.ML.OnnxRuntime 1.32.0`, `OCRia-nano-1@1.0.0`):

- **`english_sample.png`:** All 4 lines recognized with 0 character errors (including `0123456789` and punctuation).
- **`arabic_sample.png`:** Both Arabic RTL lines (`مرحبا بكم في اختبار اوكريا 2026`, `تقرير المستند الرقمي رقم 12345`) and the bilingual Latin line (`Bilingual English and Arabic Line 9876`) recognized with 0 character errors; RTL letter order and embedded LTR digits (`2026`, `12345`, `9876`) preserved.
- **`table_sample.png`:** Heading and all 4x4 table rows/values (`Quarterly Summary Table`, `Region/Quarter/Units/Status`, `1240`, `985`, `1510`) recognized accurately.

## Known Limitations

- **RTL word bounding boxes:** Consistent with upstream `run-llama/liteparse`, `rec_rtl.onnx` emits characters in visual order which `RtlBidiReorderer` reorders to logical Unicode order; per-word horizontal CTC spans are therefore omitted on visual-RTL lines rather than fabricated.
- **Bidirectional complexity:** `RtlBidiReorderer` implements an RTL-base level-1/level-2 visual-to-logical reorderer suitable for Arabic/Hebrew lines with embedded digits, Latin identifiers, and paired ASCII brackets. Deeply nested Unicode isolate/override control characters (LRI/RLI/FSI/PDI) are not specially modeled.
- **CJK and World corpus coverage:** Both `rec_cjk.onnx` (stride 8, 6,213 tokens) and `rec_world.onnx` (stride 4, 1,711 tokens) are loaded, probed, and wired into `OcriaRecognizerSet`; expanded multilingual CJK/Cyrillic/Devanagari accuracy benchmarking is planned for Phase 08.
- **Low-confidence script rescue:** Automatic second-pass rescue of low-confidence Latin readings with alternate script recognizers is deferred to Phase 07 pipeline assembly.
