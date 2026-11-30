using Ocria.NET.Documents;
using Ocria.NET.Onnx.Pipeline;
using Xunit;
using Xunit.Abstractions;

namespace Ocria.NET.ParityTests;

[Trait("Category", "RequiresModels")]
public sealed class OcrAccuracyParityTests(ITestOutputHelper output)
{
    [Fact]
    public async Task CorpusOcr_MeetsDeclaredCerAndWerTolerancesAndReportsUnsupportedLimitations()
    {
        var manifest = ParityMetrics.LoadCorpusManifest();
        var modelDir = ParityMetrics.ResolveModelDirectory();
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = modelDir,
            VerifyArtifactHashes = true
        };

        var ingestor = new DocumentIngestionService(runtimeOptions.ResourceLimits);
        using var parser = new OcriaDocumentParser(runtimeOptions, ingestor);
        await parser.WarmUpAsync();

        foreach (var doc in manifest.Documents)
        {
            var pdfMode = string.Equals(doc.Mode, "OcrOnly", StringComparison.OrdinalIgnoreCase)
                ? PdfTextExtractionMode.OcrOnly
                : PdfTextExtractionMode.Auto;

            DocumentParseResult result;
            await using (var stream = File.OpenRead(ParityMetrics.FixturePath(doc.FileName)))
            {
                result = await parser.ParseAsync(
                    stream,
                    new DocumentInputOptions
                    {
                        FileNameHint = doc.FileName,
                        PdfTextMode = pdfMode,
                        EnableLayoutAnalysis = true,
                        EnableTableExtraction = true
                    });
            }

            var cer = ParityMetrics.ComputeCer(doc.ExpectedText, result.NormalizedText);
            var wer = ParityMetrics.ComputeWer(doc.ExpectedText, result.NormalizedText);

            output.WriteLine(
                $"[{doc.Id}] supported={doc.ExpectedSupported} pages={result.PageCount} CER={cer:F4} WER={wer:F4}");

            Assert.Equal(doc.PageCount, result.PageCount);

            if (doc.ExpectedSupported)
            {
                Assert.True(
                    doc.MaxCer is null || cer <= doc.MaxCer.Value,
                    $"[{doc.Id}] CER {cer:F4} exceeded declared threshold {doc.MaxCer:F4}.");
                Assert.True(
                    doc.MaxWer is null || wer <= doc.MaxWer.Value,
                    $"[{doc.Id}] WER {wer:F4} exceeded declared threshold {doc.MaxWer:F4}.");
            }
        }
    }
}
