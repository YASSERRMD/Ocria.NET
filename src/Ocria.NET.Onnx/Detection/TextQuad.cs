namespace Ocria.NET.Onnx.Detection;

/// <summary>
/// Represents an oriented text-line quadrilateral ordered as [TopLeft, TopRight, BottomRight, BottomLeft] along the text baseline.
/// </summary>
public readonly record struct TextQuad(
    (float X, float Y) TopLeft,
    (float X, float Y) TopRight,
    (float X, float Y) BottomRight,
    (float X, float Y) BottomLeft)
{
    /// <summary>
    /// Gets the four corners as a 4-element array in [TL, TR, BR, BL] order.
    /// </summary>
    public (float X, float Y)[] Corners => [TopLeft, TopRight, BottomRight, BottomLeft];

    /// <summary>
    /// Gets the Euclidean length of the left edge (line height).
    /// </summary>
    public float LineHeight => MathF.Sqrt(
        ((BottomLeft.X - TopLeft.X) * (BottomLeft.X - TopLeft.X)) +
        ((BottomLeft.Y - TopLeft.Y) * (BottomLeft.Y - TopLeft.Y)));

    /// <summary>
    /// Gets the Euclidean length of the top edge (line width).
    /// </summary>
    public float LineWidth => MathF.Sqrt(
        ((TopRight.X - TopLeft.X) * (TopRight.X - TopLeft.X)) +
        ((TopRight.Y - TopLeft.Y) * (TopRight.Y - TopLeft.Y)));

    /// <summary>
    /// Computes the axis-aligned <see cref="BoundingBox"/> enclosing all four corners.
    /// </summary>
    /// <returns>The axis-aligned bounding box.</returns>
    public BoundingBox ToBoundingBox()
    {
        var minX = MathF.Min(MathF.Min(TopLeft.X, TopRight.X), MathF.Min(BottomRight.X, BottomLeft.X));
        var minY = MathF.Min(MathF.Min(TopLeft.Y, TopRight.Y), MathF.Min(BottomRight.Y, BottomLeft.Y));
        var maxX = MathF.Max(MathF.Max(TopLeft.X, TopRight.X), MathF.Max(BottomRight.X, BottomLeft.X));
        var maxY = MathF.Max(MathF.Max(TopLeft.Y, TopRight.Y), MathF.Max(BottomRight.Y, BottomLeft.Y));
        return new BoundingBox(minX, minY, Math.Max(0f, maxX - minX), Math.Max(0f, maxY - minY));
    }
}
