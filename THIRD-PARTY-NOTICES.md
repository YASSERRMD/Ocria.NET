# Third-Party Notices and Licensing Gate

This repository contains original source code for **Ocria.NET**.

## SDK Code License Status

- The root [LICENSE](LICENSE) file carries the **Apache License, Version 2.0** initialized by the repository owner.
- Final SDK license expression, package identifier, and commercial distribution clearance remain subject to the owner release gate before any public NuGet release.

## Upstream Model Weights (Separate License Terms)

Ocria.NET targets the **OCRia-nano-1** model family:

- Model card: https://huggingface.co/llamaindex/OCRia-nano-1
- Model files: https://huggingface.co/llamaindex/OCRia-nano-1/tree/main
- Model weights license: https://huggingface.co/llamaindex/OCRia-nano-1/blob/main/LICENSE

Important licensing boundaries:

1. **Separate terms:** OCRia-nano-1 model weights are governed by their own license, which is separate from the Apache-2.0 license of LiteParse and this SDK repository.
2. **No bundled weights:** Model weights are never committed to Git, bundled in NuGet packages, or embedded in container images without explicit authorization.
3. **BYOM is not a license bypass:** Requiring users to supply their own model files (BYOM) is a packaging boundary only; commercial, competitive, and redistribution terms of the upstream model license must still be reviewed and cleared prior to enterprise deployment or public distribution.
4. **No silent substitution:** If upstream model licensing blocks a release or deployment gate, that gate must stop and document the restriction rather than substituting another model.

## Upstream Reference Software

- **LiteParse** (`https://github.com/run-llama/liteparse`) — Apache License 2.0. Used as a parity reference and CLI test oracle only. Any ported preprocessing, decoding, or layout logic introduced in later phases must retain upstream copyright and license notices here and in source headers where applicable.

## Current Phase 01 Package Dependencies

### Runtime / Library Packages (`src/`)

None in Phase 01 (Foundation). `Ocria.NET`, `Ocria.NET.Onnx`, `Ocria.NET.Documents`, and `Ocria.NET.Cli` have zero external NuGet dependencies in Phase 01. Runtime dependencies (such as ONNX Runtime, PDF rendering, PDF text extraction, and image decoding) will be audited and recorded here in the phases that introduce them.

### Test Packages (`tests/Ocria.NET.UnitTests/`)

| Package | Version | License | Purpose |
| --- | --- | --- | --- |
| `Microsoft.NET.Test.Sdk` | `18.12.0` | MIT | .NET test host and VSTest integration |
| `xunit` | `2.9.3` | Apache-2.0 | Unit test framework |
| `xunit.runner.visualstudio` | `3.1.5` | Apache-2.0 | VSTest adapter for xUnit |
| `coverlet.collector` | `10.1.1` | MIT | Code coverage collector |

*(Exact transitive dependency notices and SBOM generation will be finalized at the release gate.)*
