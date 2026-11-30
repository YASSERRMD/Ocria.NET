using Ocria.NET.Documents;
using Ocria.NET.Export;
using Ocria.NET.Onnx.Detection;
using Ocria.NET.Onnx.Imaging;
using Ocria.NET.Onnx.Layout;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Recognition;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;
using Ocria.NET.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace Ocria.NET.UnitTests.Layout;

[Trait("Category", "RequiresModels")]
public sealed class RealTableLayoutParityTests(ITestOutputHelper output)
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
    public async Task RealTableNet_ExtractsTableStructureBlocksAndMarkdownFromTableFixture()
    {
        var modelDir = ResolveModelDirectory();
        var runtimeOptions = new OcriaRuntimeOptions { ModelDirectory = modelDir };
        var resolved = ModelDirectoryResolver.Resolve(runtimeOptions);
        var factory = new OcriaOnnxSessionFactory(runtimeOptions);

        using var detector = new OcriaDetector(resolved, factory);
        using var router = new OcriaScriptRouter(resolved, factory);
        using var recognizers = new OcriaRecognizerSet(resolved, factory);
        using var tableModel = new OcriaTableLayoutModel(resolved, factory);

        Assert.Equal(68, tableModel.Contract.FeatureDimension);
        Assert.Equal(13, tableModel.Contract.LayoutClassCount);

        var bytes = await File.ReadAllBytesAsync(FixturePath("table_sample.png"));
        var raster = SkiaImageDecoder.Decode(bytes, OcriaResourceLimits.DefaultMaxImagePixels);
        var pixels = new OcriaPixelBuffer(raster.Width, raster.Height, 3, raster.RgbBytes);

        var quads = detector.Detect(pixels);
        var crops = quads.Select(q => LineCropExtractor.CropLine(pixels, q)).ToArray();
        var routing = router.Route(crops);
        var (readings, _) = recognizers.GetRecognizer(OcriaScriptGroup.Latin).Recognize(crops);

        var candidates = new List<RecognizedLineCandidate>();
        for (var i = 0; i < quads.Count; i++)
        {
            var conf = ConfidenceMapper.ComputeLineConfidence(readings[i].EmittedStepConfidences);
            if (ConfidenceMapper.IsLikelyJunk(readings[i].NormalizedText, conf))
            {
                continue;
            }

            candidates.Add(new RecognizedLineCandidate
            {
                RawText = readings[i].RawText,
                NormalizedText = readings[i].NormalizedText,
                Bounds = quads[i].ToBoundingBox(),
                Confidence = conf,
                Script = routing.LineGroups[i]
            });
        }

        var (items, rawText, normText) = ReadingOrderReconstructor.Reconstruct(0, candidates);
        var tnInputs = TableNetPreprocessor.Prepare(items, pixels.Width, pixels.Height, pixels);
        var rawLogits = tableModel.Infer(tnInputs);
        var decoded = TableNetPostprocessor.Decode(rawLogits);
        var tables = TableGridMapper.MapTables(0, items, decoded);
        var blocks = LayoutBlockAssembler.AssembleBlocks(0, items, decoded, tables);

        output.WriteLine($"TableNet inference={rawLogits.InferenceElapsed.TotalMilliseconds:F1}ms, items={items.Count}, tables={tables.Count}, blocks={blocks.Count}");
        Assert.NotEmpty(tables);
        Assert.True(tables[0].RowCount >= 3, $"Expected >= 3 rows, got {tables[0].RowCount}");
        Assert.True(tables[0].ColumnCount >= 3, $"Expected >= 3 cols, got {tables[0].ColumnCount}");
        Assert.NotEmpty(blocks);

        var page = new PageResult
        {
            PageIndex = 0,
            Dimensions = new PageDimensions(pixels.Width, pixels.Height, CoordinateUnit.Pixels),
            CoordinateSpace = new CoordinateSpace(CoordinateUnit.Pixels, CoordinateOrigin.TopLeft, 0),
            ContentSource = PageContentSource.Ocr,
            RawText = rawText,
            NormalizedText = normText,
            TextItems = items,
            Blocks = blocks,
            Tables = tables
        };

        var doc = new DocumentParseResult
        {
            DocumentId = "doc-table-fixture",
            ContentSha256 = new string('c', 64),
            Pages = [page],
            RawText = rawText,
            NormalizedText = normText,
            Diagnostics = []
        };

        var markdown = DocumentExporter.ToMarkdown(doc);
        output.WriteLine("--- Markdown ---\n" + markdown);
        Assert.Contains("|", markdown, StringComparison.Ordinal);
        Assert.Contains("1240", markdown, StringComparison.Ordinal);
        Assert.Contains("1510", markdown, StringComparison.Ordinal);

        var json = OcriaDocumentJsonSerializer.Serialize(doc);
        var parsed = OcriaDocumentJsonSerializer.Deserialize(json);
        Assert.Equal(tables[0].Cells.Count, parsed.Pages[0].Tables![0].Cells.Count);
    }
}
