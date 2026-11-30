#!/usr/bin/env bash
set -euo pipefail

# Inspects packed NuGet packages (.nupkg and .snupkg), verifies nuspec metadata,
# SourceLink repository provenance, XML documentation, native asset dependency references,
# and absence of forbidden model weight files.
#
# Usage:
#   ./scripts/inspect-packages.sh [package-dir]

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
PACKAGE_DIR="${1:-${REPO_ROOT}/artifacts/packages}"
VERSION="${OCRIA_PACKAGE_VERSION:-0.1.0}"

APPROVED_IDS=("Ocria.NET" "Ocria.NET.Documents" "Ocria.NET.Onnx")

for id in "${APPROVED_IDS[@]}"; do
  nupkg="${PACKAGE_DIR}/${id}.${VERSION}.nupkg"
  snupkg="${PACKAGE_DIR}/${id}.${VERSION}.snupkg"

  if [ ! -f "${nupkg}" ]; then
    echo "Missing package: ${nupkg}" >&2
    exit 1
  fi
  if [ ! -f "${snupkg}" ]; then
    echo "Missing symbol package: ${snupkg}" >&2
    exit 1
  fi

  entries="$(unzip -Z1 "${nupkg}")"
  echo "${entries}" | grep -qx 'README.md' || { echo "${nupkg} missing README.md" >&2; exit 1; }
  echo "${entries}" | grep -qx 'THIRD-PARTY-NOTICES.md' || { echo "${nupkg} missing THIRD-PARTY-NOTICES.md" >&2; exit 1; }
  echo "${entries}" | grep -qx "lib/net8.0/${id}.dll" || { echo "${nupkg} missing net8.0 dll" >&2; exit 1; }
  echo "${entries}" | grep -qx "lib/net8.0/${id}.xml" || { echo "${nupkg} missing net8.0 xml" >&2; exit 1; }
  echo "${entries}" | grep -qx "lib/net10.0/${id}.dll" || { echo "${nupkg} missing net10.0 dll" >&2; exit 1; }
  echo "${entries}" | grep -qx "lib/net10.0/${id}.xml" || { echo "${nupkg} missing net10.0 xml" >&2; exit 1; }

  if echo "${entries}" | grep -qE '(\.(onnx|bin|safetensors|pt|pth|gguf)$|^temp/)'; then
    echo "${nupkg} contains forbidden model/temp files" >&2
    exit 1
  fi

  snupkg_entries="$(unzip -Z1 "${snupkg}")"
  echo "${snupkg_entries}" | grep -qx "lib/net8.0/${id}.pdb" || { echo "${snupkg} missing net8.0 pdb" >&2; exit 1; }
  echo "${snupkg_entries}" | grep -qx "lib/net10.0/${id}.pdb" || { echo "${snupkg} missing net10.0 pdb" >&2; exit 1; }

  nuspec="$(unzip -p "${nupkg}" "${id}.nuspec")"
  echo "${nuspec}" | grep -q 'license type="expression">Apache-2.0<' || { echo "${nupkg} missing Apache-2.0 license" >&2; exit 1; }
  echo "${nuspec}" | grep -q 'repository type="git".*commit="[0-9a-f]\{40\}"' || { echo "${nupkg} missing SourceLink git commit metadata" >&2; exit 1; }

  echo "[OK] ${id}.${VERSION}.nupkg + .snupkg"
done

# Validate native runtime dependency declarations for win-x64, linux-x64, and osx-arm64
docs_nuspec="$(unzip -p "${PACKAGE_DIR}/Ocria.NET.Documents.${VERSION}.nupkg" "Ocria.NET.Documents.nuspec")"
for dep in 'id="SkiaSharp" version="4.158.0"' \
           'id="SkiaSharp.NativeAssets.Linux.NoDependencies" version="4.158.0"' \
           'id="PDFtoImage" version="5.4.0"' \
           'id="PdfPig" version="0.1.16"'; do
  echo "${docs_nuspec}" | grep -q "${dep}" || { echo "Ocria.NET.Documents.nuspec missing ${dep}" >&2; exit 1; }
done
echo "[OK] Ocria.NET.Documents native asset dependencies verified (SkiaSharp, Linux NoDependencies, PDFtoImage/PDFium, PdfPig)"

onnx_nuspec="$(unzip -p "${PACKAGE_DIR}/Ocria.NET.Onnx.${VERSION}.nupkg" "Ocria.NET.Onnx.nuspec")"
echo "${onnx_nuspec}" | grep -q 'id="Microsoft.ML.OnnxRuntime" version="1.32.0"' || { echo "Ocria.NET.Onnx.nuspec missing Microsoft.ML.OnnxRuntime 1.32.0" >&2; exit 1; }
echo "[OK] Ocria.NET.Onnx native runtime dependency verified (Microsoft.ML.OnnxRuntime 1.32.0)"

core_nuspec="$(unzip -p "${PACKAGE_DIR}/Ocria.NET.${VERSION}.nupkg" "Ocria.NET.nuspec")"
if echo "${core_nuspec}" | grep -q '<dependency '; then
  echo "Ocria.NET core contracts package must have zero external dependencies" >&2
  exit 1
fi
echo "[OK] Ocria.NET core contracts package has zero external dependencies"
