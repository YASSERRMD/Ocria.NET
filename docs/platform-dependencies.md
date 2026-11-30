# Platform and Native Dependencies

`Ocria.NET.Documents` relies on managed and native libraries selected for permissive licensing and reproducible cross-platform packaging across `.NET 8` (`net8.0`) and `.NET 10` (`net10.0`).

## Native Runtime Matrix

| Capability | Package | License | Windows (`win-x64`) | Linux (`linux-x64`) | macOS (`osx-arm64`) |
| --- | --- | --- | --- | --- | --- |
| Image decoding (PNG/JPEG/WebP/TIFF/BMP) | `SkiaSharp` `4.158.0` + `SkiaSharp.NativeAssets.Linux.NoDependencies` `4.158.0` | MIT | Bundled native asset | Bundled `NoDependencies` native asset (no `libfontconfig1` required) | Bundled native asset |
| PDF rasterization | `PDFtoImage` `5.4.0` (wraps `bblanchon.PDFium.*`) | MIT (wrapper), Apache-2.0 / BSD-3 (PDFium) | Bundled `bblanchon.PDFium.Win32` | Bundled `bblanchon.PDFium.Linux` | Bundled `bblanchon.PDFium.macOS` |
| Native PDF text extraction | `PdfPig` `0.1.16` | Apache-2.0 | Pure managed C# | Pure managed C# | Pure managed C# |

## Runtime Safeguards

- `PdfRenderAdapter` enforces an explicit OS guard (`Windows`, `Linux`, `macOS`) and fails closed with `OcriaErrorCode.UnsupportedOperation` on unsupported platforms.
- `SkiaImageDecoder` inspects `SKCodec.Info` dimensions before allocating pixel memory, rejecting pixel bombs exceeding `OcriaResourceLimits.MaxImagePixels` with `OcriaErrorCode.InputLimitExceeded`.
- `PdfRenderAdapter` calculates projected raster pixel count prior to PDFium rendering, clamping DPI down within limits or failing closed when the page cannot fit `MaxImagePixels`.
- `Ocria.NET` (core contracts package) maintains zero native or third-party NuGet dependencies.
