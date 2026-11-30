using Ocria.NET.Documents;
using Ocria.NET.Onnx.Pipeline;
using Xunit;
using Xunit.Abstractions;

namespace Ocria.NET.ParityTests;

[Trait("Category", "RequiresModels")]
public sealed class TableStructureParityTests(ITestOutputHelper output)
{
    [Fact]
    public async Task RuledTableFixture_MeetsDeclaredRowColumnCellF1AndCellCerThresholds()
    {
        var manifest = ParityMetrics.LoadCorpusManifest();
        var tableDocs = manifest.Documents.Where(static d => d.ExpectedTable is not null).ToArray();
        Assert.NotEmpty(tableDocs);

        var modelDir = ParityMetrics.ResolveModelDirectory();
        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = modelDir,
            VerifyArtifactHashes = true
        };

        var ingestor = new DocumentIngestionService(runtimeOptions.ResourceLimits);
        using var parser = new OcriaDocumentParser(runtimeOptions, ingestor);

        foreach (var doc in tableDocs)
        {
            DocumentParseResult result;
            await using (var stream = File.OpenRead(ParityMetrics.FixturePath(doc.FileName)))
            {
                result = await parser.ParseAsync(stream, DocumentInputOptions.Default);
            }

            Assert.Single(result.Pages);
            Assert.NotNull(result.Pages[0].Tables);
            Assert.NotEmpty(result.Pages[0].Tables!);

            var table = result.Pages[0].Tables![0];
            var score = ParityMetrics.EvaluateTable(doc.ExpectedTable!, table);

            output.WriteLine(
                $"[{doc.Id}] rows={score.ActualRows}/{score.ExpectedRows} cols={score.ActualColumns}/{score.ExpectedColumns} " +
                $"exactCells={score.ExactCellMatches}/{score.ExpectedCellCount} " +
                $"P={score.CellPrecision:F4} R={score.CellRecall:F4} F1={score.CellF1:F4} meanCellCER={score.MeanCellCer:F4}");

            Assert.Equal(score.ExpectedRows, score.ActualRows);
            Assert.Equal(score.ExpectedColumns, score.ActualColumns);
            Assert.True(score.CellF1 >= 0.95, $"Table cell F1 ({score.CellF1:F4}) below declared 0.95 threshold.");
            Assert.True(score.MeanCellCer <= 0.02, $"Mean cell CER ({score.MeanCellCer:F4}) exceeded 0.02 threshold.");
        }
    }
}
