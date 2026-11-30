using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.ML.OnnxRuntime;
using Ocria.NET;
using Ocria.NET.Documents;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Pipeline;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: Ocria.NET.Benchmarks <model-directory> <fixtures-directory> [iterations=10]");
    return 1;
}

var modelDir = args[0];
var fixturesDir = args[1];
var iterations = args.Length >= 3 && int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0
    ? n
    : 10;

var runtimeOptions = new OcriaRuntimeOptions
{
    ModelDirectory = modelDir,
    VerifyArtifactHashes = true,
    DeterministicCpuExecution = true,
    InterOpNumThreads = 1
};

var ingestor = new DocumentIngestionService(runtimeOptions.ResourceLimits);
using var parser = new OcriaDocumentParser(runtimeOptions, ingestor);

var onnxVersion = typeof(InferenceSession).Assembly.GetName().Version?.ToString() ?? "unknown";
Console.WriteLine($"OS             : {RuntimeInformation.OSDescription}");
Console.WriteLine($"RID            : {RuntimeInformation.RuntimeIdentifier}");
Console.WriteLine($"Architecture   : {RuntimeInformation.ProcessArchitecture}");
Console.WriteLine($"Logical Cores  : {Environment.ProcessorCount}");
Console.WriteLine($".NET Runtime   : {RuntimeInformation.FrameworkDescription}");
Console.WriteLine($"ONNX Runtime   : {onnxVersion}");
Console.WriteLine($"Model Revision : {OcriaNano1PinnedManifest.PinnedRevision}");
Console.WriteLine($"Iterations     : {iterations} warm runs per document");
Console.WriteLine();

// 1. Measure cold startup (SHA-256 verification + ONNX session initialization).
var coldStart = Stopwatch.GetTimestamp();
await parser.WarmUpAsync().ConfigureAwait(false);
var coldStartupMs = Stopwatch.GetElapsedTime(coldStart).TotalMilliseconds;
Console.WriteLine($"Cold Startup (verify + ONNX init): {coldStartupMs:F2} ms");

var cases = new (string Id, string FileName, PdfTextExtractionMode PdfMode)[]
{
    ("english_sample.png", "english_sample.png", PdfTextExtractionMode.Auto),
    ("arabic_sample.png", "arabic_sample.png", PdfTextExtractionMode.Auto),
    ("table_sample.png", "table_sample.png", PdfTextExtractionMode.Auto),
    ("digital_multipage.pdf (Native)", "digital_multipage.pdf", PdfTextExtractionMode.Auto),
    ("digital_multipage.pdf (OcrOnly)", "digital_multipage.pdf", PdfTextExtractionMode.OcrOnly)
};

Console.WriteLine();
Console.WriteLine("| Document | Pages | Cold First Run (ms) | Warm p50 (ms) | Warm p95 (ms) | Warm p99 (ms) | Mean Alloc (MB/doc) | Working Set (MB) |");
Console.WriteLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");

foreach (var (id, fileName, pdfMode) in cases)
{
    var path = Path.Combine(fixturesDir, fileName);
    var fileBytes = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
    var docOptions = new DocumentInputOptions
    {
        FileNameHint = fileName,
        PdfTextMode = pdfMode,
        EnableLayoutAnalysis = true,
        EnableTableExtraction = true
    };

    // First run (warms script-specific recognizer if not yet loaded).
    var firstStart = Stopwatch.GetTimestamp();
    DocumentParseResult firstResult;
    using (var ms = new MemoryStream(fileBytes, writable: false))
    {
        firstResult = await parser.ParseAsync(ms, docOptions).ConfigureAwait(false);
    }

    var firstMs = Stopwatch.GetElapsedTime(firstStart).TotalMilliseconds;

    var timings = new double[iterations];
    long totalAllocBytes = 0;
    long peakWorkingSet = 0;

    for (var i = 0; i < iterations; i++)
    {
        var allocBefore = GC.GetTotalAllocatedBytes(precise: true);
        var start = Stopwatch.GetTimestamp();
        using var ms = new MemoryStream(fileBytes, writable: false);
        _ = await parser.ParseAsync(ms, docOptions).ConfigureAwait(false);
        timings[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        totalAllocBytes += GC.GetTotalAllocatedBytes(precise: true) - allocBefore;

        using var proc = Process.GetCurrentProcess();
        if (proc.WorkingSet64 > peakWorkingSet)
        {
            peakWorkingSet = proc.WorkingSet64;
        }
    }

    Array.Sort(timings);
    var p50 = Percentile(timings, 0.50);
    var p95 = Percentile(timings, 0.95);
    var p99 = Percentile(timings, 0.99);
    var meanAllocMb = (double)totalAllocBytes / iterations / (1024.0 * 1024.0);
    var workingSetMb = peakWorkingSet / (1024.0 * 1024.0);

    Console.WriteLine(
        $"| `{id}` | {firstResult.PageCount} | {firstMs:F2} | {p50:F2} | {p95:F2} | {p99:F2} | {meanAllocMb:F2} | {workingSetMb:F1} |");
}

return 0;

static double Percentile(double[] sorted, double p)
{
    if (sorted.Length == 0)
    {
        return 0.0;
    }

    var idx = (int)Math.Ceiling(p * sorted.Length) - 1;
    idx = Math.Clamp(idx, 0, sorted.Length - 1);
    return sorted[idx];
}
