#!/usr/bin/env bash
set -euo pipefail

# Installs packed Ocria.NET, Ocria.NET.Documents, and Ocria.NET.Onnx packages from a local feed
# into a fresh external console project and runs native PDF + optional real OCRia-nano-1 inference.
#
# Usage:
#   ./scripts/verify-local-packages.sh [package-dir] [model-dir]

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
PACKAGE_DIR="${1:-${REPO_ROOT}/artifacts/packages}"
MODEL_DIR="${2:-}"
VERSION="${OCRIA_PACKAGE_VERSION:-0.1.0}"

if [ ! -d "${PACKAGE_DIR}" ]; then
  echo "Package directory not found: ${PACKAGE_DIR}" >&2
  exit 1
fi

PACKAGE_DIR="$(cd "${PACKAGE_DIR}" && pwd)"
if [ -n "${MODEL_DIR}" ] && [ -d "${MODEL_DIR}" ]; then
  MODEL_DIR="$(cd "${MODEL_DIR}" && pwd)"
fi
WORK_DIR="$(mktemp -d "${TMPDIR:-/tmp}/ocria-local-consumer.XXXXXX")"
trap 'rm -rf "${WORK_DIR}"' EXIT

cat > "${WORK_DIR}/nuget.config" <<EOF
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="local-feed" value="${PACKAGE_DIR}" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
EOF

cat > "${WORK_DIR}/ConsumerApp.csproj" <<EOF
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="8.0.1" />
    <PackageReference Include="Ocria.NET" Version="${VERSION}" />
    <PackageReference Include="Ocria.NET.Documents" Version="${VERSION}" />
    <PackageReference Include="Ocria.NET.Onnx" Version="${VERSION}" />
  </ItemGroup>
</Project>
EOF

cat > "${WORK_DIR}/Program.cs" <<'EOF'
using Microsoft.Extensions.DependencyInjection;
using Ocria.NET;
using Ocria.NET.Documents;
using Ocria.NET.Export;
using Ocria.NET.Onnx;

var fixturesDir = args[0];
var modelDir = args.Length > 1 ? args[1] : string.Empty;

var services = new ServiceCollection();
services
    .AddOcriaDocuments()
    .AddOcriaParser(new OcriaRuntimeOptions
    {
        ModelDirectory = string.IsNullOrWhiteSpace(modelDir) ? Path.GetTempPath() : modelDir,
        VerifyArtifactHashes = true
    });

await using var provider = services.BuildServiceProvider();
var parser = provider.GetRequiredService<IOcriaParser>();

// 1. Offline native PDF verification
await using (var pdfStream = File.OpenRead(Path.Combine(fixturesDir, "digital_multipage.pdf")))
{
    var pdfResult = await parser.ParseAsync(pdfStream, DocumentInputOptions.Default);
    if (pdfResult.SchemaVersion != "1.0.0" || pdfResult.PageCount != 2)
    {
        throw new InvalidOperationException($"Unexpected PDF result: schema={pdfResult.SchemaVersion}, pages={pdfResult.PageCount}");
    }
    Console.WriteLine($"[PASS] Native PDF: schema={pdfResult.SchemaVersion}, pages={pdfResult.PageCount}, id={pdfResult.DocumentId}");
}

// 2. Real OCRia-nano-1 inference when a local verified model directory is provided
if (!string.IsNullOrWhiteSpace(modelDir) && Directory.Exists(modelDir))
{
    await using (var tableStream = File.OpenRead(Path.Combine(fixturesDir, "table_sample.png")))
    {
        var tableResult = await parser.ParseAsync(tableStream, DocumentInputOptions.Default);
        var md = DocumentExporter.ToMarkdown(tableResult);
        if (tableResult.Pages[0].Tables is not { Count: > 0 } || !md.Contains("| Region | Quarter | Units | Status |", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Real OCRia table extraction check failed.");
        }
        Console.WriteLine($"[PASS] Real OCRia Table: tables={tableResult.Pages[0].Tables!.Count}, revision={tableResult.Provenance?.ModelRevision}");
    }

    await using (var arabicStream = File.OpenRead(Path.Combine(fixturesDir, "arabic_sample.png")))
    {
        var arabicResult = await parser.ParseAsync(arabicStream, DocumentInputOptions.Default);
        if (!arabicResult.NormalizedText.Contains("2026", StringComparison.Ordinal) ||
            !arabicResult.NormalizedText.Contains("9876", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Real OCRia Arabic/bilingual check failed.");
        }
        Console.WriteLine($"[PASS] Real OCRia Arabic/RTL: items={arabicResult.Pages[0].TextItems.Count}, verifiedDigests={arabicResult.Provenance?.ArtifactSha256Digests?.Count}");
    }
}
EOF

echo "Restoring external consumer project from local feed: ${PACKAGE_DIR}"
(
  cd "${WORK_DIR}"
  dotnet restore --configfile nuget.config --packages "${WORK_DIR}/.nuget"
  dotnet run -c Release --no-restore -- "${REPO_ROOT}/tests/Fixtures" "${MODEL_DIR}"
)
