namespace Ocria.NET;

/// <summary>
/// Controls how embedded PDF text layers and OCR rasterization interact.
/// </summary>
public enum PdfTextExtractionMode
{
    /// <summary>
    /// Evaluate each PDF page and use native text only when a trustworthy text layer exists; otherwise run OCR.
    /// </summary>
    Auto = 0,

    /// <summary>
    /// Always render PDF pages to images and run OCRia inference.
    /// </summary>
    OcrOnly = 1,

    /// <summary>
    /// Extract embedded native PDF text only without invoking OCR inference.
    /// </summary>
    NativeTextOnly = 2
}
