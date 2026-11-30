using System.Text.Json.Serialization;

namespace Ocria.NET;

/// <summary>
/// Identifies the unit of measurement for page dimensions and bounding box coordinates.
/// </summary>
public enum CoordinateUnit
{
    /// <summary>
    /// Raster image pixels.
    /// </summary>
    Pixels = 0,

    /// <summary>
    /// Typographic PDF points (1/72 inch).
    /// </summary>
    Points = 1,

    /// <summary>
    /// Normalized coordinates in the range [0.0, 1.0].
    /// </summary>
    Normalized = 2
}

/// <summary>
/// Identifies the coordinate origin corner for a page coordinate space.
/// </summary>
public enum CoordinateOrigin
{
    /// <summary>
    /// Origin (0, 0) is at the top-left corner, with Y increasing downward.
    /// </summary>
    TopLeft = 0,

    /// <summary>
    /// Origin (0, 0) is at the bottom-left corner, with Y increasing upward.
    /// </summary>
    BottomLeft = 1
}

/// <summary>
/// Describes the coordinate system in which page geometry and bounding boxes are expressed.
/// </summary>
public sealed record CoordinateSpace
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CoordinateSpace"/> record.
    /// </summary>
    /// <param name="unit">Coordinate measurement unit.</param>
    /// <param name="origin">Origin corner convention.</param>
    /// <param name="rotationDegrees">Clockwise page rotation in degrees (0, 90, 180, or 270).</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="rotationDegrees"/> is not a right-angle multiple (0, 90, 180, or 270).
    /// </exception>
    public CoordinateSpace(CoordinateUnit unit, CoordinateOrigin origin, int rotationDegrees = 0)
    {
        if (rotationDegrees is not (0 or 90 or 180 or 270))
        {
            throw new ArgumentOutOfRangeException(
                nameof(rotationDegrees),
                rotationDegrees,
                "RotationDegrees must be 0, 90, 180, or 270.");
        }

        Unit = unit;
        Origin = origin;
        RotationDegrees = rotationDegrees;
    }

    /// <summary>
    /// Gets the measurement unit for coordinates in this space.
    /// </summary>
    public CoordinateUnit Unit { get; }

    /// <summary>
    /// Gets the coordinate origin corner.
    /// </summary>
    public CoordinateOrigin Origin { get; }

    /// <summary>
    /// Gets the clockwise page rotation in degrees (0, 90, 180, or 270).
    /// </summary>
    public int RotationDegrees { get; }
}

/// <summary>
/// Represents the width and height of a document page in declared units.
/// </summary>
public sealed record PageDimensions
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PageDimensions"/> record.
    /// </summary>
    /// <param name="width">Page width; must be finite and positive.</param>
    /// <param name="height">Page height; must be finite and positive.</param>
    /// <param name="unit">Unit of measurement for <paramref name="width"/> and <paramref name="height"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when <paramref name="width"/> or <paramref name="height"/> is not finite or not positive.
    /// </exception>
    public PageDimensions(double width, double height, CoordinateUnit unit)
    {
        if (!double.IsFinite(width) || width <= 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "Width must be a finite positive number.");
        }

        if (!double.IsFinite(height) || height <= 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "Height must be a finite positive number.");
        }

        Width = width;
        Height = height;
        Unit = unit;
    }

    /// <summary>
    /// Gets the page width in <see cref="Unit"/>.
    /// </summary>
    public double Width { get; }

    /// <summary>
    /// Gets the page height in <see cref="Unit"/>.
    /// </summary>
    public double Height { get; }

    /// <summary>
    /// Gets the measurement unit of the page dimensions.
    /// </summary>
    public CoordinateUnit Unit { get; }
}

/// <summary>
/// Represents an axis-aligned bounding box within a page's declared <see cref="CoordinateSpace"/>.
/// </summary>
public sealed record BoundingBox
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoundingBox"/> record.
    /// </summary>
    /// <param name="x">Horizontal origin coordinate.</param>
    /// <param name="y">Vertical origin coordinate.</param>
    /// <param name="width">Box width; must be finite and non-negative.</param>
    /// <param name="height">Box height; must be finite and non-negative.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Thrown when coordinates are non-finite or dimensions are negative.
    /// </exception>
    public BoundingBox(double x, double y, double width, double height)
    {
        if (!double.IsFinite(x))
        {
            throw new ArgumentOutOfRangeException(nameof(x), x, "X must be finite.");
        }

        if (!double.IsFinite(y))
        {
            throw new ArgumentOutOfRangeException(nameof(y), y, "Y must be finite.");
        }

        if (!double.IsFinite(width) || width < 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "Width must be finite and non-negative.");
        }

        if (!double.IsFinite(height) || height < 0d)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "Height must be finite and non-negative.");
        }

        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    /// <summary>
    /// Gets the horizontal origin coordinate.
    /// </summary>
    public double X { get; }

    /// <summary>
    /// Gets the vertical origin coordinate.
    /// </summary>
    public double Y { get; }

    /// <summary>
    /// Gets the bounding box width.
    /// </summary>
    public double Width { get; }

    /// <summary>
    /// Gets the bounding box height.
    /// </summary>
    public double Height { get; }

    /// <summary>
    /// Gets the right edge coordinate (<see cref="X"/> + <see cref="Width"/>).
    /// </summary>
    [JsonIgnore]
    public double Right => X + Width;

    /// <summary>
    /// Gets the bottom/far edge coordinate (<see cref="Y"/> + <see cref="Height"/>).
    /// </summary>
    [JsonIgnore]
    public double Bottom => Y + Height;
}
