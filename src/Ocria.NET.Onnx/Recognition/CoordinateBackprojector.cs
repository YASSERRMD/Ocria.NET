// Backprojection formulas aligned with run-llama/liteparse (crates/liteparse/src/ocr/ocria/page.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using Ocria.NET.Onnx.Detection;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Backprojects cropped line quads and per-word horizontal spans into original unrotated page pixel coordinates.
/// </summary>
public static class CoordinateBackprojector
{
    /// <summary>
    /// Maps a quad detected in a possibly flipped or quarter-turned working image back into original page pixel coordinates.
    /// </summary>
    /// <param name="quad">Detected quad in the working image.</param>
    /// <param name="flipped180">True when the working image was rotated 180 degrees.</param>
    /// <param name="turnedSidewaysCcw90">True when the working image was rotated 90 degrees counter-clockwise (matching <c>rot90(1)</c>).</param>
    /// <param name="originalWidth">Original unrotated page width in pixels.</param>
    /// <param name="originalHeight">Original unrotated page height in pixels.</param>
    /// <returns>The backprojected <see cref="TextQuad"/> in original page coordinates.</returns>
    public static TextQuad BackprojectQuad(
        TextQuad quad,
        bool flipped180,
        bool turnedSidewaysCcw90,
        int originalWidth,
        int originalHeight)
    {
        var workingWidth = turnedSidewaysCcw90 ? originalHeight : originalWidth;
        var workingHeight = turnedSidewaysCcw90 ? originalWidth : originalHeight;

        var corners = quad.Corners;
        if (flipped180)
        {
            for (var i = 0; i < 4; i++)
            {
                corners[i] = (workingWidth - 1.0f - corners[i].X, workingHeight - 1.0f - corners[i].Y);
            }
        }

        if (turnedSidewaysCcw90)
        {
            // Inverse of rot90(1): orig_x = orig_w - 1 - y', orig_y = x'
            for (var i = 0; i < 4; i++)
            {
                corners[i] = (originalWidth - 1.0f - corners[i].Y, corners[i].X);
            }
        }

        for (var i = 0; i < 4; i++)
        {
            corners[i] = (
                Math.Clamp(corners[i].X, 0f, originalWidth),
                Math.Clamp(corners[i].Y, 0f, originalHeight));
        }

        return new TextQuad(corners[0], corners[1], corners[2], corners[3]);
    }

    /// <summary>
    /// Projects a word's normalized horizontal span within a line crop back onto the line's <see cref="TextQuad"/> in page pixel coordinates.
    /// </summary>
    /// <param name="lineQuad">Line quadrilateral in page pixel coordinates ([TL, TR, BR, BL]).</param>
    /// <param name="span">Normalized horizontal span [StartFraction, EndFraction] in [0, 1].</param>
    /// <returns>The word's axis-aligned <see cref="BoundingBox"/> in page pixel coordinates.</returns>
    public static BoundingBox ProjectWordSpan(TextQuad lineQuad, LineWordSpan span)
    {
        var s0 = Math.Clamp(span.StartFraction, 0f, 1f);
        var s1 = Math.Clamp(span.EndFraction, s0, 1f);

        var tl = Lerp(lineQuad.TopLeft, lineQuad.TopRight, s0);
        var tr = Lerp(lineQuad.TopLeft, lineQuad.TopRight, s1);
        var br = Lerp(lineQuad.BottomLeft, lineQuad.BottomRight, s1);
        var bl = Lerp(lineQuad.BottomLeft, lineQuad.BottomRight, s0);

        return new TextQuad(tl, tr, br, bl).ToBoundingBox();
    }

    private static (float X, float Y) Lerp((float X, float Y) a, (float X, float Y) b, float t) =>
        (a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));
}
