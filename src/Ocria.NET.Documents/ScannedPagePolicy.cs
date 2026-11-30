namespace Ocria.NET.Documents;

/// <summary>
/// Decision made for a PDF page regarding whether to use its embedded native text layer or rasterize for OCR.
/// </summary>
public enum PageExtractionStrategy
{
    /// <summary>
    /// Use the extracted native PDF text layer directly.
    /// </summary>
    UseNativeText = 0,

    /// <summary>
    /// Rasterize the page and execute OCRia ONNX inference.
    /// </summary>
    RequireOcr = 1
}

/// <summary>
/// Evaluates whether a PDF page has a trustworthy embedded text layer or requires OCR rasterization.
/// </summary>
public static class ScannedPagePolicy
{
    /// <summary>
    /// Minimum number of non-whitespace printable characters required before trusting a native text layer in <see cref="PdfTextExtractionMode.Auto"/> mode.
    /// </summary>
    public const int MinimumTrustworthyCharacters = 20;

    /// <summary>
    /// Maximum fraction of replacement/control/private-use characters tolerated in a native PDF text layer before falling back to OCR.
    /// </summary>
    public const double MaxCorruptGlyphRatio = 0.05;

    /// <summary>
    /// Embedded image page coverage threshold above which sparse text triggers OCR fallback.
    /// </summary>
    public const double FullPageScanCoverageThreshold = 0.70;

    /// <summary>
    /// Decides whether <paramref name="page"/> should use native text extraction or OCR under <paramref name="mode"/>.
    /// </summary>
    /// <param name="page">Extracted native PDF page metadata and text.</param>
    /// <param name="mode">Caller-requested PDF text extraction mode.</param>
    /// <returns>The selected <see cref="PageExtractionStrategy"/>.</returns>
    public static PageExtractionStrategy Evaluate(NativePdfPageInfo page, PdfTextExtractionMode mode)
    {
        ArgumentNullException.ThrowIfNull(page);

        return mode switch
        {
            PdfTextExtractionMode.OcrOnly => PageExtractionStrategy.RequireOcr,
            PdfTextExtractionMode.NativeTextOnly => PageExtractionStrategy.UseNativeText,
            PdfTextExtractionMode.Auto => EvaluateAuto(page),
            _ => throw new OcriaException(OcriaErrorCode.InvalidOptions, "Unrecognized PdfTextExtractionMode.")
        };
    }

    private static PageExtractionStrategy EvaluateAuto(NativePdfPageInfo page)
    {
        var nonWhitespace = 0;
        var suspicious = 0;

        foreach (var ch in page.RawText)
        {
            if (char.IsWhiteSpace(ch))
            {
                continue;
            }

            nonWhitespace++;
            if (ch == '\uFFFD' ||
                char.IsControl(ch) ||
                (ch >= '\uE000' && ch <= '\uF8FF'))
            {
                suspicious++;
            }
        }

        if (nonWhitespace == 0)
        {
            return PageExtractionStrategy.RequireOcr;
        }

        var corruptRatio = (double)suspicious / nonWhitespace;
        if (corruptRatio > MaxCorruptGlyphRatio)
        {
            return PageExtractionStrategy.RequireOcr;
        }

        if (page.MaxImageCoverageRatio >= FullPageScanCoverageThreshold && nonWhitespace < MinimumTrustworthyCharacters)
        {
            return PageExtractionStrategy.RequireOcr;
        }

        if (nonWhitespace < MinimumTrustworthyCharacters && page.EmbeddedImageCount > 0)
        {
            return PageExtractionStrategy.RequireOcr;
        }

        return PageExtractionStrategy.UseNativeText;
    }
}
