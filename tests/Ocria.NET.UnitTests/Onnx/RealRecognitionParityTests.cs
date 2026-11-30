using Ocria.NET.Documents;
using Ocria.NET.Onnx.Detection;
using Ocria.NET.Onnx.Imaging;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Recognition;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;
using Xunit;
using Xunit.Abstractions;

namespace Ocria.NET.UnitTests.Onnx;

[Trait("Category", "RequiresModels")]
public sealed class RealRecognitionParityTests(ITestOutputHelper output)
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
    public async Task RealRecognition_ReadsEnglishArabicAndTableFixturesAccurately()
    {
        var modelDir = ResolveModelDirectory();
        var runtimeOptions = new OcriaRuntimeOptions { ModelDirectory = modelDir };
        var resolved = ModelDirectoryResolver.Resolve(runtimeOptions);
        var factory = new OcriaOnnxSessionFactory(runtimeOptions);

        using var detector = new OcriaDetector(resolved, factory);
        using var router = new OcriaScriptRouter(resolved, factory);
        using var recognizers = new OcriaRecognizerSet(resolved, factory);

        // Verify all 4 script recognizers initialize and probe stride cleanly.
        foreach (var group in Enum.GetValues<OcriaScriptGroup>())
        {
            var rec = recognizers.GetRecognizer(group);
            Assert.True(rec.TimestepStride is 4 or 8, $"Unexpected stride {rec.TimestepStride} for {group}");
            output.WriteLine($"Recognizer {group}: charset={rec.Charset.Tokens.Count}, stride={rec.TimestepStride}, visualRtl={rec.Charset.VisualRtl}");
        }

        // 1. English fixture
        var enText = await RunPageOcrAsync(FixturePath("english_sample.png"), detector, router, recognizers);
        output.WriteLine($"--- english_sample.png ---\n{enText}");
        Assert.Contains("Ocria.NET", enText, StringComparison.Ordinal);
        Assert.Contains("quick brown fox", enText, StringComparison.Ordinal);
        Assert.Contains("0123456789", enText, StringComparison.Ordinal);
        Assert.Contains("ONNX", enText, StringComparison.Ordinal);

        // 2. Arabic + bilingual fixture (verifying RTL Arabic & embedded digits preserved!)
        var arText = await RunPageOcrAsync(FixturePath("arabic_sample.png"), detector, router, recognizers);
        output.WriteLine($"--- arabic_sample.png ---\n{arText}");
        Assert.True(RtlBidiReorderer.ContainsRtl(arText), "Expected Arabic RTL characters in output.");
        Assert.Contains("2026", arText, StringComparison.Ordinal);
        Assert.Contains("12345", arText, StringComparison.Ordinal);
        Assert.Contains("Bilingual English and Arabic Line 9876", arText, StringComparison.Ordinal);

        // 3. Table fixture
        var tblText = await RunPageOcrAsync(FixturePath("table_sample.png"), detector, router, recognizers);
        output.WriteLine($"--- table_sample.png ---\n{tblText}");
        Assert.Contains("Quarterly Summary Table", tblText, StringComparison.Ordinal);
        Assert.Contains("Region", tblText, StringComparison.Ordinal);
        Assert.Contains("1240", tblText, StringComparison.Ordinal);
        Assert.Contains("1510", tblText, StringComparison.Ordinal);
    }

    private static async Task<string> RunPageOcrAsync(
        string imagePath,
        OcriaDetector detector,
        OcriaScriptRouter router,
        OcriaRecognizerSet recognizers)
    {
        var raster = SkiaImageDecoder.Decode(await File.ReadAllBytesAsync(imagePath), OcriaResourceLimits.DefaultMaxImagePixels);
        var pixels = new OcriaPixelBuffer(raster.Width, raster.Height, 3, raster.RgbBytes);
        var quads = detector.Detect(pixels);
        var crops = quads.Select(q => LineCropExtractor.CropLine(pixels, q)).ToArray();
        var routing = router.Route(crops);

        var candidates = new List<RecognizedLineCandidate>(quads.Count);
        foreach (var groupBucket in routing.LineGroups
                     .Select((g, idx) => (Group: g, Index: idx))
                     .GroupBy(x => x.Group))
        {
            var indices = groupBucket.Select(x => x.Index).ToArray();
            var groupCrops = indices.Select(i => crops[i]).ToArray();
            var (readings, _) = recognizers.GetRecognizer(groupBucket.Key).Recognize(groupCrops);

            for (var k = 0; k < indices.Length; k++)
            {
                var origIdx = indices[k];
                var reading = readings[k];
                var conf = ConfidenceMapper.ComputeLineConfidence(reading.EmittedStepConfidences);
                if (ConfidenceMapper.IsLikelyJunk(reading.NormalizedText, conf))
                {
                    continue;
                }

                candidates.Add(new RecognizedLineCandidate
                {
                    RawText = reading.RawText,
                    NormalizedText = reading.NormalizedText,
                    Bounds = quads[origIdx].ToBoundingBox(),
                    Confidence = conf,
                    Script = groupBucket.Key
                });
            }
        }

        var (_, _, normalized) = ReadingOrderReconstructor.Reconstruct(0, candidates);
        return normalized;
    }
}
