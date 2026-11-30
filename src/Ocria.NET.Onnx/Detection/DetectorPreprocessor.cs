// Ported from run-llama/liteparse (crates/liteparse/src/ocr/ocria/det.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using Ocria.NET.Onnx.Imaging;

namespace Ocria.NET.Onnx.Detection;

/// <summary>
/// Holds a prepared NCHW detector input tensor alongside scale factors back to the original page image.
/// </summary>
public sealed record DetectorTensorInput
{
    /// <summary>
    /// Gets the flat NCHW <c>FLOAT[1, 3, Height, Width]</c> tensor data normalized to [-1, +1].
    /// </summary>
    public required float[] TensorData { get; init; }

    /// <summary>
    /// Gets the tensor width (positive multiple of 32).
    /// </summary>
    public required int Width { get; init; }

    /// <summary>
    /// Gets the tensor height (positive multiple of 32).
    /// </summary>
    public required int Height { get; init; }

    /// <summary>
    /// Gets the horizontal scale ratio (<c>Width / OriginalWidth</c>).
    /// </summary>
    public required double ScaleX { get; init; }

    /// <summary>
    /// Gets the vertical scale ratio (<c>Height / OriginalHeight</c>).
    /// </summary>
    public required double ScaleY { get; init; }

    /// <summary>
    /// Gets the uniform long-side scale factor (<c>min(longSide / max(W, H), 1.0)</c>).
    /// </summary>
    public required double ResizeScale { get; init; }

    /// <summary>
    /// Gets the original input image width in pixels.
    /// </summary>
    public required int OriginalWidth { get; init; }

    /// <summary>
    /// Gets the original input image height in pixels.
    /// </summary>
    public required int OriginalHeight { get; init; }
}

/// <summary>
/// Prepares page images for OCRia-nano-1 <c>det.onnx</c> inference.
/// </summary>
public static class DetectorPreprocessor
{
    /// <summary>
    /// Default maximum long-side length used by OCRia-nano-1 text detection.
    /// </summary>
    public const int DefaultLongSide = 1600;

    /// <summary>
    /// Resizes an RGB image (never enlarging) to multiples of 32 and builds the NCHW normalized input tensor.
    /// </summary>
    /// <param name="image">Input 3-channel RGB image.</param>
    /// <param name="longSide">Maximum target long-side dimension (defaults to <see cref="DefaultLongSide"/>).</param>
    /// <returns>The prepared <see cref="DetectorTensorInput"/>.</returns>
    public static DetectorTensorInput Prepare(OcriaPixelBuffer image, int longSide = DefaultLongSide)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Channels != 3)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "Detector input image must have 3 RGB channels.");
        }

        if (longSide < 32)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "Detector longSide must be at least 32.");
        }

        double bigH = image.Height;
        double bigW = image.Width;
        var s = Math.Min(longSide / Math.Max(bigH, bigW), 1.0);
        var h = Math.Max(32, (int)Math.Round(bigH * s / 32.0, MidpointRounding.ToEven) * 32);
        var w = Math.Max(32, (int)Math.Round(bigW * s / 32.0, MidpointRounding.ToEven) * 32);
        var sx = w / bigW;
        var sy = h / bigH;

        var resized = OcriaImageOps.ResizeArea(image, w, h);
        var planeSize = h * w;
        var tensor = new float[3 * planeSize];
        var pixels = resized.Data;

        for (var i = 0; i < planeSize; i++)
        {
            var p = i * 3;
            tensor[i] = (pixels[p] / 127.5f) - 1.0f;
            tensor[planeSize + i] = (pixels[p + 1] / 127.5f) - 1.0f;
            tensor[(2 * planeSize) + i] = (pixels[p + 2] / 127.5f) - 1.0f;
        }

        return new DetectorTensorInput
        {
            TensorData = tensor,
            Width = w,
            Height = h,
            ScaleX = sx,
            ScaleY = sy,
            ResizeScale = s,
            OriginalWidth = image.Width,
            OriginalHeight = image.Height
        };
    }
}
