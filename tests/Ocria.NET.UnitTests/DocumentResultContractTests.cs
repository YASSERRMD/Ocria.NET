using Xunit;

namespace Ocria.NET.UnitTests;

public sealed class DocumentResultContractTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void CoordinateSpace_AcceptsRightAngleRotations(int rotationDegrees)
    {
        var space = new CoordinateSpace(CoordinateUnit.Pixels, CoordinateOrigin.TopLeft, rotationDegrees);

        Assert.Equal(CoordinateUnit.Pixels, space.Unit);
        Assert.Equal(CoordinateOrigin.TopLeft, space.Origin);
        Assert.Equal(rotationDegrees, space.RotationDegrees);
    }

    [Theory]
    [InlineData(-90)]
    [InlineData(45)]
    [InlineData(360)]
    public void CoordinateSpace_RejectsUnsupportedRotations(int rotationDegrees)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new CoordinateSpace(CoordinateUnit.Pixels, CoordinateOrigin.TopLeft, rotationDegrees));
    }

    [Fact]
    public void PageDimensions_RejectsInvalidValues()
    {
        var valid = new PageDimensions(595.0, 842.0, CoordinateUnit.Points);
        Assert.Equal(595.0, valid.Width);
        Assert.Equal(842.0, valid.Height);

        Assert.Throws<ArgumentOutOfRangeException>(() => new PageDimensions(0, 100, CoordinateUnit.Pixels));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PageDimensions(100, -1, CoordinateUnit.Pixels));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PageDimensions(double.NaN, 100, CoordinateUnit.Pixels));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PageDimensions(100, double.PositiveInfinity, CoordinateUnit.Pixels));
    }

    [Fact]
    public void BoundingBox_ComputesEdgesAndRejectsNegativeOrNonFinite()
    {
        var box = new BoundingBox(10.5, 20.0, 100.0, 25.5);
        Assert.Equal(110.5, box.Right);
        Assert.Equal(45.5, box.Bottom);

        Assert.Throws<ArgumentOutOfRangeException>(() => new BoundingBox(double.NaN, 0, 10, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BoundingBox(0, double.PositiveInfinity, 10, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BoundingBox(0, 0, -1, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BoundingBox(0, 0, 10, -0.1));
    }

    [Fact]
    public void DocumentParseResult_DistinguishesUnavailableMetadataFromEmptyCollections()
    {
        var textItem = new TextItem
        {
            Id = "p0-t0",
            PageIndex = 0,
            RawText = "Hello  World",
            NormalizedText = "Hello World",
            Bounds = new BoundingBox(10, 20, 120, 18),
            ReadingOrderIndex = 0,
            Confidence = null,
            Script = null
        };

        var cell = new TableCell
        {
            Id = "p0-tbl0-r0-c0",
            RowIndex = 0,
            ColumnIndex = 0,
            RowSpan = null,
            ColumnSpan = null,
            IsHeader = null,
            RawText = "Hello  World",
            NormalizedText = "Hello World",
            TextItemIds = [textItem.Id]
        };

        var table = new TableResult
        {
            Id = "p0-tbl0",
            PageIndex = 0,
            RowCount = 1,
            ColumnCount = 1,
            SupportsCellSpans = false,
            Cells = [cell]
        };

        var page = new PageResult
        {
            PageIndex = 0,
            Dimensions = new PageDimensions(1200, 1600, CoordinateUnit.Pixels),
            CoordinateSpace = new CoordinateSpace(CoordinateUnit.Pixels, CoordinateOrigin.TopLeft, 0),
            ContentSource = PageContentSource.Ocr,
            RawText = "Hello  World",
            NormalizedText = "Hello World",
            TextItems = [textItem],
            Blocks = null,
            Tables = [table]
        };

        var result = new DocumentParseResult
        {
            DocumentId = "doc-001",
            ContentSha256 = new string('a', 64),
            Pages = [page],
            RawText = page.RawText,
            NormalizedText = page.NormalizedText,
            Diagnostics = [],
            Provenance = new ModelProvenance
            {
                ModelName = "llamaindex/OCRia-nano-1",
                RuntimeName = "ONNX Runtime",
                ArtifactSha256Digests = null
            }
        };

        Assert.Equal("1.0.0", OcriaSchemaVersions.V1);
        Assert.Equal(OcriaSchemaVersions.V1, OcriaSchemaVersions.Current);
        Assert.Equal(OcriaSchemaVersions.Current, result.SchemaVersion);
        Assert.Equal(1, result.PageCount);
        Assert.Equal(1, result.Pages[0].PageNumber);
        Assert.Null(result.Pages[0].TextItems[0].Confidence);
        Assert.Null(result.Pages[0].TextItems[0].Script);
        Assert.Null(result.Pages[0].Blocks);
        Assert.NotNull(result.Pages[0].Tables);
        Assert.False(result.Pages[0].Tables![0].SupportsCellSpans);
        Assert.Null(result.Pages[0].Tables![0].Cells[0].RowSpan);
        Assert.Null(result.Pages[0].Tables![0].Cells[0].ColumnSpan);
        Assert.Empty(result.Diagnostics);
    }
}
