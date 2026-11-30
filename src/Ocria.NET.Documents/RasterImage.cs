namespace Ocria.NET.Documents;

/// <summary>
/// Represents a decoded or rasterized 8-bit interleaved RGB24 page image.
/// </summary>
public sealed class RasterImage
{
    /// <summary>
    /// Initializes a new <see cref="RasterImage"/>.
    /// </summary>
    /// <param name="width">Image width in pixels (must be positive).</param>
    /// <param name="height">Image height in pixels (must be positive).</param>
    /// <param name="rgbBytes">Tightly packed RGB24 pixel buffer of length <c>width * height * 3</c>.</param>
    /// <param name="rotationDegrees">Original clockwise rotation in degrees (0, 90, 180, or 270).</param>
    /// <param name="dpiX">Optional horizontal DPI, or <see langword="null"/> if unknown.</param>
    /// <param name="dpiY">Optional vertical DPI, or <see langword="null"/> if unknown.</param>
    public RasterImage(
        int width,
        int height,
        byte[] rgbBytes,
        int rotationDegrees = 0,
        double? dpiX = null,
        double? dpiY = null)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "Width must be positive.");
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "Height must be positive.");
        }

        ArgumentNullException.ThrowIfNull(rgbBytes);

        var expectedLength = checked((long)width * height * 3L);
        if (rgbBytes.Length != expectedLength)
        {
            throw new ArgumentException(
                $"RGB buffer length ({rgbBytes.Length}) does not match width * height * 3 ({expectedLength}).",
                nameof(rgbBytes));
        }

        if (rotationDegrees is not (0 or 90 or 180 or 270))
        {
            throw new ArgumentOutOfRangeException(nameof(rotationDegrees), rotationDegrees, "RotationDegrees must be 0, 90, 180, or 270.");
        }

        Width = width;
        Height = height;
        RgbBytes = rgbBytes;
        RotationDegrees = rotationDegrees;
        DpiX = dpiX;
        DpiY = dpiY;
    }

    /// <summary>
    /// Gets the image width in pixels.
    /// </summary>
    public int Width { get; }

    /// <summary>
    /// Gets the image height in pixels.
    /// </summary>
    public int Height { get; }

    /// <summary>
    /// Gets the tightly packed interleaved RGB24 pixel buffer (<c>R, G, B</c> per pixel, row-major top-to-bottom).
    /// </summary>
    public byte[] RgbBytes { get; }

    /// <summary>
    /// Gets the total number of pixels (<see cref="Width"/> * <see cref="Height"/>).
    /// </summary>
    public long PixelCount => (long)Width * Height;

    /// <summary>
    /// Gets the declared clockwise rotation in degrees (0, 90, 180, or 270).
    /// </summary>
    public int RotationDegrees { get; }

    /// <summary>
    /// Gets the horizontal resolution in dots per inch, if known.
    /// </summary>
    public double? DpiX { get; }

    /// <summary>
    /// Gets the vertical resolution in dots per inch, if known.
    /// </summary>
    public double? DpiY { get; }
}
