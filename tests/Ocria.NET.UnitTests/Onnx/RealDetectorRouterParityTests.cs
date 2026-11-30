using Ocria.NET.Documents;
using Ocria.NET.Onnx.Detection;
using Ocria.NET.Onnx.Imaging;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;
using Xunit;
using Xunit.Abstractions;

namespace Ocria.NET.UnitTests.Onnx;

[Trait("Category", "RequiresModels")]
public sealed class RealDetectorRouterParityTests(ITestOutputHelper output)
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

        throw new InvalidOperationException(
            "OCRia-nano-1 model directory not found. Provision verified models or set OCRIA_MODEL_DIR.");
    }

    [Fact]
    public async Task RealDetectorAndRouter_DetectLinesAndClassifyEnglishAndArabicFixtures()
    {
        var modelDir = ResolveModelDirectory();
        var runtimeOptions = new OcriaRuntimeOptions { ModelDirectory = modelDir };
        var resolved = ModelDirectoryResolver.Resolve(runtimeOptions);
        _ = await ArtifactIntegrityVerifier.VerifyAllAsync(resolved);

        var factory = new OcriaOnnxSessionFactory(runtimeOptions);
        using var detector = new OcriaDetector(resolved, factory);
        using var router = new OcriaScriptRouter(resolved, factory);

        // 1. English fixture
        var enRaster = SkiaImageDecoder.Decode(await File.ReadAllBytesAsync(FixturePath("english_sample.png")), OcriaResourceLimits.DefaultMaxImagePixels);
        var enPixels = new OcriaPixelBuffer(enRaster.Width, enRaster.Height, 3, enRaster.RgbBytes);
        var enRaw = detector.InferRaw(enPixels);
        var enQuads = DetectorPostprocessor.Decode(enRaw, detector.Threshold, detector.MinScore, detector.MergeRatio);
        Assert.InRange(enQuads.Count, 3, 8);

        var enCrops = enQuads.Select(q => LineCropExtractor.CropLine(enPixels, q)).ToArray();
        var enRouting = router.Route(enCrops);
        Assert.Equal(OcriaScriptGroup.Latin, enRouting.DominantGroup);
        Assert.False(enRouting.FlipPage180);
        output.WriteLine($"english_sample.png: {enQuads.Count} lines, det={enRaw.InferenceElapsed.TotalMilliseconds:F1}ms, router={enRouting.InferenceElapsed.TotalMilliseconds:F1}ms, dom={enRouting.DominantGroup}");

        // 2. Arabic + bilingual fixture
        var arRaster = SkiaImageDecoder.Decode(await File.ReadAllBytesAsync(FixturePath("arabic_sample.png")), OcriaResourceLimits.DefaultMaxImagePixels);
        var arPixels = new OcriaPixelBuffer(arRaster.Width, arRaster.Height, 3, arRaster.RgbBytes);
        var arRaw = detector.InferRaw(arPixels);
        var arQuads = DetectorPostprocessor.Decode(arRaw, detector.Threshold, detector.MinScore, detector.MergeRatio);
        Assert.InRange(arQuads.Count, 2, 8);

        var arCrops = arQuads.Select(q => LineCropExtractor.CropLine(arPixels, q)).ToArray();
        var arRouting = router.Route(arCrops);
        Assert.Contains(OcriaScriptGroup.Rtl, arRouting.LineGroups);
        Assert.False(arRouting.FlipPage180);
        output.WriteLine($"arabic_sample.png: {arQuads.Count} lines, det={arRaw.InferenceElapsed.TotalMilliseconds:F1}ms, router={arRouting.InferenceElapsed.TotalMilliseconds:F1}ms, dom={arRouting.DominantGroup}, lines=[{string.Join(',', arRouting.LineGroups)}]");
    }

    [Fact]
    public async Task RealDetector_MeasuresColdAndWarmStageTimings()
    {
        var modelDir = ResolveModelDirectory();
        var runtimeOptions = new OcriaRuntimeOptions { ModelDirectory = modelDir };
        var resolved = ModelDirectoryResolver.Resolve(runtimeOptions);
        var factory = new OcriaOnnxSessionFactory(runtimeOptions);
        using var detector = new OcriaDetector(resolved, factory);

        var enRaster = SkiaImageDecoder.Decode(await File.ReadAllBytesAsync(FixturePath("english_sample.png")), OcriaResourceLimits.DefaultMaxImagePixels);
        var enPixels = new OcriaPixelBuffer(enRaster.Width, enRaster.Height, 3, enRaster.RgbBytes);

        var cold = detector.DetectWithTiming(enPixels);
        Assert.InRange(cold.Quads.Count, 3, 8);
        Assert.True(cold.TotalElapsed > TimeSpan.Zero);

        var warmTotals = new List<double>(5);
        for (var i = 0; i < 5; i++)
        {
            var warm = detector.DetectWithTiming(enPixels);
            Assert.Equal(cold.Quads.Count, warm.Quads.Count);
            warmTotals.Add(warm.TotalElapsed.TotalMilliseconds);
        }

        warmTotals.Sort();
        output.WriteLine(
            $"english_sample.png cold: prep={cold.PreprocessElapsed.TotalMilliseconds:F2}ms, infer={cold.InferenceElapsed.TotalMilliseconds:F2}ms, post={cold.PostprocessElapsed.TotalMilliseconds:F2}ms, total={cold.TotalElapsed.TotalMilliseconds:F2}ms");
        output.WriteLine(
            $"english_sample.png warm (n=5): p50={warmTotals[2]:F2}ms, min={warmTotals[0]:F2}ms, max={warmTotals[^1]:F2}ms");
    }
}
