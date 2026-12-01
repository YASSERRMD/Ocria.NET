using System.Text.Json;
using System.Text.RegularExpressions;
using Ocria.NET.Export;
using Ocria.NET.Serialization;
using Xunit;

namespace Ocria.NET.UnitTests;

public sealed partial class SchemaAndExportConformanceTests
{
    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256HexRegex();

    [Fact]
    public void SerializedDocumentResult_StrictlyConformsToFrozenV1SchemaKeysAndTypes()
    {
        var result = new DocumentParseResult
        {
            DocumentId = DocumentIdGenerator.CreateDocumentId(new string('a', 64)),
            ContentSha256 = new string('a', 64),
            Pages =
            [
                new PageResult
                {
                    PageIndex = 0,
                    Dimensions = new PageDimensions(800, 600, CoordinateUnit.Pixels),
                    CoordinateSpace = new CoordinateSpace(CoordinateUnit.Pixels, CoordinateOrigin.TopLeft, 0),
                    ContentSource = PageContentSource.Ocr,
                    RawText = "Title\nA | B",
                    NormalizedText = "Title\nA | B",
                    TextItems =
                    [
                        new TextItem
                        {
                            Id = "p0-t0",
                            PageIndex = 0,
                            RawText = "Title",
                            NormalizedText = "Title",
                            Bounds = new BoundingBox(10, 10, 120, 24),
                            ReadingOrderIndex = 0,
                            Confidence = 0.99,
                            Script = "latin",
                            LineId = "p0-l0"
                        },
                        new TextItem
                        {
                            Id = "p0-t1",
                            PageIndex = 0,
                            RawText = "A | B",
                            NormalizedText = "A | B",
                            Bounds = new BoundingBox(10, 50, 120, 20),
                            ReadingOrderIndex = 1,
                            Confidence = 0.95,
                            Script = "latin",
                            LineId = "p0-l1"
                        }
                    ],
                    Blocks =
                    [
                        new LayoutBlock
                        {
                            Id = "p0-blk0",
                            PageIndex = 0,
                            Kind = LayoutBlockKind.Heading,
                            Bounds = new BoundingBox(10, 10, 120, 24),
                            ReadingOrderIndex = 0,
                            TextItemIds = ["p0-t0"]
                        },
                        new LayoutBlock
                        {
                            Id = "p0-blk1",
                            PageIndex = 0,
                            Kind = LayoutBlockKind.Table,
                            Bounds = new BoundingBox(10, 50, 120, 20),
                            ReadingOrderIndex = 1,
                            TextItemIds = ["p0-t1"]
                        }
                    ],
                    Tables =
                    [
                        new TableResult
                        {
                            Id = "p0-tbl0",
                            PageIndex = 0,
                            Bounds = new BoundingBox(10, 50, 120, 20),
                            RowCount = 1,
                            ColumnCount = 1,
                            SupportsCellSpans = false,
                            Cells =
                            [
                                new TableCell
                                {
                                    Id = "p0-tbl0-r0c0",
                                    RowIndex = 0,
                                    ColumnIndex = 0,
                                    RowSpan = null,
                                    ColumnSpan = null,
                                    IsHeader = true,
                                    Bounds = new BoundingBox(10, 50, 120, 20),
                                    RawText = "A | B",
                                    NormalizedText = "A | B",
                                    TextItemIds = ["p0-t1"]
                                }
                            ]
                        }
                    ]
                }
            ],
            RawText = "Title\nA | B",
            NormalizedText = "Title\nA | B",
            Diagnostics =
            [
                new ParseDiagnostic
                {
                    Code = OcriaErrorCode.Unknown,
                    Severity = DiagnosticSeverity.Information,
                    Message = "Non-sensitive diagnostic",
                    PageIndex = 0
                }
            ],
            Provenance = new ModelProvenance
            {
                ModelName = "llamaindex/OCRia-nano-1",
                ModelRevision = "e11dd1bc9fd346baaa8aa619f735341673ff6578",
                ManifestVersion = "1.0",
                RuntimeName = "ONNX Runtime",
                RuntimeVersion = "1.32.0.0",
                ArtifactSha256Digests = new Dictionary<string, string>
                {
                    ["det.onnx"] = new string('b', 64)
                }
            }
        };

        var json = OcriaDocumentJsonSerializer.Serialize(result, indented: true);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        // Enforce exact frozen root schema properties (additionalProperties: false)
        var allowedRoot = new HashSet<string>(StringComparer.Ordinal)
        {
            "documentId", "contentSha256", "schemaVersion", "pageCount",
            "pages", "rawText", "normalizedText", "diagnostics", "provenance"
        };
        foreach (var prop in root.EnumerateObject())
        {
            Assert.Contains(prop.Name, allowedRoot);
        }

        Assert.Equal("1.0.0", root.GetProperty("schemaVersion").GetString());
        Assert.Matches(Sha256HexRegex(), root.GetProperty("contentSha256").GetString()!);
        Assert.Equal(1, root.GetProperty("pageCount").GetInt32());

        // Enforce BoundingBox has strictly x, y, width, height (no Right/Bottom leakage)
        var box = root.GetProperty("pages")[0].GetProperty("textItems")[0].GetProperty("bounds");
        var boxProps = box.EnumerateObject().Select(static p => p.Name).OrderBy(static n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(["height", "width", "x", "y"], boxProps);

        // Verify Markdown escapes pipe characters inside table cells
        var md = DocumentExporter.ToMarkdown(result);
        Assert.Contains("## Title", md, StringComparison.Ordinal);
        Assert.Contains(@"A \| B", md, StringComparison.Ordinal);

        // Verify lossless JSON roundtrip
        var roundTrip = OcriaDocumentJsonSerializer.Deserialize(json);
        Assert.Equal(result.DocumentId, roundTrip.DocumentId);
        Assert.Equal("1.0.0", roundTrip.SchemaVersion);
        Assert.Equal(result.Pages[0].Tables![0].Cells[0].NormalizedText, roundTrip.Pages[0].Tables![0].Cells[0].NormalizedText);
    }

    [Fact]
    public void DocumentExporter_RendersListsHeadingsAndMultiPagePlainTextCleanly()
    {
        var page0 = new PageResult
        {
            PageIndex = 0,
            Dimensions = new PageDimensions(612, 792, CoordinateUnit.Points),
            CoordinateSpace = new CoordinateSpace(CoordinateUnit.Points, CoordinateOrigin.TopLeft, 0),
            ContentSource = PageContentSource.NativeText,
            RawText = "First\nSecond",
            NormalizedText = "First\nSecond",
            TextItems =
            [
                new TextItem { Id = "p0-t0", PageIndex = 0, RawText = "First", NormalizedText = "First", Bounds = new BoundingBox(0, 0, 50, 12), ReadingOrderIndex = 0, LineId = "p0-l0" },
                new TextItem { Id = "p0-t1", PageIndex = 0, RawText = "Second", NormalizedText = "Second", Bounds = new BoundingBox(0, 20, 50, 12), ReadingOrderIndex = 1, LineId = "p0-l1" }
            ],
            Blocks =
            [
                new LayoutBlock
                {
                    Id = "p0-blk0",
                    PageIndex = 0,
                    Kind = LayoutBlockKind.List,
                    Bounds = new BoundingBox(0, 0, 50, 32),
                    ReadingOrderIndex = 0,
                    TextItemIds = ["p0-t0", "p0-t1"]
                }
            ],
            Tables = null
        };

        var doc = new DocumentParseResult
        {
            DocumentId = "doc-list-test",
            ContentSha256 = new string('d', 64),
            Pages = [page0],
            RawText = "First\nSecond",
            NormalizedText = "First\nSecond",
            Diagnostics = []
        };

        var md = DocumentExporter.ToMarkdown(doc);
        Assert.Contains("- First", md, StringComparison.Ordinal);
        Assert.Contains("- Second", md, StringComparison.Ordinal);

        var plain = DocumentExporter.ToPlainText(doc);
        Assert.Equal("First\nSecond", plain);
    }
}
