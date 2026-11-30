using Xunit;

namespace Ocria.NET.ParityTests;

public sealed class ParityHarnessUnitTests
{
    [Fact]
    public void CorpusManifest_AllDeclaredFixturesExistAndMatchSha256()
    {
        var manifest = ParityMetrics.LoadCorpusManifest();
        Assert.Equal("Apache-2.0", manifest.License);
        Assert.Equal(5, manifest.Documents.Count);

        foreach (var doc in manifest.Documents)
        {
            var path = ParityMetrics.FixturePath(doc.FileName);
            Assert.True(File.Exists(path), $"Fixture missing: {doc.FileName}");
            var actualHash = ParityMetrics.ComputeFileSha256(path);
            Assert.Equal(doc.Sha256, actualHash);
        }
    }

    [Fact]
    public void CerAndWer_ReturnZeroForIdenticalAndExpectedRatioForSubstitutions()
    {
        Assert.Equal(0.0, ParityMetrics.ComputeCer("Hello world 123", "Hello   world\n123"));
        Assert.Equal(0.0, ParityMetrics.ComputeWer("Hello world 123", "Hello\tworld 123"));
        Assert.Equal(0.25, ParityMetrics.ComputeCer("abcd", "abxd"), 6);
        Assert.Equal(0.5, ParityMetrics.ComputeWer("one two", "one three"), 6);
    }

    [Fact]
    public void EvaluateTable_ComputesExactF1AndMeanCer()
    {
        var expected = new ExpectedTableSpec
        {
            RowCount = 2,
            ColumnCount = 2,
            Rows = [["A", "B"], ["1", "2"]]
        };

        var actual = new TableResult
        {
            Id = "p0-tbl0",
            PageIndex = 0,
            RowCount = 2,
            ColumnCount = 2,
            SupportsCellSpans = false,
            Cells =
            [
                new TableCell { Id = "c0", RowIndex = 0, ColumnIndex = 0, RawText = "A", NormalizedText = "A", TextItemIds = ["t0"] },
                new TableCell { Id = "c1", RowIndex = 0, ColumnIndex = 1, RawText = "B", NormalizedText = "B", TextItemIds = ["t1"] },
                new TableCell { Id = "c2", RowIndex = 1, ColumnIndex = 0, RawText = "1", NormalizedText = "1", TextItemIds = ["t2"] },
                new TableCell { Id = "c3", RowIndex = 1, ColumnIndex = 1, RawText = "2", NormalizedText = "2", TextItemIds = ["t3"] }
            ]
        };

        var score = ParityMetrics.EvaluateTable(expected, actual);
        Assert.Equal(1.0, score.CellPrecision, 6);
        Assert.Equal(1.0, score.CellRecall, 6);
        Assert.Equal(1.0, score.CellF1, 6);
        Assert.Equal(0.0, score.MeanCellCer, 6);
    }
}
