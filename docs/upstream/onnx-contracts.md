# OCRia-nano-1 ONNX Input/Output Contracts

All tensor names, data types, symbolic dimensions, opsets, and metadata properties below were inspected directly from the pinned `llamaindex/OCRia-nano-1` artifacts at revision `e11dd1bc9fd346baaa8aa619f735341673ff6578` (`v1.0.0`).

## Model Summary

| Model | IR Version | Opset | Inputs | Outputs | Notes |
| --- | --- | --- | --- | --- | --- |
| `det.onnx` | 8 | `ai.onnx:17` | `x`: `FLOAT[N, 3, H, W]` | `prob`: `FLOAT[N, 1, h, w]` | Companion `det.meta.json`: `{"thresh": 0.55}` |
| `router.onnx` | 8 | `ai.onnx:17` | `x`: `FLOAT[N, 1, 32, 512]` | `group`: `FLOAT[N, 4]`, `flip`: `FLOAT[N, 2]` | Script groups ordered `["latin", "cjk", "rtl", "world"]` |
| `rec_latin.onnx` | 8 | `ai.onnx:17` | `x`: `FLOAT[N, 1, 32, W]` | `ids`: `INT64[N, T]`, `conf`: `FLOAT[N, T]` | Quantized (`onnxruntime.quant`); `rec_latin.charset.json` (791 entries) |
| `rec_cjk.onnx` | 8 | `ai.onnx:17` | `x`: `FLOAT[N, 1, 32, W]` | `ids`: `INT64[N, T]`, `conf`: `FLOAT[N, T]` | `rec_cjk.charset.json` (6,213 entries) |
| `rec_rtl.onnx` | 8 | `ai.onnx:17` | `x`: `FLOAT[N, 1, 32, W]` | `ids`: `INT64[N, T]`, `conf`: `FLOAT[N, T]` | `rec_rtl.charset.json` (323 entries); `rec_rtl.meta.json`: `{"visual_rtl": true}` |
| `rec_world.onnx` | 8 | `ai.onnx:17` | `x`: `FLOAT[N, 1, 32, W]` | `ids`: `INT64[N, T]`, `conf`: `FLOAT[N, T]` | `rec_world.charset.json` (1,711 entries) |
| `tablenet.onnx` | 8 | `ai.onnx:17` | `feats`: `FLOAT[1, N, 68]`, `mask`: `BOOL[1, N]`, `pairf`: `FLOAT[1, N, N, 2]`, `image`: `FLOAT[1, 1, H, W]`, `boxes`: `FLOAT[1, N, 4]`, `valid`: `FLOAT[1, 2]` | `node`: `FLOAT[1, N, 2]`, `pair`: `FLOAT[1, P, N, N]`, `cls`: `FLOAT[1, N, 13]` | Embedded ONNX metadata key `liteparse.tablenet` |

## Detailed Embedded Metadata

### `rec_latin.onnx`

- `onnx.infer`: `onnxruntime.quant`
- `onnx.quant.pre_process`: `onnxruntime.quant`

### `tablenet.onnx`

- `liteparse.tablenet`:
  ```json
  {
    "cfg": {
      "d": 256,
      "layers": 6,
      "heads": 4,
      "pair_d": 48,
      "stack_feats": true,
      "rule_feats": true,
      "layout": true,
      "n_cls": 13,
      "img": {
        "c": 64,
        "xattn": 2
      }
    },
    "feat_dim": 68
  }
  ```

## CTC Token Indexing Convention

All four recognizer models emit in-graph greedy CTC outputs:

- `ids[b, t] == 0` represents the CTC blank token.
- `ids[b, t] > 0` maps to `charset[ids[b, t] - 1]`.
- `conf[b, t]` is the per-timestep probability emitted by the model.
- Output timestep stride (`W / T`, observed as `4` or `8` depending on recognizer) is probed once per session using a `[1, 1, 32, 64]` probe tensor.
