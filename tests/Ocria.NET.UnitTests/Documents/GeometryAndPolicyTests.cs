using Ocria.NET.Documents;
using Xunit;

namespace Ocria.NET.UnitTests.Documents;

public sealed class GeometryAndPolicyTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void PageRotationMapper_RoundTripsBoundingBoxesAndPixels(int degrees)
    {
        var pixels = new byte[4 * 2 * 3];
        pixels[0] = 200; // top-left pixel marker
        var image = new RasterImage(4, 2, pixels);

        var rotated = PageRotationMapper.RotateClockwise(image, degrees);
        var restored = PageRotationMapper.RotateClockwise(rotated, -degrees);
        Assert.Equal(image.Width, restored.Width);
        Assert.Equal(image.Height, restored.Height);
        Assert.Equal(image.RgbBytes, restored.RgbBytes);

        var originalBox = new BoundingBox(10, 20, 80, 30);
        var forward = PageRotationMapper.MapBoxClockwise(originalBox, 400, 200, degrees);
        var rotW = degrees is 90 or 270 ? 200 : 400;
        var rotH = degrees is 90 or 270 ? 400 : 200;
        var back = PageRotationMapper.MapBoxInverse(forward, rotW, rotH, degrees);

        Assert.Equal(originalBox.X, back.X, precision: 6);
        Assert.Equal(originalBox.Y, back.Y, precision: 6);
        Assert.Equal(originalBox.Width, back.Width, precision: 6);
        Assert.Equal(originalBox.Height, back.Height, precision: 6);
    }

    [Fact]
    public void CoordinateConverter_ConvertsBetweenPixelsPointsAndBottomLeftOrigin()
    {
        var pixelBox = new BoundingBox(100, 200, 300, 50);
        var pointsBox = CoordinateConverter.PixelsToTopLeftPoints(pixelBox, 1000, 2000, 500, 1000);

        Assert.Equal(50d, pointsBox.X, precision: 6);
        Assert.Equal(100d, pointsBox.Y, precision: 6);
        Assert.Equal(150d, pointsBox.Width, precision: 6);
        Assert.Equal(25d, pointsBox.Height, precision: 6);

        var bottomLeft = CoordinateConverter.Convert(
            pointsBox,
            new PageDimensions(500, 1000, CoordinateUnit.Points),
            new CoordinateSpace(CoordinateUnit.Points, CoordinateOrigin.TopLeft, 0),
            new PageDimensions(500, 1000, CoordinateUnit.Points),
            new CoordinateSpace(CoordinateUnit.Points, CoordinateOrigin.BottomLeft, 0));

        Assert.Equal(50d, bottomLeft.X, precision: 6);
        Assert.Equal(875d, bottomLeft.Y, precision: 6);
        Assert.Equal(150d, bottomLeft.Width, precision: 6);
        Assert.Equal(25d, bottomLeft.Height, precision: 6);
    }

    [Fact]
    public void ScannedPagePolicy_FallsBackToOcrForCorruptTextOrFullPageScans()
    {
        var garbled = new NativePdfPageInfo
        {
            PageIndex = 0,
            Dimensions = new PageDimensions(612, 792, CoordinateUnit.Points),
            RotationDegrees = 0,
            TextItems = [],
            RawText = "\uFFFD\uFFFD\uFFFD\uFFFD\uFFFDabcde",
            NormalizedText = "\uFFFD\uFFFD\uFFFD\uFFFD\uFFFDabcde",
            EmbeddedImageCount = 0,
            MaxImageCoverageRatio = 0
        };

        Assert.Equal(PageExtractionStrategy.RequireOcr, ScannedPagePolicy.Evaluate(garbled, PdfTextExtractionMode.Auto));
        Assert.Equal(PageExtractionStrategy.UseNativeText, ScannedPagePolicy.Evaluate(garbled, PdfTextExtractionMode.NativeTextOnly));

        var scanned = garbled with
        {
            RawText = "1",
            NormalizedText = "1",
            EmbeddedImageCount = 1,
            MaxImageCoverageRatio = 0.95
        };

        Assert.Equal(PageExtractionStrategy.RequireOcr, ScannedPagePolicy.Evaluate(scanned, PdfTextExtractionMode.Auto));
    }
}
