using Ocria.NET.Documents;
using Ocria.NET.Onnx.Pipeline;
using Xunit;
using Xunit.Abstractions;

namespace Ocria.NET.ParityTests;

[Trait("Category", "RequiresModels")]
public sealed class OrientationAndMultilingualTests(ITestOutputHelper output)
{
    private const string EnglishExpected =
        "Ocria.NET Synthetic Reference Document\n" +
        "The quick brown fox jumps over the lazy dog 0123456789.\n" +
        "Local ONNX inference verifies deterministic text extraction.\n" +
        "Page 1 of 1 - Reference Fixture 2026.";

    private const string BmpExpected =
        "Ocria.NET BMP Format Test\n" +
        "Reference Code 2026-BMP";

    private const string CyrillicExpected =
        "Тестовый документ системы распознавания 2026\n" +
        "Локальная проверка кириллицы без интернета 12345\n" +
        "Многоязычный вывод текста и чисел 9876";

    [Fact]
    public async Task UpsideDown180DegreePage_AutomaticallyRecoversAndMeetsCerThreshold()
    {
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = ParityMetrics.ResolveModelDirectory(),
            VerifyArtifactHashes = true
        };

        var ingestor = new DocumentIngestionService(runtimeOptions.ResourceLimits);
        using var parser = new OcriaDocumentParser(runtimeOptions, ingestor);

        DocumentParseResult result;
        await using (var stream = File.OpenRead(ParityMetrics.FixturePath("english_rotated_180.png")))
        {
            result = await parser.ParseAsync(stream, DocumentInputOptions.Default);
        }

        var cer = ParityMetrics.ComputeCer(EnglishExpected, result.NormalizedText);
        var wer = ParityMetrics.ComputeWer(EnglishExpected, result.NormalizedText);
        output.WriteLine($"[english_rotated_180.png] rotation={result.Pages[0].CoordinateSpace.RotationDegrees} CER={cer:F4} WER={wer:F4}");

        Assert.Equal(180, result.Pages[0].CoordinateSpace.RotationDegrees);
        Assert.Contains(result.Diagnostics, d =>
            d.Severity == DiagnosticSeverity.Information &&
            d.Message.Contains("180-degree", StringComparison.OrdinalIgnoreCase));
        Assert.True(cer <= 0.02, $"180-degree recovery CER {cer:F4} exceeded 0.02.");
        Assert.True(wer <= 0.05, $"180-degree recovery WER {wer:F4} exceeded 0.05.");
    }

    [Fact]
    public async Task CyrillicFixture_RoutesToWorldRecognizerAndPreservesDigits()
    {
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = ParityMetrics.ResolveModelDirectory(),
            VerifyArtifactHashes = true
        };

        var ingestor = new DocumentIngestionService(runtimeOptions.ResourceLimits);
        using var parser = new OcriaDocumentParser(runtimeOptions, ingestor);

        DocumentParseResult result;
        await using (var stream = File.OpenRead(ParityMetrics.FixturePath("cyrillic_sample.png")))
        {
            result = await parser.ParseAsync(stream, DocumentInputOptions.Default);
        }

        var cer = ParityMetrics.ComputeCer(CyrillicExpected, result.NormalizedText);
        output.WriteLine($"[cyrillic_sample.png] items={result.Pages[0].TextItems.Count} CER={cer:F4} text={result.NormalizedText.Replace('\n', ' ')}");

        Assert.True(
            result.NormalizedText.Any(static ch => ch is >= '\u0400' and <= '\u04FF'),
            "Expected Cyrillic characters in recognized output.");
        Assert.Contains("2026", result.NormalizedText, StringComparison.Ordinal);
        Assert.Contains("12345", result.NormalizedText, StringComparison.Ordinal);
        Assert.Contains("9876", result.NormalizedText, StringComparison.Ordinal);
        Assert.True(cer <= 0.05, $"Cyrillic CER {cer:F4} exceeded 0.05.");
    }

    [Theory]
    [InlineData("english_sample.jpg", EnglishExpected)]
    [InlineData("english_sample.webp", EnglishExpected)]
    [InlineData("english_sample.bmp", BmpExpected)]
    public async Task MultiFormatImages_MeetDeclaredOcrAccuracyThresholds(string fileName, string expectedText)
    {
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = ParityMetrics.ResolveModelDirectory(),
            VerifyArtifactHashes = true
        };

        var ingestor = new DocumentIngestionService(runtimeOptions.ResourceLimits);
        using var parser = new OcriaDocumentParser(runtimeOptions, ingestor);

        DocumentParseResult result;
        await using (var stream = File.OpenRead(ParityMetrics.FixturePath(fileName)))
        {
            result = await parser.ParseAsync(stream, DocumentInputOptions.Default);
        }

        var cer = ParityMetrics.ComputeCer(expectedText, result.NormalizedText);
        var wer = ParityMetrics.ComputeWer(expectedText, result.NormalizedText);
        output.WriteLine($"[{fileName}] CER={cer:F4} WER={wer:F4}");

        Assert.True(cer <= 0.02, $"[{fileName}] CER {cer:F4} exceeded 0.02.");
        Assert.True(wer <= 0.05, $"[{fileName}] WER {wer:F4} exceeded 0.05.");
    }

    [Fact]
    public async Task BlankPage_ProducesZeroTextItemsWithoutFailure()
    {
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = ParityMetrics.ResolveModelDirectory(),
            VerifyArtifactHashes = true
        };

        var ingestor = new DocumentIngestionService(runtimeOptions.ResourceLimits);
        using var parser = new OcriaDocumentParser(runtimeOptions, ingestor);

        DocumentParseResult result;
        await using (var stream = File.OpenRead(ParityMetrics.FixturePath("blank_page.png")))
        {
            result = await parser.ParseAsync(stream, DocumentInputOptions.Default);
        }

        Assert.Single(result.Pages);
        Assert.Empty(result.Pages[0].TextItems);
        Assert.Equal(string.Empty, result.NormalizedText);
        Assert.NotNull(result.Provenance);
    }
}
