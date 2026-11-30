# Upstream Parity Notes (Detection and Routing)

Comparison against pinned `run-llama/liteparse` (`820d7ded1c59168d88a3f1a8376ebae90e39012e`, Apache-2.0) running pinned `llamaindex/OCRia-nano-1` (`v1.0.0`, `e11dd1bc9fd346baaa8aa619f735341673ff6578`).

## Aligned Behavior

- **Image operations (`OcriaImageOps`):** Uses the same 14-bit fixed-point BT.601 grayscale conversion, `INTER_AREA` / `INTER_LINEAR` resampling with round-ties-to-even, 3x3 Gaussian-eliminated perspective homography, 32x32 fixed-point bicubic warp table (`INTER_CUBIC` + `BORDER_REPLICATE`), 4-connected component extraction, convex-hull `MinAreaRect`, and `BoxPoints`.
- **Detector (`OcriaDetector` / `DetectorPostprocessor`):** Uses `det.meta.json` threshold (`0.55`), `minScore = 0.6`, `shrinkRatio = 0.3`, collinear merge `0.6`, and 8 px band reading-order sort.
- **Line crop (`LineCropExtractor`):** Perspective-warps each quad and rotates vertical crops (`h / w >= 1.5`) counter-clockwise by 90 degrees.
- **Router (`OcriaScriptRouter` / `ScriptRoutingPolicy`):** Uses height `32`, tiled width `512`, batch size `64`, softmax over `["latin", "cjk", "rtl", "world"]` + `flip`, width-weighted page share (`OTHER_SHARE = 0.65`), wide-line override (`pMax > 0.9`, `aspect >= 4.0`), and 180-degree flip vote (`crops >= 3`, `vote > 0.7`).

## Known Differences (Phase 04)

1. **Single-pass default detection:** Phase 04 runs the primary `longSide = 1600` detection pass. Adaptive multi-scale broadsheet re-detection, dense-page tiling (`--with-tiling`), and faint short-token recovery are not yet enabled in Phase 04.
2. **Thread pool configuration:** `OcriaOnnxSessionFactory` uses deterministic sequential execution (`ExecutionMode.ORT_SEQUENTIAL`) with bounded default intra-op threads (`min(ProcessorCount, 4)`) and spin-waiting disabled to avoid over-subscription.

## Measured Local Stage Observations (Phase 04)

Measured on macOS 26.5 (`osx-arm64`), `.NET 10.0.10`, `Microsoft.ML.OnnxRuntime 1.32.0`, `OCRia-nano-1@1.0.0` (`e11dd1bc9fd346baaa8aa619f735341673ff6578`), CPU deterministic mode:

| Fixture | Dimensions | Detected Lines | Router Classification | Detector Timing | Router Timing |
| --- | --- | ---: | --- | --- | --- |
| `english_sample.png` | 900x420 | 4 | `dom=Latin`, `flip=false` | Cold: 30.60 ms (prep 7.13 ms, infer 13.92 ms, post 9.54 ms); Warm (n=5): p50 9.81 ms (min 7.87 ms, max 11.60 ms) | 0.9 ms |
| `arabic_sample.png` | 900x360 | 3 | `lines=[Rtl, Rtl, Latin]`, `flip=false` | Infer: 8.6 ms (warm session) | 0.8 ms |

*(Full benchmark corpus latency/memory/accuracy metrics are deferred to Phase 08.)*
