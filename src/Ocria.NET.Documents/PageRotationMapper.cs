namespace Ocria.NET.Documents;

/// <summary>
/// Rotates raster images and transforms top-left bounding boxes across 0, 90, 180, and 270 degree clockwise orientations.
/// </summary>
public static class PageRotationMapper
{
    /// <summary>
    /// Normalizes a right-angle rotation in degrees to 0, 90, 180, or 270.
    /// </summary>
    /// <param name="degrees">Rotation in degrees (must be a multiple of 90).</param>
    /// <returns>Normalized clockwise rotation in {0, 90, 180, 270}.</returns>
    public static int NormalizeRightAngle(int degrees)
    {
        if (degrees % 90 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(degrees), degrees, "Rotation must be a multiple of 90 degrees.");
        }

        return ((degrees % 360) + 360) % 360;
    }

    /// <summary>
    /// Rotates <paramref name="image"/> clockwise by <paramref name="clockwiseDegrees"/> (0, 90, 180, or 270).
    /// </summary>
    /// <param name="image">Input RGB24 image.</param>
    /// <param name="clockwiseDegrees">Clockwise rotation angle (multiple of 90).</param>
    /// <returns>The rotated <see cref="RasterImage"/>.</returns>
    public static RasterImage RotateClockwise(RasterImage image, int clockwiseDegrees)
    {
        ArgumentNullException.ThrowIfNull(image);
        var angle = NormalizeRightAngle(clockwiseDegrees);
        if (angle == 0)
        {
            return image;
        }

        var w = image.Width;
        var h = image.Height;
        var src = image.RgbBytes;

        if (angle == 180)
        {
            var dst = new byte[src.Length];
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var s = ((y * w) + x) * 3;
                    var d = ((((h - 1 - y) * w) + (w - 1 - x)) * 3);
                    dst[d] = src[s];
                    dst[d + 1] = src[s + 1];
                    dst[d + 2] = src[s + 2];
                }
            }

            return new RasterImage(w, h, dst, NormalizeRightAngle(image.RotationDegrees + 180), image.DpiX, image.DpiY);
        }

        var outW = h;
        var outH = w;
        var rotated = new byte[src.Length];

        if (angle == 90)
        {
            for (var y = 0; y < h; y++)
            {
                for (var x = 0; x < w; x++)
                {
                    var nx = h - 1 - y;
                    var ny = x;
                    var s = ((y * w) + x) * 3;
                    var d = ((ny * outW) + nx) * 3;
                    rotated[d] = src[s];
                    rotated[d + 1] = src[s + 1];
                    rotated[d + 2] = src[s + 2];
                }
            }

            return new RasterImage(outW, outH, rotated, NormalizeRightAngle(image.RotationDegrees + 90), image.DpiY, image.DpiX);
        }

        // 270 degrees clockwise (90 degrees counter-clockwise)
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var nx = y;
                var ny = w - 1 - x;
                var s = ((y * w) + x) * 3;
                var d = ((ny * outW) + nx) * 3;
                rotated[d] = src[s];
                rotated[d + 1] = src[s + 1];
                rotated[d + 2] = src[s + 2];
            }
        }

        return new RasterImage(outW, outH, rotated, NormalizeRightAngle(image.RotationDegrees + 270), image.DpiY, image.DpiX);
    }

    /// <summary>
    /// Maps a top-left bounding box forward through a clockwise rotation of a page of size (<paramref name="pageWidth"/>, <paramref name="pageHeight"/>).
    /// </summary>
    /// <param name="box">Bounding box in source top-left coordinates.</param>
    /// <param name="pageWidth">Source page width.</param>
    /// <param name="pageHeight">Source page height.</param>
    /// <param name="clockwiseDegrees">Clockwise rotation angle (multiple of 90).</param>
    /// <returns>The transformed <see cref="BoundingBox"/> in the rotated top-left coordinate space.</returns>
    public static BoundingBox MapBoxClockwise(
        BoundingBox box,
        double pageWidth,
        double pageHeight,
        int clockwiseDegrees)
    {
        ArgumentNullException.ThrowIfNull(box);
        if (!double.IsFinite(pageWidth) || pageWidth <= 0 || !double.IsFinite(pageHeight) || pageHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageWidth), "Page dimensions must be finite positive numbers.");
        }

        var angle = NormalizeRightAngle(clockwiseDegrees);
        return angle switch
        {
            0 => box,
            90 => new BoundingBox(
                Math.Max(0d, pageHeight - box.Bottom),
                box.X,
                box.Height,
                box.Width),
            180 => new BoundingBox(
                Math.Max(0d, pageWidth - box.Right),
                Math.Max(0d, pageHeight - box.Bottom),
                box.Width,
                box.Height),
            270 => new BoundingBox(
                box.Y,
                Math.Max(0d, pageWidth - box.Right),
                box.Height,
                box.Width),
            _ => throw new InvalidOperationException("Unreachable rotation angle.")
        };
    }

    /// <summary>
    /// Maps a bounding box from a rotated image back into the original unrotated image space.
    /// </summary>
    /// <param name="rotatedBox">Bounding box in the rotated space.</param>
    /// <param name="rotatedWidth">Width of the rotated space.</param>
    /// <param name="rotatedHeight">Height of the rotated space.</param>
    /// <param name="appliedClockwiseDegrees">Clockwise rotation that had been applied to produce the rotated space.</param>
    /// <returns>The bounding box mapped back to the original unrotated top-left coordinate space.</returns>
    public static BoundingBox MapBoxInverse(
        BoundingBox rotatedBox,
        double rotatedWidth,
        double rotatedHeight,
        int appliedClockwiseDegrees)
    {
        var inverseAngle = NormalizeRightAngle(-appliedClockwiseDegrees);
        return MapBoxClockwise(rotatedBox, rotatedWidth, rotatedHeight, inverseAngle);
    }
}
