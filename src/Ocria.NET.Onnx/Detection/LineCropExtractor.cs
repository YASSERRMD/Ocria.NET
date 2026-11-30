// Ported from run-llama/liteparse (crates/liteparse/src/ocr/ocria/page.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using Ocria.NET.Onnx.Imaging;

namespace Ocria.NET.Onnx.Detection;

/// <summary>
/// Perspective-crops detected <see cref="TextQuad"/> regions into horizontal line images for routing and recognition.
/// </summary>
public static class LineCropExtractor
{
    /// <summary>
    /// Extracts a bicubic perspective-warped crop for a detected text-line quad.
    /// Vertical boxes (<c>height / width &gt;= 1.5</c>) are rotated counter-clockwise by 90 degrees into horizontal orientation.
    /// </summary>
    /// <param name="pageImage">Source page RGB or grayscale image.</param>
    /// <param name="quad">Detected line quadrilateral in [TL, TR, BR, BL] order.</param>
    /// <returns>The extracted <see cref="OcriaPixelBuffer"/> crop.</returns>
    public static OcriaPixelBuffer CropLine(OcriaPixelBuffer pageImage, TextQuad quad)
    {
        ArgumentNullException.ThrowIfNull(pageImage);

        var w = Math.Max(2, (int)MathF.Max(Distance(quad.TopLeft, quad.TopRight), Distance(quad.BottomRight, quad.BottomLeft)));
        var h = Math.Max(2, (int)MathF.Max(Distance(quad.TopLeft, quad.BottomLeft), Distance(quad.TopRight, quad.BottomRight)));

        (float X, float Y)[] dst =
        [
            (0.0f, 0.0f),
            (w, 0.0f),
            (w, h),
            (0.0f, h)
        ];

        var homography = OcriaImageOps.PerspectiveTransform(quad.Corners, dst);
        var crop = OcriaImageOps.WarpPerspectiveCubic(pageImage, homography, w, h);

        return (double)h / w >= 1.5
            ? OcriaImageOps.Rot90CounterClockwise(crop, 1)
            : crop;
    }

    private static float Distance((float X, float Y) a, (float X, float Y) b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return MathF.Sqrt((dx * dx) + (dy * dy));
    }
}
