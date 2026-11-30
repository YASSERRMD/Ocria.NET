# OCRia-nano-1 Preprocessing, Routing, Decoding, and Layout Reference

Derived from pinned `run-llama/liteparse` at commit `820d7ded1c59168d88a3f1a8376ebae90e39012e` (Apache License 2.0):

- `crates/liteparse/src/ocr/ocria/img.rs`
- `crates/liteparse/src/ocr/ocria/det.rs`
- `crates/liteparse/src/ocr/ocria/rec.rs`
- `crates/liteparse/src/ocr/ocria/mod.rs`
- `crates/liteparse/src/table_model/net.rs`
- `crates/liteparse/src/table_model/features.rs`
- `crates/liteparse/src/table_model/decode.rs`

## 1. Image Preprocessing

- **RGB to Grayscale (BT.601 14-bit fixed-point, matching OpenCV `COLOR_RGB2GRAY`):**
  `gray = (R * 4899 + G * 9617 + B * 1868 + 8192) >> 14`
- **Resampling:**
  - Downscaling: `INTER_AREA` box averaging / area-weighted linear taps.
  - Upscaling: `INTER_LINEAR` with pixel-center mapping and 11-bit fixed-point tap weights (`RESIZE_BITS = 11`).
- **Tensor Normalization:**
  - `value = (pixel_u8 / 127.5) - 1.0` (maps `[0, 255]` to `[-1.0, +1.0]`).
  - Padding value for recognizer right-padding is `+1.0` (white background).

## 2. Detector (`det.onnx`)

- Default parameters: `long_side = 1600`, `thresh = 0.55` (from `det.meta.json`), `min_score = 0.6`, collinear `merge = 0.6`, kernel `SHRINK = 0.3`.
- Resize page never enlarging (`s = min(long_side / max(H, W), 1.0)`), rounding both `H` and `W` to multiples of 32 (`>= 32`) using round-ties-to-even.
- Input tensor: NCHW RGB `FLOAT[1, 3, H, W]` normalized via `pixel / 127.5 - 1.0`.
- Output tensor: `prob` `FLOAT[1, 1, h, w]`, with `stride = H / h`.
- Post-processing:
  1. Threshold probability map at `prob > thresh`.
  2. Extract 4-connected components (`pixels >= 2`, mean probability `>= min_score`).
  3. Build pixel-cell hull points scaled by `stride`, compute minimum-area bounding rectangle.
  4. Identify vertical height side (`abs(((angle + 90) mod 180) - 90) < 45` → `h`, else `w`), expand both dimensions by `2 * SHRINK * (kernel_h / (1 - 2 * SHRINK))`.
  5. Map quad corners back to original image pixels, clamp to `[0, img.w]` and `[0, img.h]`, order corners `[TL, TR, BR, BL]`.
  6. Merge collinear neighboring boxes within `merge * line_h` and sort in reading-ish order (8 px row band, then left edge).
  7. Adaptive second pass (`min_h = 14`, `target_h = 22`, `max_side = 3200`, `quantile = 0.25`, `min_cover = 0.003`) for small print when enabled.

## 3. Script Router (`router.onnx`)

- Crops are converted to grayscale and resized to height `H = 32` (`min_w = 8`), then horizontally tiled/truncated to `ROUTER_W = 512`, normalized via `pixel / 127.5 - 1.0`.
- Input tensor: `FLOAT[N, 1, 32, 512]` (batched up to `64`).
- Outputs: `group` (`FLOAT[N, 4]`, softmax over `["latin", "cjk", "rtl", "world"]`) and `flip` (`FLOAT[N, 2]`, softmax index 1 = `P(upside_down)`).
- Page-level voting:
  - Width-weighted group shares determine dominant group `dom`; non-Latin `dom` requires `share[dom] > 0.65`, otherwise defaults to Latin (`0`).
  - Individual line overrides `dom` only when `max_prob > 0.9` and `crop.w >= 4.0 * crop.h`.
  - Page flip triggers when `crops.len() >= 3` and width-weighted `P(flip) > 0.7`.

## 4. Recognizers (`rec_latin`, `rec_cjk`, `rec_rtl`, `rec_world`)

- Crops converted to grayscale, resized to height `H = 32`, width clamped to `[8, 1280]` (`INTER_AREA` if `h > 32`, else `INTER_LINEAR`).
- Sorted by width, batched up to `32`, right-padded with `+1.0f` to next multiple of `128` px.
- Input tensor: `FLOAT[N, 1, 32, W_padded]`.
- Outputs: `ids` (`INT64[N, T]`) and `conf` (`FLOAT[N, T]`).
- Timestep limit per line: `t = min(line.w / stride, T)`.
- CTC collapse: emit `charset[c - 1]` whenever `c != 0 && c != prev`, accumulating `conf[k]`; line confidence is arithmetic mean of emitted step confidences (`0.0` if empty).
- RTL handling: when `visual_rtl == true` (`rec_rtl.meta.json`) and decoded text contains RTL codepoints (`U+0590..U+08FF` or `U+FB1D..U+FEFF`), reorder visual output to logical order with an RTL paragraph base level (Unicode BiDi algorithm).

## 5. Table & Layout Model (`tablenet.onnx`)

- Inputs:
  - `feats`: `FLOAT[1, N, 68]` per-unit geometric, font/height, stack, and ruling-line features.
  - `mask`: `BOOL[1, N]` valid unit mask.
  - `pairf`: `FLOAT[1, N, N, 2]` pairwise geometry features.
  - `image`: `FLOAT[1, 1, H, W]` (`1024x1024` grey-ink `[0, 1]` canvas, `white = 0`, top-left aligned).
  - `boxes`: `FLOAT[1, N, 4]` unit boxes normalized to the canvas.
  - `valid`: `FLOAT[1, 2]` real image extent as fraction of canvas `(w / 1024, h / 1024)`.
- Outputs:
  - `node`: `FLOAT[1, N, 2]` (`in_table`, `header` logits).
  - `pair`: `FLOAT[1, P, N, N]` pairwise logits (`same_table`, `same_row`, `same_col`, `same_cell`, plus optional `same_block`).
  - `cls`: `FLOAT[1, N, 13]` layout block class logits.
