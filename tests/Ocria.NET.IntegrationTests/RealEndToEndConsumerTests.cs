using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Ocria.NET.Documents;
using Ocria.NET.Export;
using Ocria.NET.Models;
using Ocria.NET.Onnx;
using Ocria.NET.Onnx.Runtime;
using Ocria.NET.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Ocria.NET.IntegrationTests;

[Trait("Category", "RequiresModels")]
public sealed class RealEndToEndConsumerTests(ITestOutputHelper output)
{
    private static string FixturePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    private static string ResolveModelDirectory()
    {
        var env = Environment.GetEnvironmentVariable("OCRIA_MODEL_DIR");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env))
        {
            return env;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, ".ocria-cache", "ocria-nano-1");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("OCRia-nano-1 model directory not found.");
    }

    private sealed class CapturingObserver : IOcriaDiagnosticsObserver
    {
        public ConcurrentQueue<OcriaStageTelemetry> Stages { get; } = new();
        public ConcurrentQueue<ParseDiagnostic> Diagnostics { get; } = new();

        public void OnStageCompleted(OcriaStageTelemetry telemetry) => Stages.Enqueue(telemetry);
        public void OnDiagnostic(ParseDiagnostic diagnostic) => Diagnostics.Enqueue(diagnostic);
    }

    [Fact]
    public async Task FullPipeline_ViaDI_ParsesEnglishArabicTableAndOcrPdfLocallyWithSessionReuse()
    {
        var observer = new CapturingObserver();
        var modelDir = ResolveModelDirectory();

        var services = new ServiceCollection();
        services.AddSingleton<IOcriaDiagnosticsObserver>(observer);
        services
            .AddOcriaDocuments()
            .AddOcriaParser(new OcriaRuntimeOptions
            {
                ModelDirectory = modelDir,
                VerifyArtifactHashes = true
            });

        await using var provider = services.BuildServiceProvider();
        var parser = provider.GetRequiredService<IOcriaParser>();
        var sessionManager = provider.GetRequiredService<OcriaSessionManager>();

        // 1. English PNG
        DocumentParseResult englishResult;
        await using (var s = File.OpenRead(FixturePath("english_sample.png")))
        {
            englishResult = await parser.ParseAsync(s, DocumentInputOptions.Default);
        }

        Assert.True(sessionManager.IsInitialized);
        Assert.NotNull(englishResult.Provenance);
        Assert.Equal(OcriaNano1PinnedManifest.PinnedRevision, englishResult.Provenance!.ModelRevision);
        Assert.NotNull(englishResult.Provenance.ArtifactSha256Digests);
        Assert.Contains("quick brown fox", englishResult.NormalizedText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("0123456789", englishResult.NormalizedText, StringComparison.Ordinal);

        // 2. Arabic + bilingual PNG (session reuse - no second model_initialization)
        DocumentParseResult arabicResult;
        await using (var s = File.OpenRead(FixturePath("arabic_sample.png")))
        {
            arabicResult = await parser.ParseAsync(s, DocumentInputOptions.Default);
        }

        Assert.Contains("تقرير", arabicResult.NormalizedText, StringComparison.Ordinal);
        Assert.Contains("2026", arabicResult.NormalizedText, StringComparison.Ordinal);
        Assert.Contains("9876", arabicResult.NormalizedText, StringComparison.Ordinal);

        // 3. Table PNG -> structured TableResult + GFM Markdown + JSON roundtrip
        DocumentParseResult tableResult;
        await using (var s = File.OpenRead(FixturePath("table_sample.png")))
        {
            tableResult = await parser.ParseAsync(s, DocumentInputOptions.Default);
        }

        Assert.Single(tableResult.Pages);
        Assert.NotNull(tableResult.Pages[0].Tables);
        Assert.NotEmpty(tableResult.Pages[0].Tables!);
        var md = DocumentExporter.ToMarkdown(tableResult);
        Assert.Contains("| Region | Quarter | Units | Status |", md, StringComparison.Ordinal);
        var roundTrip = OcriaDocumentJsonSerializer.Deserialize(OcriaDocumentJsonSerializer.Serialize(tableResult));
        Assert.Equal(tableResult.DocumentId, roundTrip.DocumentId);

        // 4. Multi-page PDF forced through PDFium rasterization + full OCRia pipeline
        DocumentParseResult ocrPdfResult;
        await using (var s = File.OpenRead(FixturePath("digital_multipage.pdf")))
        {
            ocrPdfResult = await parser.ParseAsync(
                s,
                new DocumentInputOptions { PdfTextMode = PdfTextExtractionMode.OcrOnly });
        }

        Assert.Equal(2, ocrPdfResult.PageCount);
        Assert.All(ocrPdfResult.Pages, p => Assert.Equal(PageContentSource.Ocr, p.ContentSource));
        Assert.Contains("Digital PDF Page 1", ocrPdfResult.NormalizedText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Digital PDF Page 2", ocrPdfResult.NormalizedText, StringComparison.OrdinalIgnoreCase);

        // Verify session initialization happened strictly once across all 4 documents!
        var initCount = observer.Stages.Count(static s => s.StageName == "model_initialization");
        Assert.Equal(1, initCount);

        // Verify no document text leaked into diagnostics
        foreach (var d in observer.Diagnostics)
        {
            Assert.DoesNotContain("quick brown fox", d.Message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("تقرير", d.Message, StringComparison.Ordinal);
        }

        output.WriteLine($"Parsed 4 documents (5 total pages) with 1 model_initialization. OCR PDF text: {ocrPdfResult.NormalizedText.Replace('\n', ' ')}");
    }
}
