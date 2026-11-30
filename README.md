# Ocria.NET

Standalone, general-purpose .NET SDK for local **OCRia-nano-1** document parsing.

## Status

**Phase 01 (Foundation) — pre-release (`0.1.0-draft`).**

This repository currently establishes the solution layout, multi-target build configuration (.NET 8 and .NET 10), centralized locked dependencies, public contracts (`IOcriaParser`, options, immutable result records, typed error codes), baseline unit tests, and CI verification.

Model manifest verification, PDF/image ingestion, ONNX Runtime inference, reading order reconstruction, layout/table extraction, CLI execution, benchmarks, and NuGet publication are planned for subsequent phases and are not yet implemented.

## Scope and Boundaries

- **Included:** General-purpose OCRia-nano-1 document parsing to structured text, geometry, coordinate spaces, reading order, layout blocks, tables (where supported by upstream artifacts), diagnostics, and model provenance.
- **Excluded:** No LLM integration, no invoice-specific business rules or semantic field extraction, no Python runtime dependency, no cloud inference dependency, and no dependency on `DocumentExtract.NET`.
- **Targets:** `.NET 8` (`net8.0`) and `.NET 10` (`net10.0`). Platform validation covers Windows x64, Linux x64, and macOS arm64 as native dependencies are introduced and verified.

## Repository Layout

```text
Ocria.NET/
  src/Ocria.NET/                 # Public facade, interfaces, options, result contracts
  src/Ocria.NET.Onnx/            # Planned OCRia-nano-1 ONNX inference pipeline
  src/Ocria.NET.Documents/       # Planned PDF and image ingestion adapters
  src/Ocria.NET.Cli/             # Optional CLI tool
  tests/Ocria.NET.UnitTests/     # Contract, boundary, and option validation tests
  docs/                          # Architecture and benchmark documentation
  schemas/                       # Versioned document result JSON schema (draft)
```

## Build and Verification

Requires the .NET 10 SDK (configured via `global.json`; multi-targets `net8.0` and `net10.0`):

```bash
dotnet restore Ocria.NET.sln --locked-mode
dotnet format Ocria.NET.sln --verify-no-changes --no-restore
dotnet build Ocria.NET.sln -c Release --no-restore
dotnet test Ocria.NET.sln -c Release --no-build
dotnet pack Ocria.NET.sln -c Release --no-build -o artifacts/packages
dotnet list Ocria.NET.sln package --vulnerable --include-transitive
```

## Licensing Notice

- **SDK Source Code:** Governed by the root [LICENSE](LICENSE) file (Apache License 2.0), subject to final owner release gate confirmation prior to public package publication.
- **OCRia-nano-1 Model Weights:** Governed by separate upstream terms (`https://huggingface.co/llamaindex/OCRia-nano-1/blob/main/LICENSE`). Model weights are never committed to Git or bundled in NuGet packages. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) before enterprise deployment or public redistribution.

## Documentation

- [Architecture](docs/architecture.md)
- [Benchmarks](docs/benchmarks.md)
- [Contributing](CONTRIBUTING.md)
- [Git Rules](GIT_RULES.md)
- [Security Policy](SECURITY.md)
- [Third-Party Notices](THIRD-PARTY-NOTICES.md)
- [Changelog](CHANGELOG.md)
