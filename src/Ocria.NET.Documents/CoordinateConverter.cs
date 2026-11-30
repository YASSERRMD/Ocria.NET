namespace Ocria.NET.Documents;

/// <summary>
/// Converts bounding boxes between coordinate units (<see cref="CoordinateUnit"/>) and origins (<see cref="CoordinateOrigin"/>).
/// </summary>
public static class CoordinateConverter
{
    /// <summary>
    /// Converts a bounding box from <paramref name="sourceSpace"/> (within <paramref name="sourceDimensions"/>)
    /// into <paramref name="targetSpace"/> (within <paramref name="targetDimensions"/>).
    /// </summary>
    /// <param name="box">Source bounding box.</param>
    /// <param name="sourceDimensions">Page dimensions expressed in <paramref name="sourceSpace"/> units.</param>
    /// <param name="sourceSpace">Source coordinate space.</param>
    /// <param name="targetDimensions">Target page dimensions expressed in <paramref name="targetSpace"/> units.</param>
    /// <param name="targetSpace">Target coordinate space.</param>
    /// <returns>The converted <see cref="BoundingBox"/>.</returns>
    public static BoundingBox Convert(
        BoundingBox box,
        PageDimensions sourceDimensions,
        CoordinateSpace sourceSpace,
        PageDimensions targetDimensions,
        CoordinateSpace targetSpace)
    {
        ArgumentNullException.ThrowIfNull(box);
        ArgumentNullException.ThrowIfNull(sourceDimensions);
        ArgumentNullException.ThrowIfNull(sourceSpace);
        ArgumentNullException.ThrowIfNull(targetDimensions);
        ArgumentNullException.ThrowIfNull(targetSpace);

        // Normalize into [0, 1] top-left space first.
        var nx = box.X / sourceDimensions.Width;
        var nw = box.Width / sourceDimensions.Width;
        var nh = box.Height / sourceDimensions.Height;
        var nyTopLeft = sourceSpace.Origin == CoordinateOrigin.TopLeft
            ? box.Y / sourceDimensions.Height
            : (sourceDimensions.Height - box.Y - box.Height) / sourceDimensions.Height;

        var normalizedTopLeft = new BoundingBox(
            Math.Clamp(nx, 0d, 1d),
            Math.Clamp(nyTopLeft, 0d, 1d),
            Math.Clamp(nw, 0d, 1d),
            Math.Clamp(nh, 0d, 1d));

        // Apply rotation delta if source and target spaces differ in rotation.
        var rotationDelta = PageRotationMapper.NormalizeRightAngle(targetSpace.RotationDegrees - sourceSpace.RotationDegrees);
        if (rotationDelta != 0)
        {
            normalizedTopLeft = PageRotationMapper.MapBoxClockwise(normalizedTopLeft, 1d, 1d, rotationDelta);
        }

        var tx = normalizedTopLeft.X * targetDimensions.Width;
        var tw = normalizedTopLeft.Width * targetDimensions.Width;
        var th = normalizedTopLeft.Height * targetDimensions.Height;
        var ty = targetSpace.Origin == CoordinateOrigin.TopLeft
            ? normalizedTopLeft.Y * targetDimensions.Height
            : targetDimensions.Height - ((normalizedTopLeft.Y + normalizedTopLeft.Height) * targetDimensions.Height);

        return new BoundingBox(
            Math.Clamp(tx, 0d, targetDimensions.Width),
            Math.Clamp(ty, 0d, targetDimensions.Height),
            Math.Clamp(tw, 0d, targetDimensions.Width),
            Math.Clamp(th, 0d, targetDimensions.Height));
    }

    /// <summary>
    /// Converts pixel coordinates into PDF points given page pixel dimensions and PDF point dimensions.
    /// </summary>
    /// <param name="pixelBox">Bounding box in top-left pixels.</param>
    /// <param name="pixelWidth">Raster image width in pixels.</param>
    /// <param name="pixelHeight">Raster image height in pixels.</param>
    /// <param name="pdfWidthPoints">PDF page width in points.</param>
    /// <param name="pdfHeightPoints">PDF page height in points.</param>
    /// <returns>The equivalent top-left bounding box in PDF points.</returns>
    public static BoundingBox PixelsToTopLeftPoints(
        BoundingBox pixelBox,
        int pixelWidth,
        int pixelHeight,
        double pdfWidthPoints,
        double pdfHeightPoints)
    {
        return Convert(
            pixelBox,
            new PageDimensions(pixelWidth, pixelHeight, CoordinateUnit.Pixels),
            new CoordinateSpace(CoordinateUnit.Pixels, CoordinateOrigin.TopLeft, 0),
            new PageDimensions(pdfWidthPoints, pdfHeightPoints, CoordinateUnit.Points),
            new CoordinateSpace(CoordinateUnit.Points, CoordinateOrigin.TopLeft, 0));
    }
}
