using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Ocria.NET.Documents;
using Ocria.NET.Export;
using Ocria.NET.Onnx;
using Ocria.NET.Onnx.Pipeline;
using Ocria.NET.Onnx.Runtime;
using Ocria.NET.Serialization;
using Xunit;

namespace Ocria.NET.IntegrationTests;

public sealed class SdkRuntimeIntegrationTests
{
    private static string FixturePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    private sealed class RecordingObserver : IOcriaDiagnosticsObserver
    {
        public ConcurrentQueue<OcriaStageTelemetry> Stages { get; } = new();
        public ConcurrentQueue<ParseDiagnostic> Diagnostics { get; } = new();

        public void OnStageCompleted(OcriaStageTelemetry telemetry) => Stages.Enqueue(telemetry);
        public void OnDiagnostic(ParseDiagnostic diagnostic) => Diagnostics.Enqueue(diagnostic);
    }

    private sealed class ControlledSlowIngestor : IOcriaDocumentIngestor
    {
        private readonly TimeSpan _delay;
        private int _currentActive;
        private int _peakActive;

        public ControlledSlowIngestor(TimeSpan delay)
        {
            _delay = delay;
        }

        public int PeakActive => Volatile.Read(ref _peakActive);

        public async Task<OcriaIngestedDocument> IngestDocumentAsync(
            Stream input,
            DocumentInputOptions options,
            CancellationToken cancellationToken = default)
        {
            var active = Interlocked.Increment(ref _currentActive);
            UpdatePeak(active);
            try
            {
                await Task.Delay(_delay, cancellationToken).ConfigureAwait(false);
                return new OcriaIngestedDocument
                {
                    Format = DocumentInputFormat.Pdf,
                    ContentSha256 = new string('a', 64),
                    SourcePageCount = 1,
                    Pages =
                    [
                        new OcriaIngestedPage
                        {
                            PageIndex = 0,
                            Dimensions = new PageDimensions(612, 792, CoordinateUnit.Points),
                            CoordinateSpace = new CoordinateSpace(CoordinateUnit.Points, CoordinateOrigin.TopLeft, 0),
                            RequiresOcr = false,
                            NativeTextItems =
                            [
                                new TextItem
                                {
                                    Id = "p0-t0",
                                    PageIndex = 0,
                                    RawText = "Confidential sample line",
                                    NormalizedText = "Confidential sample line",
                                    Bounds = new BoundingBox(10, 10, 120, 14),
                                    ReadingOrderIndex = 0
                                }
                            ],
                            NativeRawText = "Confidential sample line",
                            NativeNormalizedText = "Confidential sample line"
                        }
                    ]
                };
            }
            finally
            {
                Interlocked.Decrement(ref _currentActive);
            }
        }

        private void UpdatePeak(int candidate)
        {
            int current;
            while (candidate > (current = Volatile.Read(ref _peakActive)))
            {
                if (Interlocked.CompareExchange(ref _peakActive, candidate, current) == current)
                {
                    break;
                }
            }
        }
    }

    [Fact]
    public async Task DependencyInjection_ParsesDigitalPdfEndToEndWithoutDownloadingOrLoadingModels()
    {
        var observer = new RecordingObserver();
        var missingModelDir = Path.Combine(Path.GetTempPath(), $"ocria-unused-{Guid.NewGuid():N}");

        var services = new ServiceCollection();
        services.AddSingleton<IOcriaDiagnosticsObserver>(observer);
        services
            .AddOcriaDocuments()
            .AddOcriaParser(new OcriaRuntimeOptions
            {
                ModelDirectory = missingModelDir,
                VerifyArtifactHashes = true
            });

        await using var provider = services.BuildServiceProvider();
        var parser = provider.GetRequiredService<IOcriaParser>();
        var sessionManager = provider.GetRequiredService<OcriaSessionManager>();

        await using var stream = File.OpenRead(FixturePath("digital_multipage.pdf"));
        var result = await parser.ParseAsync(stream, DocumentInputOptions.Default);

        Assert.False(sessionManager.IsInitialized);
        Assert.Equal(2, result.PageCount);
        Assert.All(result.Pages, p => Assert.Equal(PageContentSource.NativeText, p.ContentSource));
        Assert.Null(result.Provenance);
        Assert.Contains("Digital PDF Page 1", result.NormalizedText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Digital PDF Page 2", result.NormalizedText, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(missingModelDir));

        var json = OcriaDocumentJsonSerializer.Serialize(result);
        var roundTrip = OcriaDocumentJsonSerializer.Deserialize(json);
        Assert.Equal(result.DocumentId, roundTrip.DocumentId);
        Assert.Contains("Digital PDF Page 1", DocumentExporter.ToMarkdown(result), StringComparison.OrdinalIgnoreCase);

        var stageNames = observer.Stages.Select(static s => s.StageName).ToArray();
        Assert.Contains("ingestion", stageNames);
        Assert.Contains("page_native", stageNames);
        Assert.Contains("document_complete", stageNames);
    }

    [Fact]
    public async Task BoundedConcurrency_EnforcesMaxConcurrentDocuments()
    {
        var slowIngestor = new ControlledSlowIngestor(TimeSpan.FromMilliseconds(60));
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = Path.Combine(Path.GetTempPath(), $"ocria-conc-{Guid.NewGuid():N}"),
            ResourceLimits = OcriaResourceLimits.Default with { MaxConcurrentDocuments = 2 }
        };

        using var parser = new OcriaDocumentParser(runtimeOptions, slowIngestor);
        var tasks = Enumerable.Range(0, 6).Select(async _ =>
        {
            using var ms = new MemoryStream([1, 2, 3]);
            return await parser.ParseAsync(ms, DocumentInputOptions.Default);
        }).ToArray();

        var results = await Task.WhenAll(tasks);
        Assert.Equal(6, results.Length);
        Assert.InRange(slowIngestor.PeakActive, 1, 2);
        Assert.Equal(0, parser.ActiveDocumentCount);
    }

    [Fact]
    public async Task Cancellation_PropagatesAndRecordsCancelledTelemetry()
    {
        var observer = new RecordingObserver();
        var slowIngestor = new ControlledSlowIngestor(TimeSpan.FromSeconds(5));
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = Path.Combine(Path.GetTempPath(), $"ocria-cancel-{Guid.NewGuid():N}")
        };

        using var parser = new OcriaDocumentParser(runtimeOptions, slowIngestor, observer);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(40));
        using var ms = new MemoryStream([1, 2, 3]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => parser.ParseAsync(ms, DocumentInputOptions.Default, cts.Token));

        Assert.Contains(observer.Stages, s => !s.Succeeded && s.ErrorCode == OcriaErrorCode.OperationCancelled);
    }

    [Fact]
    public async Task Timeout_ThrowsInputLimitExceededWithoutLeakingDocumentText()
    {
        var observer = new RecordingObserver();
        var slowIngestor = new ControlledSlowIngestor(TimeSpan.FromSeconds(2));
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = Path.Combine(Path.GetTempPath(), $"ocria-timeout-{Guid.NewGuid():N}"),
            ResourceLimits = OcriaResourceLimits.Default with { PerDocumentTimeout = TimeSpan.FromMilliseconds(50) }
        };

        using var parser = new OcriaDocumentParser(runtimeOptions, slowIngestor, observer);
        using var ms = new MemoryStream([1, 2, 3]);

        var ex = await Assert.ThrowsAsync<OcriaException>(
            () => parser.ParseAsync(ms, DocumentInputOptions.Default));

        Assert.Equal(OcriaErrorCode.InputLimitExceeded, ex.ErrorCode);
        Assert.DoesNotContain("Confidential", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(observer.Stages, s => !s.Succeeded && s.ErrorCode == OcriaErrorCode.InputLimitExceeded);
    }

    [Fact]
    public async Task MissingModelDirectory_FailsClosedOnOcrDocumentWithoutSilentDownload()
    {
        var missingDir = Path.Combine(Path.GetTempPath(), $"ocria-missing-{Guid.NewGuid():N}");
        var runtimeOptions = new OcriaRuntimeOptions { ModelDirectory = missingDir };
        var ingestor = new DocumentIngestionService(runtimeOptions.ResourceLimits);

        using var parser = new OcriaDocumentParser(runtimeOptions, ingestor);
        await using var stream = File.OpenRead(FixturePath("english_sample.png"));

        var ex = await Assert.ThrowsAsync<OcriaMissingArtifactException>(
            () => parser.ParseAsync(stream, DocumentInputOptions.Default));

        Assert.Equal(OcriaErrorCode.ModelArtifactMissing, ex.ErrorCode);
        Assert.False(Directory.Exists(missingDir));
    }
}
