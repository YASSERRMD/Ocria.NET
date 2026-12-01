# Ocria.NET

Standalone, general-purpose .NET SDK for local **OCRia-nano-1** document parsing.

## Overview

**Ocria.NET (`0.1.0`)** runs the pinned `llamaindex/OCRia-nano-1` (`v1.0.0`) ONNX document parsing pipeline directly inside `.NET 8` (`net8.0`) and `.NET 10` (`net10.0`) applications — with no Python runtime, no cloud inference dependency, and no silent model downloads.

### Packages

| Package ID | Purpose | External Dependencies |
| --- | --- | --- |
| `Ocria.NET` | Core interfaces (`IOcriaParser`, `IOcriaDocumentIngestor`, `IOcriaDiagnosticsObserver`), immutable result contracts (`schemaVersion: 1.0.0`), pinned manifest, JSON serializer, Markdown/plain-text exporters | None |
| `Ocria.NET.Documents` | Bounded PDF and image ingestion (`SkiaSharp`, `PDFtoImage`/PDFium, `PdfPig`), EXIF/rotation normalization, scanned-page policy, `AddOcriaDocuments()` | `SkiaSharp`, `SkiaSharp.NativeAssets.Linux.NoDependencies`, `PDFtoImage`, `PdfPig`, `Microsoft.Extensions.DependencyInjection.Abstractions` |
| `Ocria.NET.Onnx` | Local CPU ONNX Runtime pipeline (text detection, script routing, Latin/CJK/RTL/World CTC recognition, Arabic BiDi reordering, TableNet layout and table extraction, session lifecycle, bounded concurrency, cancellation, `AddOcriaParser()`) | `Microsoft.ML.OnnxRuntime`, `Microsoft.Extensions.DependencyInjection.Abstractions` |

Model weights are **never** bundled in NuGet packages or downloaded silently. Provision and verify local model artifacts explicitly via `OcriaModelDownloader` or `Ocria.NET.Cli`.

## Scope and Hard Boundaries

- **Included:** General-purpose OCRia-nano-1 document parsing to structured text, geometry, coordinate spaces, direction-aware reading order, layout blocks, ruled/unruled tables, diagnostics, and model provenance.
- **Excluded:** No LLM dependencies, no invoice-specific business rules or semantic extraction, no Python runtime requirements, and no cloud inference dependencies.
- **Verified Targets:** `.NET 8` and `.NET 10` on `win-x64`, `linux-x64` (glibc), and `osx-arm64`. See [Platform Compatibility Matrix](docs/platform-compatibility.md) for verified and unadvertised platforms.

## Quick Start

1. Provision SHA-256 verified local model files:

```bash
dotnet run --project src/Ocria.NET.Cli/Ocria.NET.Cli.csproj -c Release -- \
  models pull --dir ./ocria-models
```

2. Register and invoke `IOcriaParser` via Dependency Injection:

```csharp
using Microsoft.Extensions.DependencyInjection;
using Ocria.NET;
using Ocria.NET.Documents;
using Ocria.NET.Export;
using Ocria.NET.Onnx;

var services = new ServiceCollection();
services
    .AddOcriaDocuments()
    .AddOcriaParser(new OcriaRuntimeOptions
    {
        ModelDirectory = "./ocria-models",
        VerifyArtifactHashes = true
    });

await using var provider = services.BuildServiceProvider();
var parser = provider.GetRequiredService<IOcriaParser>();

await using var stream = File.OpenRead("document.pdf");
var result = await parser.ParseAsync(stream, DocumentInputOptions.Default, cancellationToken);
string markdown = DocumentExporter.ToMarkdown(result);
```

See [Quick Start and Error Handling](docs/quickstart.md) and runnable samples in [samples/Console](samples/Console) and [samples/AspNetCore](samples/AspNetCore).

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

- **SDK Source Code:** Apache License 2.0 ([LICENSE](LICENSE)).
- **OCRia-nano-1 Model Weights:** Governed separately by the `OCRia-nano-1 MODEL LICENSE` (`https://huggingface.co/llamaindex/OCRia-nano-1/blob/e11dd1bc9fd346baaa8aa619f735341673ff6578/LICENSE`), which includes Attachment A commercial revenue/funding thresholds and Competing Service restrictions. Review [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) before enterprise deployment or redistribution.

## Documentation

- [Quick Start and Error Handling](docs/quickstart.md)
- [Architecture](docs/architecture.md)
- [Public API Review (`v0.1.0`)](docs/public-api-review.md)
- [Supported Scripts and Limitations](docs/supported-scripts.md)
- [Platform Dependencies](docs/platform-dependencies.md)
- [Platform Compatibility Matrix](docs/platform-compatibility.md)
- [Benchmarks](docs/benchmarks.md)
- [Testing Plan (T1–T9)](docs/testing-plan.md)
- [Testing Phase Report](docs/testing-phase-report.md)
- [Security and License Audit](docs/security-and-license-audit.md)
- [Licensing and Reproducibility](docs/licensing-and-reproducibility.md)
- [Document Result Schema (`v1.0.0`)](schemas/document-result.schema.json)
- [Contributing](CONTRIBUTING.md)
- [Security Policy](SECURITY.md)
- [Third-Party Notices](THIRD-PARTY-NOTICES.md)
- [Changelog](CHANGELOG.md)
