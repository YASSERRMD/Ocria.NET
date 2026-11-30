using PDFtoImage;
using SkiaSharp;

namespace Ocria.NET.Documents;

/// <summary>
/// Renders PDF pages into RGB24 <see cref="RasterImage"/> buffers via PDFium (<c>PDFtoImage</c>) under bounded pixel limits.
/// </summary>
public static class PdfRenderAdapter
{
    /// <summary>
    /// Default rasterization resolution in DPI for OCRia-nano-1 page rendering.
    /// </summary>
    public const int DefaultRenderDpi = 200;

    /// <summary>
    /// Returns the total number of pages in a PDF document.
    /// </summary>
    /// <param name="pdfBytes">Raw PDF bytes.</param>
    /// <returns>The number of pages in the PDF.</returns>
    /// <exception cref="OcriaException">Thrown with <see cref="OcriaErrorCode.CorruptDocument"/> when the PDF cannot be opened.</exception>
    public static int GetPageCount(ReadOnlyMemory<byte> pdfBytes)
    {
        if (pdfBytes.IsEmpty)
        {
            throw new OcriaException(OcriaErrorCode.CorruptDocument, "PDF payload is empty.");
        }

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            try
            {
                using var stream = new MemoryStream(pdfBytes.ToArray(), writable: false);
                var count = Conversion.GetPageCount(stream);
                if (count <= 0)
                {
                    throw new OcriaException(OcriaErrorCode.CorruptDocument, "PDF document reports zero pages.");
                }

                return count;
            }
            catch (OcriaException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new OcriaException(OcriaErrorCode.CorruptDocument, "Failed to read PDF page count; input may be corrupt or encrypted.", ex);
            }
        }

        throw new OcriaException(
            OcriaErrorCode.UnsupportedOperation,
            "PDF rendering is only supported on Windows, Linux, and macOS.");
    }

    /// <summary>
    /// Renders a single zero-based PDF page into an RGB24 <see cref="RasterImage"/> bounded by <paramref name="maxImagePixels"/>.
    /// </summary>
    /// <param name="pdfBytes">Raw PDF bytes.</param>
    /// <param name="pageIndex">Zero-based page index.</param>
    /// <param name="maxImagePixels">Strict maximum pixel count allowed for the rendered page.</param>
    /// <param name="targetDpi">Target rasterization DPI (defaults to <see cref="DefaultRenderDpi"/>).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The rendered <see cref="RasterImage"/>.</returns>
    public static RasterImage RenderPage(
        ReadOnlyMemory<byte> pdfBytes,
        int pageIndex,
        long maxImagePixels,
        int targetDpi = DefaultRenderDpi,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (pageIndex < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex), pageIndex, "PageIndex must be non-negative.");
        }

        if (maxImagePixels <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "MaxImagePixels must be greater than zero.");
        }

        if (targetDpi <= 0 || targetDpi > 600)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "TargetDpi must be between 1 and 600.");
        }

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            try
            {
                var rawBytes = pdfBytes.ToArray();
                using var sizeStream = new MemoryStream(rawBytes, writable: false);
                var pageSizePoints = Conversion.GetPageSize(sizeStream, page: pageIndex);
                if (pageSizePoints.Width <= 0f || pageSizePoints.Height <= 0f)
                {
                    throw new OcriaException(OcriaErrorCode.CorruptDocument, $"PDF page {pageIndex + 1} declares non-positive dimensions.");
                }

                var effectiveDpi = targetDpi;
                var projectedWidth = Math.Ceiling(pageSizePoints.Width / 72.0 * effectiveDpi);
                var projectedHeight = Math.Ceiling(pageSizePoints.Height / 72.0 * effectiveDpi);
                var projectedPixels = projectedWidth * projectedHeight;

                if (projectedPixels > maxImagePixels)
                {
                    var scale = Math.Sqrt(maxImagePixels / projectedPixels);
                    effectiveDpi = (int)Math.Floor(effectiveDpi * scale);
                    if (effectiveDpi < 36)
                    {
                        throw new OcriaException(
                            OcriaErrorCode.InputLimitExceeded,
                            $"PDF page {pageIndex + 1} cannot be rendered within MaxImagePixels ({maxImagePixels}).");
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();

                using var renderStream = new MemoryStream(rawBytes, writable: false);
                var renderOptions = new RenderOptions(
                    Dpi: effectiveDpi,
                    BackgroundColor: SKColors.White);

                using var bitmap = Conversion.ToImage(renderStream, page: pageIndex, options: renderOptions);
                if ((long)bitmap.Width * bitmap.Height > maxImagePixels)
                {
                    throw new OcriaException(
                        OcriaErrorCode.InputLimitExceeded,
                        $"Rendered PDF page {pageIndex + 1} ({bitmap.Width}x{bitmap.Height}) exceeded MaxImagePixels ({maxImagePixels}).");
                }

                return SkiaImageDecoder.FromBitmap(bitmap, dpiX: effectiveDpi, dpiY: effectiveDpi);
            }
            catch (OcriaException)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new OcriaException(
                    OcriaErrorCode.CorruptDocument,
                    $"Failed to render PDF page {pageIndex + 1}; input may be corrupt or unsupported.",
                    ex);
            }
        }

        throw new OcriaException(
            OcriaErrorCode.UnsupportedOperation,
            "PDF rendering is only supported on Windows, Linux, and macOS.");
    }
}
