using Ocria.NET.Documents;
using Xunit;

namespace Ocria.NET.UnitTests.Documents;

public sealed class DocumentIngestionTests
{
    private static string FixturePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    [Fact]
    public async Task IngestAsync_DecodesPngFixtureToRgb24()
    {
        var service = new DocumentIngestionService();
        await using var stream = File.OpenRead(FixturePath("english_sample.png"));

        var result = await service.IngestAsync(stream, DocumentInputOptions.Default);

        Assert.Equal(DocumentInputFormat.Png, result.Format);
        Assert.Equal(1, result.SourcePageCount);
        Assert.Single(result.Pages);
        Assert.Equal(64, result.ContentSha256.Length);

        var page = result.Pages[0];
        Assert.Equal(PageExtractionStrategy.RequireOcr, page.Strategy);
        Assert.NotNull(page.RasterImage);
        Assert.Equal(900, page.RasterImage!.Width);
        Assert.Equal(420, page.RasterImage.Height);
        Assert.Contains(page.RasterImage.RgbBytes, static b => b < 128);
    }

    [Fact]
    public async Task IngestAsync_ExtractsNativeTextFromDigitalMultipagePdf()
    {
        var service = new DocumentIngestionService();
        await using var stream = File.OpenRead(FixturePath("digital_multipage.pdf"));

        var result = await service.IngestAsync(stream, DocumentInputOptions.Default);

        Assert.Equal(DocumentInputFormat.Pdf, result.Format);
        Assert.Equal(2, result.SourcePageCount);
        Assert.Equal(2, result.Pages.Count);
        Assert.All(result.Pages, static p =>
        {
            Assert.Equal(PageExtractionStrategy.UseNativeText, p.Strategy);
            Assert.Null(p.RasterImage);
            Assert.NotNull(p.NativePdfPage);
            Assert.All(p.NativePdfPage!.TextItems, static item => Assert.Null(item.Confidence));
        });

        Assert.Contains("OCRIA-DIG-001", result.Pages[0].NativePdfPage!.NormalizedText, StringComparison.Ordinal);
        Assert.Contains("Page 2", result.Pages[1].NativePdfPage!.NormalizedText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IngestAsync_RendersPdfPageWithPdfiumWhenOcrOnlyAndPageSliced()
    {
        var service = new DocumentIngestionService();
        await using var stream = File.OpenRead(FixturePath("digital_multipage.pdf"));

        var options = new DocumentInputOptions
        {
            PdfTextMode = PdfTextExtractionMode.OcrOnly,
            StartPage = 2,
            EndPage = 2
        };

        var result = await service.IngestAsync(stream, options);

        Assert.Equal(2, result.SourcePageCount);
        Assert.Single(result.Pages);
        var page = result.Pages[0];
        Assert.Equal(1, page.PageIndex);
        Assert.Equal(PageExtractionStrategy.RequireOcr, page.Strategy);
        Assert.NotNull(page.RasterImage);
        Assert.True(page.RasterImage!.Width > 500);
        Assert.True(page.RasterImage.Height > 500);
        Assert.Contains(page.RasterImage.RgbBytes, static b => b < 128);
    }

    [Fact]
    public async Task IngestAsync_EnforcesBytePixelPageLimitsAndFailsClosedOnCorruptInputs()
    {
        var service = new DocumentIngestionService();

        // Exceed MaxInputBytes
        await using (var s = File.OpenRead(FixturePath("english_sample.png")))
        {
            var opts = new DocumentInputOptions
            {
                ResourceLimitsOverride = new OcriaResourceLimits { MaxInputBytes = 100 }
            };
            var ex = await Assert.ThrowsAsync<OcriaException>(() => service.IngestAsync(s, opts));
            Assert.Equal(OcriaErrorCode.InputLimitExceeded, ex.ErrorCode);
        }

        // Exceed MaxImagePixels before allocation
        await using (var s = File.OpenRead(FixturePath("english_sample.png")))
        {
            var opts = new DocumentInputOptions
            {
                ResourceLimitsOverride = new OcriaResourceLimits { MaxImagePixels = 1000 }
            };
            var ex = await Assert.ThrowsAsync<OcriaException>(() => service.IngestAsync(s, opts));
            Assert.Equal(OcriaErrorCode.InputLimitExceeded, ex.ErrorCode);
        }

        // Exceed MaxPageCount
        await using (var s = File.OpenRead(FixturePath("digital_multipage.pdf")))
        {
            var opts = new DocumentInputOptions
            {
                ResourceLimitsOverride = new OcriaResourceLimits { MaxPageCount = 1 }
            };
            var ex = await Assert.ThrowsAsync<OcriaException>(() => service.IngestAsync(s, opts));
            Assert.Equal(OcriaErrorCode.InputLimitExceeded, ex.ErrorCode);
        }

        // Corrupt PNG payload (valid magic bytes, truncated body)
        var corruptPng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01 };
        using (var s = new MemoryStream(corruptPng))
        {
            var ex = await Assert.ThrowsAsync<OcriaException>(() => service.IngestAsync(s, DocumentInputOptions.Default));
            Assert.Equal(OcriaErrorCode.CorruptDocument, ex.ErrorCode);
        }

        // Corrupt PDF payload
        using (var s = new MemoryStream("%PDF-1.7\ncorrupt"u8.ToArray()))
        {
            var ex = await Assert.ThrowsAsync<OcriaException>(() => service.IngestAsync(s, DocumentInputOptions.Default));
            Assert.Equal(OcriaErrorCode.CorruptDocument, ex.ErrorCode);
        }

        // Unknown header
        using (var s = new MemoryStream("NOT-A-VALID-DOCUMENT"u8.ToArray()))
        {
            await Assert.ThrowsAsync<OcriaUnsupportedFormatException>(() => service.IngestAsync(s, DocumentInputOptions.Default));
        }

        // Mismatched declared format
        await using (var s = File.OpenRead(FixturePath("english_sample.png")))
        {
            var opts = new DocumentInputOptions { Format = DocumentInputFormat.Pdf };
            await Assert.ThrowsAsync<OcriaUnsupportedFormatException>(() => service.IngestAsync(s, opts));
        }

        // Cancelled token
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await using (var s = File.OpenRead(FixturePath("english_sample.png")))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => service.IngestAsync(s, DocumentInputOptions.Default, cts.Token));
        }
    }
}
