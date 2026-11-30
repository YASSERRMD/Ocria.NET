namespace Ocria.NET;

/// <summary>
/// Identifies the container or image format of an input document stream.
/// </summary>
public enum DocumentInputFormat
{
    /// <summary>
    /// Detect the document format from stream magic bytes and optional hints.
    /// </summary>
    Auto = 0,

    /// <summary>
    /// Portable Document Format (PDF).
    /// </summary>
    Pdf = 1,

    /// <summary>
    /// Portable Network Graphics (PNG).
    /// </summary>
    Png = 2,

    /// <summary>
    /// Joint Photographic Experts Group (JPEG).
    /// </summary>
    Jpeg = 3,

    /// <summary>
    /// WebP image format.
    /// </summary>
    WebP = 4,

    /// <summary>
    /// Tagged Image File Format (TIFF).
    /// </summary>
    Tiff = 5,

    /// <summary>
    /// Bitmap image format (BMP).
    /// </summary>
    Bmp = 6
}
