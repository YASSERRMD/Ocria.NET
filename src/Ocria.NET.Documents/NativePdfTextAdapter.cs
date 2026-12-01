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
        var wordBoxes = page.GetWords()
            .Select(word =>
            {
                var box = word.BoundingBox;
                var x = Math.Clamp(box.Left, 0d, width);
                var topY = Math.Clamp(height - box.Top, 0d, height);
                var boxWidth = Math.Clamp(box.Width, 0d, width - x);
                var boxHeight = Math.Clamp(box.Height, 0d, height - topY);
                return (Word: word, Bounds: new BoundingBox(x, topY, boxWidth, boxHeight));
            })
            .OrderBy(static w => w.Bounds.Y + (w.Bounds.Height * 0.5))
            .ThenBy(static w => w.Bounds.X)
            .ToList();

        // Cluster vertically overlapping words into visual lines (handles ascender/descender height variation).
        var lines = new List<List<(Word Word, BoundingBox Bounds)>>();
        foreach (var entry in wordBoxes)
        {
            List<(Word Word, BoundingBox Bounds)>? targetLine = null;
            foreach (var line in lines)
            {
                if (BelongsToVisualLine(line, entry.Bounds))
                {
                    targetLine = line;
                    break;
                }
            }

            if (targetLine is null)
            {
                lines.Add([entry]);
            }
            else
            {
                targetLine.Add(entry);
            }
        }

        lines.Sort(static (a, b) =>
        {
            var ay = a.Average(static x => x.Bounds.Y + (x.Bounds.Height * 0.5));
            var by = b.Average(static x => x.Bounds.Y + (x.Bounds.Height * 0.5));
            return ay.CompareTo(by);
        });

        var items = new List<TextItem>(wordBoxes.Count);
        var rawBuilder = new StringBuilder();
        var normBuilder = new StringBuilder();
        var itemIndex = 0;

        for (var lineIdx = 0; lineIdx < lines.Count; lineIdx++)
        {
            var line = lines[lineIdx];
            line.Sort(static (a, b) => a.Bounds.X.CompareTo(b.Bounds.X));
            var lineId = string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-l{lineIdx}");

            if (lineIdx > 0)
            {
                rawBuilder.Append('\n');
                normBuilder.Append('\n');
            }

            for (var i = 0; i < line.Count; i++)
            {
                var (word, bounds) = line[i];
                var rawWord = word.Text;
                var normalizedWord = NormalizeWhitespace(rawWord.Normalize(NormalizationForm.FormKC));

                if (i > 0)
                {
                    rawBuilder.Append(' ');
                    normBuilder.Append(' ');
                }

                rawBuilder.Append(rawWord);
                normBuilder.Append(normalizedWord);

                items.Add(new TextItem
                {
                    Id = string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-t{itemIndex}"),
                    PageIndex = pageIndex,
                    RawText = rawWord,
                    NormalizedText = normalizedWord,
                    Bounds = bounds,
                    ReadingOrderIndex = itemIndex,
                    Confidence = null,
                    Script = null,
                    LineId = lineId
                });
                itemIndex++;
            }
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
            NormalizedText = NormalizeMultilineText(normBuilder.ToString()),
            EmbeddedImageCount = imageCount,
            MaxImageCoverageRatio = maxCoverage
        };
    }

    private static bool BelongsToVisualLine(List<(Word Word, BoundingBox Bounds)> line, BoundingBox candidate)
    {
        var lineTop = line.Min(static x => x.Bounds.Y);
        var lineBottom = line.Max(static x => x.Bounds.Bottom);
        var overlap = Math.Min(lineBottom, candidate.Bottom) - Math.Max(lineTop, candidate.Y);
        var minHeight = Math.Max(1.0, Math.Min(lineBottom - lineTop, candidate.Height));
        if (overlap >= 0.35 * minHeight)
        {
            return true;
        }

        var lineCenterY = (lineTop + lineBottom) * 0.5;
        var candCenterY = candidate.Y + (candidate.Height * 0.5);
        var maxHeight = Math.Max(4.0, Math.Max(lineBottom - lineTop, candidate.Height));
        return Math.Abs(lineCenterY - candCenterY) <= 0.5 * maxHeight;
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
