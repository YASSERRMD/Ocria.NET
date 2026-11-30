# Ocria.NET

Standalone, general-purpose .NET SDK for local **OCRia-nano-1** document parsing.

## Status

**Pre-release (`0.1.0-draft`) — full local OCRia-nano-1 SDK runtime implemented.**

The repository implements the complete standalone local OCRia-nano-1 pipeline across `.NET 8` (`net8.0`) and `.NET 10` (`net10.0`): pinned manifest verification and explicit model provisioning, bounded PDF/image ingestion (SkiaSharp, PDFtoImage/PDFium, PdfPig), ONNX Runtime detection, script routing, multilingual CTC recognition (Latin, CJK, RTL/Arabic with BiDi digit preservation, World), direction-aware reading order, TableNet layout and table extraction, JSON/Markdown/plain-text export, Dependency Injection extensions, CLI (`models pull`, `models verify`, `parse`), and Console + ASP.NET Core samples.

## Scope and Boundaries

- **Included:** General-purpose OCRia-nano-1 document parsing to structured text, geometry, coordinate spaces, reading order, layout blocks, tables, diagnostics, and model provenance.
- **Excluded:** No LLM integration, no invoice-specific business rules or semantic field extraction, no Python runtime dependency, no cloud inference dependency, and no dependency on `DocumentExtract.NET`.
- **Targets:** `.NET 8` (`net8.0`) and `.NET 10` (`net10.0`), validated on Windows x64, Linux x64, and macOS arm64.

## Repository Layout

```text
Ocria.NET/
  src/Ocria.NET/                    # Public contracts, options, result records, JSON/Markdown export
  src/Ocria.NET.Onnx/               # OCRia-nano-1 ONNX runtime, pipeline, sessions, DI extensions
  src/Ocria.NET.Documents/          # Bounded PDF and image ingestion adapters and DI extensions
  src/Ocria.NET.Cli/                # CLI for model provisioning, verification, and local parsing
  samples/Console/                  # DI-based console consumer sample
  samples/AspNetCore/               # Minimal API consumer sample
  tests/Ocria.NET.UnitTests/        # Offline unit tests and real-model parity tests
  tests/Ocria.NET.IntegrationTests/ # End-to-end DI, concurrency, cancellation, and real pipeline tests
  docs/                             # Architecture, quick start, upstream contracts, and benchmarks
  schemas/                          # Versioned document result JSON schema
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

- [Quick Start and Error Handling](docs/quickstart.md)
- [Architecture](docs/architecture.md)
- [Supported Scripts and Limitations](docs/supported-scripts.md)
- [Platform Dependencies](docs/platform-dependencies.md)
- [Licensing and Reproducibility](docs/licensing-and-reproducibility.md)
- [Benchmarks](docs/benchmarks.md)
- [Contributing](CONTRIBUTING.md)
- [Security Policy](SECURITY.md)
- [Third-Party Notices](THIRD-PARTY-NOTICES.md)
- [Changelog](CHANGELOG.md)
