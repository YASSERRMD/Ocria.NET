# AGENTS.md

Repository guidance for automated coding agents working on **Ocria.NET**.

## Mission and Hard Boundaries

- Build a standalone, independently versioned, **OCRia-nano-1-only** .NET SDK (`net8.0;net10.0`).
- **Never** add LLM dependencies, invoice-specific extraction logic, Python runtime requirements, cloud inference dependencies, or references to `DocumentExtract.NET`.
- **Never** include `temp/`, model weights (`*.onnx`, `*.bin`, `*.safetensors`), secrets, private documents, or generated artifacts in repository deliverables.
- **Never** download models silently on library construction or inference. Model acquisition must be explicit and SHA-256 verified against a pinned manifest.
- **Never** fabricate OCR outputs, confidence scores, table spans, benchmark numbers, or verification evidence.

## Verification Commands

Before reporting completion, run and record actual outputs for:

- `dotnet restore Ocria.NET.sln --locked-mode`
- `dotnet format Ocria.NET.sln --verify-no-changes --no-restore`
- `dotnet build Ocria.NET.sln -c Release --no-restore`
- `dotnet test Ocria.NET.sln -c Release --no-build`
- `dotnet pack Ocria.NET.sln -c Release --no-build -o artifacts/packages`
- `dotnet list Ocria.NET.sln package --vulnerable --include-transitive`

## Licensing Gate

- Respect the separation between SDK source code ([LICENSE](LICENSE)) and upstream `llamaindex/OCRia-nano-1` model weights ([THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)).
- Stop and report any licensing blocker instead of silently substituting models.
