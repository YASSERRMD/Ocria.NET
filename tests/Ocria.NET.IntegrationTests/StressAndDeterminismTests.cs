using Ocria.NET.Documents;
using Ocria.NET.Onnx.Pipeline;
using Ocria.NET.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Ocria.NET.IntegrationTests;

public sealed class StressAndDeterminismTests(ITestOutputHelper output)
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

    [Fact]
    public async Task ParallelNativePdfParsing_ProducesBitForBitIdenticalJsonAcross20Calls()
    {
        var pdfBytes = await File.ReadAllBytesAsync(FixturePath("digital_multipage.pdf"));
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = Path.GetTempPath(),
            ResourceLimits = OcriaResourceLimits.Default with { MaxConcurrentDocuments = 3 }
        };

        using var parser = new OcriaDocumentParser(runtimeOptions, new DocumentIngestionService(runtimeOptions.ResourceLimits));

        var tasks = Enumerable.Range(0, 20).Select(async _ =>
        {
            using var ms = new MemoryStream(pdfBytes, writable: false);
            var result = await parser.ParseAsync(ms, DocumentInputOptions.Default);
            return OcriaDocumentJsonSerializer.Serialize(result, indented: false);
        }).ToArray();

        var payloads = await Task.WhenAll(tasks);
        var baseline = payloads[0];

        Assert.All(payloads, p => Assert.Equal(baseline, p));
        Assert.Equal(0, parser.ActiveDocumentCount);
    }

    [Fact]
    [Trait("Category", "RequiresModels")]
    public async Task ParallelRealOcrContention_Produces100PercentDeterministicResultsAcrossMixedDocuments()
    {
        var modelDir = ResolveModelDirectory();
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = modelDir,
            VerifyArtifactHashes = true,
            DeterministicCpuExecution = true,
            ResourceLimits = OcriaResourceLimits.Default with { MaxConcurrentDocuments = 2 }
        };

        using var parser = new OcriaDocumentParser(runtimeOptions, new DocumentIngestionService(runtimeOptions.ResourceLimits));
        await parser.WarmUpAsync();

        var fixtures = new[]
        {
            ("en", await File.ReadAllBytesAsync(FixturePath("english_sample.png"))),
            ("ar", await File.ReadAllBytesAsync(FixturePath("arabic_sample.png"))),
            ("tbl", await File.ReadAllBytesAsync(FixturePath("table_sample.png")))
        };

        var tasks = new List<Task<(string Key, string Json)>>();
        for (var repeat = 0; repeat < 4; repeat++)
        {
            foreach (var (key, bytes) in fixtures)
            {
                tasks.Add(Task.Run(async () =>
                {
                    using var ms = new MemoryStream(bytes, writable: false);
                    var result = await parser.ParseAsync(ms, DocumentInputOptions.Default);
                    return (key, OcriaDocumentJsonSerializer.Serialize(result, indented: false));
                }));
            }
        }

        var completed = await Task.WhenAll(tasks);
        foreach (var group in completed.GroupBy(static x => x.Key))
        {
            var items = group.Select(static x => x.Json).ToArray();
            Assert.Equal(4, items.Length);
            Assert.All(items, json => Assert.Equal(items[0], json));
        }

        Assert.Equal(0, parser.ActiveDocumentCount);
        output.WriteLine("Verified 12 concurrent real OCRia parses (3 fixtures x 4 repeats) with 100% bit-for-bit JSON determinism.");
    }

    [Fact]
    [Trait("Category", "RequiresModels")]
    public async Task SequentialSoakRun_20Documents_MaintainsBoundedManagedMemoryAndDeterminism()
    {
        var modelDir = ResolveModelDirectory();
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = modelDir,
            VerifyArtifactHashes = true,
            DeterministicCpuExecution = true
        };

        using var parser = new OcriaDocumentParser(runtimeOptions, new DocumentIngestionService(runtimeOptions.ResourceLimits));
        await parser.WarmUpAsync();

        var tableBytes = await File.ReadAllBytesAsync(FixturePath("table_sample.png"));

        // Warmup run before baseline GC snapshot
        string baselineJson;
        using (var ms = new MemoryStream(tableBytes, writable: false))
        {
            baselineJson = OcriaDocumentJsonSerializer.Serialize(
                await parser.ParseAsync(ms, DocumentInputOptions.Default),
                indented: false);
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var heapBefore = GC.GetTotalMemory(forceFullCollection: true);

        for (var i = 0; i < 20; i++)
        {
            using var ms = new MemoryStream(tableBytes, writable: false);
            var res = await parser.ParseAsync(ms, DocumentInputOptions.Default);
            Assert.Equal(baselineJson, OcriaDocumentJsonSerializer.Serialize(res, indented: false));
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var heapAfter = GC.GetTotalMemory(forceFullCollection: true);
        var growthMb = (heapAfter - heapBefore) / (1024.0 * 1024.0);

        output.WriteLine($"20-doc soak complete: heapBefore={heapBefore / (1024.0 * 1024.0):F2} MB, heapAfter={heapAfter / (1024.0 * 1024.0):F2} MB, netDelta={growthMb:F2} MB");
        Assert.True(growthMb < 32.0, $"Unexpected managed heap growth ({growthMb:F2} MB) across 20 identical documents.");
    }
}
