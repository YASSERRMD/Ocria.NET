# Third-Party Notices and Licensing Gate

This repository contains original source code for **Ocria.NET**.

## SDK Code License Status

- The root [LICENSE](LICENSE) file carries the **Apache License, Version 2.0** initialized by the repository owner.
- Final SDK license expression, package identifier, and commercial distribution clearance remain subject to the owner release gate before any public NuGet release.

## Upstream Model Weights (Separate License Terms)

Ocria.NET targets the **OCRia-nano-1** model family pinned at revision `e11dd1bc9fd346baaa8aa619f735341673ff6578` (`v1.0.0`):

- Model card: https://huggingface.co/llamaindex/OCRia-nano-1
- Pinned files: https://huggingface.co/llamaindex/OCRia-nano-1/tree/e11dd1bc9fd346baaa8aa619f735341673ff6578
- Model weights license: https://huggingface.co/llamaindex/OCRia-nano-1/blob/e11dd1bc9fd346baaa8aa619f735341673ff6578/LICENSE

Verified license summary (`OCRia-nano-1 MODEL LICENSE`, Licensor: LlamaIndex, Inc., modified AI Pubs Open RAIL-M License v0.1):

1. **Separate terms:** OCRia-nano-1 model weights are governed by the `OCRia-nano-1 MODEL LICENSE`, separate from the Apache-2.0 license of LiteParse and this SDK repository.
2. **Attachment A commercial and competitive restrictions:** Use, reproduction, modification, or distribution of the Model or Output is prohibited:
   - For any purpose (other than personal use or Research Purposes) if you, your employer, or affiliated entity generated more than **US $2,000,000** in gross revenue in the prior year;
   - For any purpose (other than personal use or Research Purposes) if you, your employer, or affiliated entity has raised more than **US $2,000,000** in total equity or debt funding from any source;
   - To provide, or as part of, a **Competing Service**, regardless of revenue or funding (except for Research Purposes).
   - Commercial and broader use licenses are available directly from LlamaIndex: https://www.llamaindex.ai/contact.
3. **No bundled weights:** Model weights are never committed to source control, bundled in NuGet packages, or embedded in container images without explicit authorization.
4. **BYOM is not a license bypass:** Requiring users to provision their own model files (BYOM) is a packaging boundary only; commercial, competitive, and redistribution terms of the upstream model license must still be reviewed and cleared prior to enterprise deployment or public distribution.
5. **No silent substitution:** If upstream model licensing blocks a release or deployment gate, that gate must stop and document the restriction rather than substituting another model.

## Upstream Reference Software

- **LiteParse** (`https://github.com/run-llama/liteparse`, pinned reference commit `820d7ded1c59168d88a3f1a8376ebae90e39012e`) — Apache License 2.0, Copyright LlamaIndex, Inc. Used as the parity reference and preprocessing/decoding/layout specification. Any ported algorithms retain upstream attribution notices.

## Package Dependencies

### Runtime / Library Packages (`src/`)

| Package | Version | License | Module | Purpose |
| --- | --- | --- | --- | --- |
| `Microsoft.Extensions.DependencyInjection.Abstractions` | `8.0.2` | MIT | `Ocria.NET.Onnx`, `Ocria.NET.Documents` | Dependency injection registration extensions |
| `Microsoft.ML.OnnxRuntime` | `1.32.0` | MIT | `Ocria.NET.Onnx` | Local CPU ONNX model inference |
| `SkiaSharp` | `4.158.0` | MIT | `Ocria.NET.Documents` | Cross-platform PNG/JPEG/WebP/TIFF/BMP image decoding |
| `SkiaSharp.NativeAssets.Linux.NoDependencies` | `4.158.0` | MIT | `Ocria.NET.Documents` | Self-contained Linux native SkiaSharp library |
| `PDFtoImage` | `5.4.0` | MIT (PDFium: Apache-2.0 / BSD-3) | `Ocria.NET.Documents` | Cross-platform PDFium page rasterization |
| `PdfPig` | `0.1.16` | Apache-2.0 | `Ocria.NET.Documents` | Pure managed native PDF text extraction |

`Ocria.NET` (core contracts) remains dependency-free.

### Sample and Test Packages (`samples/`, `tests/`)

| Package | Version | License | Purpose |
| --- | --- | --- | --- |
| `Microsoft.Extensions.DependencyInjection` | `8.0.1` | MIT | Console sample and integration test DI container |
| `Microsoft.NET.Test.Sdk` | `18.12.0` | MIT | .NET test host and VSTest integration |
| `xunit` | `2.9.3` | Apache-2.0 | Unit, integration, and parity test framework |
| `xunit.runner.visualstudio` | `3.1.5` | Apache-2.0 | VSTest adapter for xUnit |
| `coverlet.collector` | `10.1.1` | MIT | Code coverage collector |
