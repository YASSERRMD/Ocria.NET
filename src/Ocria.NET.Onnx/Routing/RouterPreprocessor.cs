// Ported from run-llama/liteparse (crates/liteparse/src/ocr/ocria/rec.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using Ocria.NET.Onnx.Imaging;

namespace Ocria.NET.Onnx.Routing;

/// <summary>
/// Preprocesses cropped text-line images for OCRia-nano-1 <c>router.onnx</c> inference.
/// </summary>
public static class RouterPreprocessor
{
    /// <summary>
    /// Standard input height (32 pixels) shared by the script router and all line recognizers.
    /// </summary>
    public const int LineHeight = 32;

    /// <summary>
    /// Fixed input width (512 pixels) expected by <c>router.onnx</c>.
    /// </summary>
    public const int RouterWidth = 512;

    /// <summary>
    /// Converts a line crop to grayscale and resizes it to height 32 preserving aspect ratio within [<paramref name="minWidth"/>, <paramref name="maxWidth"/>].
    /// </summary>
    /// <param name="crop">Input RGB or grayscale line crop.</param>
    /// <param name="minWidth">Minimum resized width in pixels.</param>
    /// <param name="maxWidth">Maximum resized width in pixels.</param>
    /// <returns>Grayscale line image of height 32.</returns>
    public static OcriaPixelBuffer ResizeLineToHeight32(OcriaPixelBuffer crop, int minWidth, int maxWidth)
    {
        ArgumentNullException.ThrowIfNull(crop);

        var gray = OcriaImageOps.ToGray(crop);
        var scaledW = (int)Math.Round(
            (double)gray.Width * LineHeight / Math.Max(1, gray.Height),
            MidpointRounding.ToEven);
        var targetW = Math.Clamp(scaledW, minWidth, maxWidth);

        return gray.Height > LineHeight
            ? OcriaImageOps.ResizeArea(gray, targetW, LineHeight)
            : OcriaImageOps.ResizeLinear(gray, targetW, LineHeight);
    }

    /// <summary>
    /// Prepares a single line crop as a flat <c>32 * 512</c> float slice normalized to [-1, +1] by tiling/truncating horizontally.
    /// </summary>
    /// <param name="crop">Input line crop.</param>
    /// <returns>Float array of length <c>32 * 512</c>.</returns>
    public static float[] PrepareSingle(OcriaPixelBuffer crop)
    {
        var resized = ResizeLineToHeight32(crop, minWidth: 8, maxWidth: int.MaxValue);
        var output = new float[LineHeight * RouterWidth];
        var src = resized.Data;
        var w = resized.Width;

        for (var y = 0; y < LineHeight; y++)
        {
            var srcRow = y * w;
            var dstRow = y * RouterWidth;
            for (var x = 0; x < RouterWidth; x++)
            {
                output[dstRow + x] = (src[srcRow + (x % w)] / 127.5f) - 1.0f;
            }
        }

        return output;
    }

    /// <summary>
    /// Builds a batched <c>FLOAT[N, 1, 32, 512]</c> router input tensor buffer from multiple crops.
    /// </summary>
    /// <param name="crops">Batch of line crops.</param>
    /// <returns>Flat float array of length <c>crops.Count * 32 * 512</c>.</returns>
    public static float[] PrepareBatch(IReadOnlyList<OcriaPixelBuffer> crops)
    {
        ArgumentNullException.ThrowIfNull(crops);

        const int singleLen = LineHeight * RouterWidth;
        var batch = new float[crops.Count * singleLen];
        for (var i = 0; i < crops.Count; i++)
        {
            var single = PrepareSingle(crops[i]);
            Array.Copy(single, 0, batch, i * singleLen, singleLen);
        }

        return batch;
    }
}
