using Ocria.NET.Documents;
using Ocria.NET.Onnx.Pipeline;
using Xunit;

namespace Ocria.NET.IntegrationTests;

public sealed class MultiFormatAndRangeTests
{
    private static string FixturePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    [Theory]
    [InlineData("english_sample.png", DocumentInputFormat.Png, 900, 420)]
    [InlineData("english_sample.jpg", DocumentInputFormat.Jpeg, 900, 420)]
    [InlineData("english_sample.webp", DocumentInputFormat.WebP, 900, 420)]
    [InlineData("english_sample.bmp", DocumentInputFormat.Bmp, 480, 140)]
    [InlineData("blank_page.png", DocumentInputFormat.Png, 400, 300)]
    [InlineData("english_rotated_180.png", DocumentInputFormat.Png, 900, 420)]
    [InlineData("cyrillic_sample.png", DocumentInputFormat.Png, 900, 300)]
    public async Task Ingestion_DecodesAllSupportedImageFormatsWithExactDimensions(
        string fileName,
        DocumentInputFormat expectedFormat,
        int expectedWidth,
        int expectedHeight)
    {
        var service = new DocumentIngestionService();
        await using var stream = File.OpenRead(FixturePath(fileName));

        var doc = await service.IngestDocumentAsync(stream, DocumentInputOptions.Default);

        Assert.Equal(expectedFormat, doc.Format);
        Assert.Equal(1, doc.SourcePageCount);
        Assert.Single(doc.Pages);
        var page = doc.Pages[0];
        Assert.True(page.RequiresOcr);
        Assert.Equal(expectedWidth, page.PixelWidth);
        Assert.Equal(expectedHeight, page.PixelHeight);
        Assert.NotNull(page.Rgb24Bytes);
        Assert.Equal(expectedWidth * expectedHeight * 3, page.Rgb24Bytes!.Length);
        Assert.Equal(64, doc.ContentSha256.Length);
    }

    [Fact]
    public async Task Ingestion_RejectsDeclaredFormatMismatch()
    {
        var service = new DocumentIngestionService();
        await using var stream = File.OpenRead(FixturePath("english_sample.jpg"));

        var ex = await Assert.ThrowsAsync<OcriaUnsupportedFormatException>(
            () => service.IngestDocumentAsync(stream, new DocumentInputOptions { Format = DocumentInputFormat.Png }));

        Assert.Equal(OcriaErrorCode.UnsupportedFormat, ex.ErrorCode);
    }

    [Fact]
    public async Task NativePdf_PreservesExactVisualLinesAndNormalizesLigatures()
    {
        var service = new DocumentIngestionService();
        using var parser = new OcriaDocumentParser(
            new OcriaRuntimeOptions { ModelDirectory = Path.GetTempPath() },
            service);

        await using var stream = File.OpenRead(FixturePath("digital_multipage.pdf"));
        var result = await parser.ParseAsync(
            stream,
            new DocumentInputOptions { PdfTextMode = PdfTextExtractionMode.NativeTextOnly });

        Assert.Equal(2, result.PageCount);
        Assert.Equal(
            "Ocria.NET Digital PDF Page 1\nThis page contains a native embedded PDF text layer.\nReference code: OCRIA-DIG-001",
            result.Pages[0].NormalizedText);
        Assert.Equal(
            "Ocria.NET Digital PDF Page 2\nSecond page confirms multi-page range and coordinate handling.",
            result.Pages[1].NormalizedText);
        Assert.All(result.Pages[0].TextItems, item => Assert.False(string.IsNullOrEmpty(item.LineId)));
    }

    [Theory]
    [InlineData(1, 1, 0, "Digital PDF Page 1")]
    [InlineData(2, 2, 1, "Digital PDF Page 2")]
    public async Task PdfPageRangeSlicing_ReturnsExactRequestedPage(
        int startPage,
        int endPage,
        int expectedPageIndex,
        string expectedSubstring)
    {
        var service = new DocumentIngestionService();
        using var parser = new OcriaDocumentParser(
            new OcriaRuntimeOptions { ModelDirectory = Path.GetTempPath() },
            service);

        await using var stream = File.OpenRead(FixturePath("digital_multipage.pdf"));
        var result = await parser.ParseAsync(
            stream,
            new DocumentInputOptions
            {
                StartPage = startPage,
                EndPage = endPage,
                PdfTextMode = PdfTextExtractionMode.NativeTextOnly
            });

        Assert.Single(result.Pages);
        Assert.Equal(expectedPageIndex, result.Pages[0].PageIndex);
        Assert.Equal(expectedPageIndex + 1, result.Pages[0].PageNumber);
        Assert.Contains(expectedSubstring, result.NormalizedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OutOfRangeStartPage_RejectedForBothPdfAndImage()
    {
        var service = new DocumentIngestionService();

        await using (var pdf = File.OpenRead(FixturePath("digital_multipage.pdf")))
        {
            var ex = await Assert.ThrowsAsync<OcriaException>(
                () => service.IngestDocumentAsync(pdf, new DocumentInputOptions { StartPage = 5 }));
            Assert.Equal(OcriaErrorCode.InvalidOptions, ex.ErrorCode);
        }

        await using (var img = File.OpenRead(FixturePath("english_sample.png")))
        {
            var ex = await Assert.ThrowsAsync<OcriaException>(
                () => service.IngestDocumentAsync(img, new DocumentInputOptions { StartPage = 2 }));
            Assert.Equal(OcriaErrorCode.InvalidOptions, ex.ErrorCode);
        }
    }
}
