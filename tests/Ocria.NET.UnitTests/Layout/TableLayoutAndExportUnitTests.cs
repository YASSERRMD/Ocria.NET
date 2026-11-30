using Ocria.NET.Export;
using Ocria.NET.Onnx.Layout;
using Ocria.NET.Serialization;
using Xunit;

namespace Ocria.NET.UnitTests.Layout;

public sealed class TableLayoutAndExportUnitTests
{
    [Fact]
    public void TableNetContract_ParsesEmbeddedHeaderAndMapsAll13BlockClasses()
    {
        const string header = """{"cfg":{"d":256,"layers":6,"heads":4,"pair_d":48,"stack_feats":true,"rule_feats":true,"layout":true,"n_cls":13,"img":{"c":64,"xattn":2}},"feat_dim":68}""";
        var contract = TableNetModelContract.ParseMetadataJson(header);

        Assert.Equal(68, contract.FeatureDimension);
        Assert.True(contract.HasLayoutHead);
        Assert.Equal(13, contract.LayoutClassCount);
        Assert.True(contract.UsesRuleFeatures);
        Assert.True(contract.UsesImageBranch);
        Assert.Equal(LayoutBlockKind.Table, TableNetModelContract.MapBlockClass(6));
        Assert.Equal(LayoutBlockKind.Heading, TableNetModelContract.MapBlockClass(1));
        Assert.Equal(LayoutBlockKind.List, TableNetModelContract.MapBlockClass(5));
    }

    [Fact]
    public void TableGridMapperLayoutAndExporters_ProduceValidGridBlocksJsonAndMarkdown()
    {
        var items = new[]
        {
            MakeItem(0, "Summary", 20, 10, 150, 24),
            MakeItem(1, "Region", 20, 60, 100, 20),
            MakeItem(2, "Units", 150, 60, 100, 20),
            MakeItem(3, "North", 20, 95, 100, 20),
            MakeItem(4, "1240", 150, 95, 100, 20)
        };

        // Synthetic TableNet logits: unit 0 = Heading (not in table); units 1..4 = 2x2 table with row 0 as header.
        const int n = 5;
        var nodeLogits = new float[]
        {
            -5f, -5f, // 0: Heading
            5f, 5f,   // 1: Region (header)
            5f, 5f,   // 2: Units (header)
            5f, -5f,  // 3: North
            5f, -5f   // 4: 1240
        };

        var pairLogits = new float[5 * n * n];
        Array.Fill(pairLogits, -5f);

        void Link(int head, int a, int b)
        {
            pairLogits[(((head * n) + a) * n) + b] = 5f;
            pairLogits[(((head * n) + b) * n) + a] = 5f;
        }

        // same_table for 1..4
        for (var a = 1; a <= 4; a++)
        {
            for (var b = a + 1; b <= 4; b++)
            {
                Link(TableNetPostprocessor.HeadSameTable, a, b);
            }
        }

        // same_row: (1,2) and (3,4)
        Link(TableNetPostprocessor.HeadSameRow, 1, 2);
        Link(TableNetPostprocessor.HeadSameRow, 3, 4);

        // same_col: (1,3) and (2,4)
        Link(TableNetPostprocessor.HeadSameCol, 1, 3);
        Link(TableNetPostprocessor.HeadSameCol, 2, 4);

        var clsLogits = new float[n * 13];
        clsLogits[(0 * 13) + 1] = 6f; // Heading
        for (var i = 1; i <= 4; i++)
        {
            clsLogits[(i * 13) + 6] = 6f; // Table
        }

        var raw = new TableNetRawLogits
        {
            UnitCount = n,
            NodeLogits = nodeLogits,
            PairHeadCount = 5,
            PairLogits = pairLogits,
            ClassCount = 13,
            ClassLogits = clsLogits,
            InferenceElapsed = TimeSpan.Zero
        };

        var decoded = TableNetPostprocessor.Decode(raw);
        var tables = TableGridMapper.MapTables(0, items, decoded);
        var blocks = LayoutBlockAssembler.AssembleBlocks(0, items, decoded, tables);

        Assert.Single(tables);
        Assert.Equal(2, tables[0].RowCount);
        Assert.Equal(2, tables[0].ColumnCount);
        Assert.Equal(4, tables[0].Cells.Count);
        Assert.True(tables[0].Cells[0].IsHeader);
        Assert.False(tables[0].Cells[2].IsHeader);

        Assert.Equal(2, blocks.Count);
        Assert.Equal(LayoutBlockKind.Heading, blocks[0].Kind);
        Assert.Equal(LayoutBlockKind.Table, blocks[1].Kind);

        var page = new PageResult
        {
            PageIndex = 0,
            Dimensions = new PageDimensions(500, 300, CoordinateUnit.Pixels),
            CoordinateSpace = new CoordinateSpace(CoordinateUnit.Pixels, CoordinateOrigin.TopLeft, 0),
            ContentSource = PageContentSource.Ocr,
            RawText = "Summary\nRegion Units\nNorth 1240",
            NormalizedText = "Summary\nRegion Units\nNorth 1240",
            TextItems = items,
            Blocks = blocks,
            Tables = tables
        };

        var sha = new string('b', 64);
        var doc = new DocumentParseResult
        {
            DocumentId = DocumentIdGenerator.CreateDocumentId(sha),
            ContentSha256 = sha,
            Pages = [page],
            RawText = page.RawText,
            NormalizedText = page.NormalizedText,
            Diagnostics = []
        };

        var json = OcriaDocumentJsonSerializer.Serialize(doc);
        var roundTripped = OcriaDocumentJsonSerializer.Deserialize(json);
        Assert.Equal(doc.DocumentId, roundTripped.DocumentId);
        Assert.Equal(1, roundTripped.PageCount);
        Assert.Equal(4, roundTripped.Pages[0].Tables![0].Cells.Count);

        var markdown = DocumentExporter.ToMarkdown(doc);
        Assert.Contains("## Summary", markdown, StringComparison.Ordinal);
        Assert.Contains("| Region | Units |", markdown, StringComparison.Ordinal);
        Assert.Contains("| --- | --- |", markdown, StringComparison.Ordinal);
        Assert.Contains("| North | 1240 |", markdown, StringComparison.Ordinal);

        var plain = DocumentExporter.ToPlainText(doc);
        Assert.Contains("North 1240", plain, StringComparison.Ordinal);

        // Verify serialized keys conform strictly to schemas/document-result.schema.json (no extra BoundingBox.Right/Bottom properties).
        using var jsonDoc = System.Text.Json.JsonDocument.Parse(json);
        var root = jsonDoc.RootElement;
        Assert.True(root.TryGetProperty("documentId", out _));
        Assert.True(root.TryGetProperty("schemaVersion", out _));
        var boxEl = root.GetProperty("pages")[0].GetProperty("textItems")[0].GetProperty("bounds");
        Assert.False(boxEl.TryGetProperty("right", out _));
        Assert.False(boxEl.TryGetProperty("bottom", out _));
    }

    private static TextItem MakeItem(int idx, string text, double x, double y, double w, double h) => new()
    {
        Id = DocumentIdGenerator.CreateTextItemId(0, idx),
        PageIndex = 0,
        RawText = text,
        NormalizedText = text,
        Bounds = new BoundingBox(x, y, w, h),
        ReadingOrderIndex = idx,
        Confidence = 0.98,
        Script = "latin"
    };
}
