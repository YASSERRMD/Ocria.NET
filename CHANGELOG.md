# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- Phase 01 (Foundation):
  - Initialized `Ocria.NET.sln` with `Ocria.NET`, `Ocria.NET.Onnx`, `Ocria.NET.Documents`, `Ocria.NET.Cli`, and `Ocria.NET.UnitTests`.
  - Configured multi-targeting (`net8.0;net10.0`), nullable reference types, .NET analyzers, deterministic builds, warnings as errors, XML API documentation, and `.editorconfig`.
  - Added central package management (`Directory.Packages.props`) and reproducible `packages.lock.json` lock files.
  - Added `.gitignore`, `.gitattributes`, `THIRD-PARTY-NOTICES.md`, and `SECURITY.md`.
  - Defined public contracts: `IOcriaParser`, `OcriaErrorCode`, typed `OcriaException` hierarchy, `DocumentInputOptions`, `OcriaRuntimeOptions`, `OcriaResourceLimits`, and immutable `DocumentParseResult` records.
  - Added unit tests covering package boundaries, option validation, geometry invariants, nullability semantics, and structured exceptions.
  - Configured SHA-pinned GitHub Actions CI across `ubuntu-latest`, `windows-latest`, and `macos-latest` with locked restore, format check, build, test, pack, local consumer smoke test, vulnerability scan, and repository hygiene checks.
  - Added `README.md`, `CONTRIBUTING.md`, `AGENTS.md`, `docs/architecture.md`, `docs/benchmarks.md`, and draft `schemas/document-result.schema.json`.
- Phase 02 (Upstream Verification and Model Assets):
  - Pinned upstream `llamaindex/OCRia-nano-1` (`v1.0.0`, `e11dd1bc9fd346baaa8aa619f735341673ff6578`) and `run-llama/liteparse` (`820d7ded1c59168d88a3f1a8376ebae90e39012e`).
  - Documented complete artifact inventory, inspected ONNX tensor input/output contracts, and preprocessing/decoding specifications under `docs/upstream/`.
  - Implemented `OcriaModelManifest`, `OcriaNano1PinnedManifest`, `ModelDirectoryResolver`, `ArtifactIntegrityVerifier`, explicit opt-in `OcriaModelDownloader`, and CLI `models pull` / `models verify` commands.
  - Added unit tests for manifest validation, missing/corrupt artifacts, and offline mock HTTP download verification.
  - Added original Apache-2.0 synthetic reference fixtures under `tests/Fixtures/` and updated licensing/reproducibility documentation.
