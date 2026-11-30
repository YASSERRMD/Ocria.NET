# Licensing and Model Reproducibility

## Pinned Upstream Artifacts

Ocria.NET pins exact upstream revisions in [docs/upstream/pinned-revisions.json](upstream/pinned-revisions.json) and exact artifact byte sizes and SHA-256 digests in [docs/upstream/ocria-nano-1-manifest.json](upstream/ocria-nano-1-manifest.json):

- **Model weights:** `llamaindex/OCRia-nano-1` tag `v1.0.0`, commit `e11dd1bc9fd346baaa8aa619f735341673ff6578`
- **Reference implementation:** `run-llama/liteparse` commit `820d7ded1c59168d88a3f1a8376ebae90e39012e` (Apache-2.0)

## Explicit Provisioning and Offline Verification

Ocria.NET **never** downloads model files silently during options creation, parser initialization, or inference.

To explicitly acquire verified OCRia-nano-1 artifacts into a local directory:

```bash
dotnet run --project src/Ocria.NET.Cli -- models pull --dir /path/to/ocria-nano-1
```

To verify an existing local directory completely offline against the pinned SHA-256 manifest:

```bash
dotnet run --project src/Ocria.NET.Cli -- models verify --dir /path/to/ocria-nano-1
```

During acquisition:

1. Each file is streamed to a temporary `.part` file with a strict byte ceiling equal to its pinned `sizeBytes`.
2. Incremental SHA-256 is computed while streaming and compared against the pinned 64-character lowercase hex digest before moving the file into place.
3. Any size or hash mismatch deletes the `.part` file and fails closed with `OcriaErrorCode.ModelArtifactIntegrityFailed`.
4. After all required artifacts pass, `ocria-manifest.json` is written to the target directory and re-verified.

## Licensing Gate Checklist

Before enterprise deployment or public distribution using OCRia-nano-1 weights:

- Review `OCRia-nano-1 MODEL LICENSE` Attachment A (revenue/funding > US $2M threshold and Competing Service restrictions) in [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md).
- Obtain commercial licensing clearance from LlamaIndex (`https://www.llamaindex.ai/contact`) if your usage falls outside personal, research, or permitted small-entity non-competing terms.
- Keep model weights outside source control, NuGet packages, and unauthorized container distributions.
