using System.Globalization;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Ocria.NET.Documents;

/// <summary>
/// Represents native PDF text and embedded-image coverage signals extracted from a single PDF page.
/// </summary>
public sealed record NativePdfPageInfo
{
    /// <summary>
    /// Gets the zero-based page index.
    /// </summary>
    public required int PageIndex { get; init; }

    /// <summary>
    /// Gets the page dimensions in PDF points.
    /// </summary>
    public required PageDimensions Dimensions { get; init; }

    /// <summary>
    /// Gets the declared clockwise page rotation in degrees (0, 90, 180, or 270).
    /// </summary>
    public required int RotationDegrees { get; init; }

    /// <summary>
    /// Gets the ordered native text items with top-left PDF point bounding boxes.
    /// </summary>
    public required IReadOnlyList<TextItem> TextItems { get; init; }

    /// <summary>
    /// Gets the raw concatenated page text.
    /// </summary>
    public required string RawText { get; init; }

    /// <summary>
    /// Gets the whitespace-normalized page text.
    /// </summary>
    public required string NormalizedText { get; init; }

    /// <summary>
    /// Gets the number of embedded raster images on the page.
    /// </summary>
    public required int EmbeddedImageCount { get; init; }

    /// <summary>
    /// Gets the fraction of page area covered by the largest embedded raster image (0.0 to 1.0).
    /// </summary>
    public required double MaxImageCoverageRatio { get; init; }
}

/// <summary>
/// Extracts native PDF page dimensions, rotation, text items, and image-coverage signals using PdfPig.
/// </summary>
public static class NativePdfTextAdapter
{
    /// <summary>
    /// Extracts native PDF metadata and text for the requested 1-based inclusive page range.
    /// </summary>
    /// <param name="pdfBytes">Raw PDF bytes.</param>
    /// <param name="maxPageCount">Maximum permitted total pages in the PDF.</param>
    /// <param name="startPage">Optional 1-based inclusive start page.</param>
    /// <param name="endPage">Optional 1-based inclusive end page.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The total page count and extracted page info list.</returns>
    public static (int TotalPageCount, IReadOnlyList<NativePdfPageInfo> Pages) ExtractPages(
        ReadOnlyMemory<byte> pdfBytes,
        int maxPageCount,
        int? startPage = null,
        int? endPage = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (pdfBytes.IsEmpty)
        {
            throw new OcriaException(OcriaErrorCode.CorruptDocument, "PDF payload is empty.");
        }

        if (maxPageCount <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "MaxPageCount must be greater than zero.");
        }

        try
        {
            using var document = PdfDocument.Open(pdfBytes.ToArray());
            var totalPages = document.NumberOfPages;
            if (totalPages <= 0)
            {
                throw new OcriaException(OcriaErrorCode.CorruptDocument, "PDF document reports zero pages.");
            }

            if (totalPages > maxPageCount)
            {
                throw new OcriaException(
                    OcriaErrorCode.InputLimitExceeded,
                    $"PDF page count ({totalPages}) exceeds MaxPageCount ({maxPageCount}).");
            }

            var firstPage = startPage ?? 1;
            var lastPage = Math.Min(endPage ?? totalPages, totalPages);
            if (firstPage > totalPages)
            {
                throw new OcriaException(
                    OcriaErrorCode.InvalidOptions,
                    $"StartPage ({firstPage}) exceeds PDF page count ({totalPages}).");
            }

            var results = new List<NativePdfPageInfo>(Math.Max(0, lastPage - firstPage + 1));

            for (var pageNumber = firstPage; pageNumber <= lastPage; pageNumber++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = document.GetPage(pageNumber);
                results.Add(ExtractSinglePage(page, pageNumber - 1));
            }

            return (totalPages, results);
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
                "Failed to open or read PDF text layer; input may be corrupt or password-protected.",
                ex);
        }
    }

    private static NativePdfPageInfo ExtractSinglePage(Page page, int pageIndex)
    {
        var width = page.Width;
        var height = page.Height;
        if (!double.IsFinite(width) || width <= 0 || !double.IsFinite(height) || height <= 0)
        {
            throw new OcriaException(
                OcriaErrorCode.CorruptDocument,
                $"PDF page {pageIndex + 1} declares invalid dimensions.");
        }

        var rotation = NormalizeRotation(page.Rotation.Value);
        var words = page.GetWords().ToList();

        // Sort words top-to-bottom (using 4pt vertical band), then left-to-right.
        words.Sort((a, b) =>
        {
            var ay = height - a.BoundingBox.Top;
            var by = height - b.BoundingBox.Top;
            var rowA = Math.Round(ay / 4.0, MidpointRounding.ToEven);
            var rowB = Math.Round(by / 4.0, MidpointRounding.ToEven);
            var rowCmp = rowA.CompareTo(rowB);
            return rowCmp != 0 ? rowCmp : a.BoundingBox.Left.CompareTo(b.BoundingBox.Left);
        });

        var items = new List<TextItem>(words.Count);
        var rawBuilder = new StringBuilder();
        double? lastRowBand = null;

        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            var box = word.BoundingBox;
            var x = Math.Clamp(box.Left, 0d, width);
            var topY = Math.Clamp(height - box.Top, 0d, height);
            var boxWidth = Math.Clamp(box.Width, 0d, width - x);
            var boxHeight = Math.Clamp(box.Height, 0d, height - topY);

            var rawWord = word.Text;
            var normalizedWord = NormalizeWhitespace(rawWord);

            items.Add(new TextItem
            {
                Id = string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-t{i}"),
                PageIndex = pageIndex,
                RawText = rawWord,
                NormalizedText = normalizedWord,
                Bounds = new BoundingBox(x, topY, boxWidth, boxHeight),
                ReadingOrderIndex = i,
                Confidence = null,
                Script = null
            });

            var rowBand = Math.Round(topY / 4.0, MidpointRounding.ToEven);
            if (rawBuilder.Length > 0)
            {
                rawBuilder.Append(lastRowBand.HasValue && Math.Abs(rowBand - lastRowBand.Value) > 0.5 ? '\n' : ' ');
            }

            rawBuilder.Append(rawWord);
            lastRowBand = rowBand;
        }

        var pageArea = width * height;
        var imageCount = 0;
        var maxCoverage = 0d;

        foreach (var image in page.GetImages())
        {
            imageCount++;
            var imgBounds = image.BoundingBox;
            var imgArea = Math.Max(0d, imgBounds.Width) * Math.Max(0d, imgBounds.Height);
            var coverage = pageArea > 0 ? Math.Clamp(imgArea / pageArea, 0d, 1d) : 0d;
            if (coverage > maxCoverage)
            {
                maxCoverage = coverage;
            }
        }

        var rawText = rawBuilder.ToString();
        return new NativePdfPageInfo
        {
            PageIndex = pageIndex,
            Dimensions = new PageDimensions(width, height, CoordinateUnit.Points),
            RotationDegrees = rotation,
            TextItems = items,
            RawText = rawText,
            NormalizedText = NormalizeMultilineText(rawText),
            EmbeddedImageCount = imageCount,
            MaxImageCoverageRatio = maxCoverage
        };
    }

    private static int NormalizeRotation(int degrees)
    {
        var mod = ((degrees % 360) + 360) % 360;
        return mod is 0 or 90 or 180 or 270 ? mod : 0;
    }

    private static string NormalizeWhitespace(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static string NormalizeMultilineText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var lines = text.Split('\n')
            .Select(NormalizeWhitespace)
            .Where(static l => l.Length > 0);
        return string.Join('\n', lines);
    }
}
