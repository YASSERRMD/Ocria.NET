# AGENTS.md

Repository guidance for automated coding agents working on **Ocria.NET**.

## Mission and Hard Boundaries

- Build a standalone, independently versioned, **OCRia-nano-1-only** .NET SDK (`net8.0;net10.0`).
- **Never** add LLM dependencies, invoice-specific extraction logic, Python runtime requirements, cloud inference dependencies, or references to `DocumentExtract.NET`.
- **Never** commit `temp/`, model weights (`*.onnx`, `*.bin`, `*.safetensors`), secrets, private documents, or generated artifacts.
- **Never** download models silently on library construction or inference. Model acquisition must be explicit and SHA-256 verified against a pinned manifest.
- **Never** fabricate OCR outputs, confidence scores, table spans, benchmark numbers, or CI/merge evidence.

## Mandatory Git and Verification Workflow

- Follow [GIT_RULES.md](GIT_RULES.md) strictly:
  - Repository-local author/committer identity only; no AI co-author trailers.
  - Work on `phase-NN-short-slug` (or `fix/<short-slug>`) branched from latest `origin/main`.
  - Use explicit file staging and atomic commits (`phase NN: short task name`).
  - Never commit directly to `main`, never force-push, never squash/rebase merge.
- Before pushing or reporting completion, run and record actual outputs for:
  - `dotnet restore Ocria.NET.sln --locked-mode`
  - `dotnet format Ocria.NET.sln --verify-no-changes --no-restore`
  - `dotnet build Ocria.NET.sln -c Release --no-restore`
  - `dotnet test Ocria.NET.sln -c Release --no-build`
  - `dotnet pack Ocria.NET.sln -c Release --no-build -o artifacts/packages`
  - `dotnet list Ocria.NET.sln package --vulnerable --include-transitive`
  - `git status --short` and `git diff --check`

## Licensing Gate

- Respect the separation between SDK source code ([LICENSE](LICENSE)) and upstream `llamaindex/OCRia-nano-1` model weights ([THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)).
- Stop and report any licensing blocker instead of silently substituting models.
