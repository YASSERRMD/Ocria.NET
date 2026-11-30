using Xunit;

namespace Ocria.NET.UnitTests;

public sealed class PublicApiSurfaceTests
{
    private static readonly string[] ExpectedCoreExportedTypes =
    [
        "Ocria.NET.BoundingBox",
        "Ocria.NET.CoordinateOrigin",
        "Ocria.NET.CoordinateSpace",
        "Ocria.NET.CoordinateUnit",
        "Ocria.NET.DiagnosticSeverity",
        "Ocria.NET.DocumentIdGenerator",
        "Ocria.NET.DocumentInputFormat",
        "Ocria.NET.DocumentInputOptions",
        "Ocria.NET.DocumentParseResult",
        "Ocria.NET.Export.DocumentExporter",
        "Ocria.NET.IOcriaDiagnosticsObserver",
        "Ocria.NET.IOcriaDocumentIngestor",
        "Ocria.NET.IOcriaParser",
        "Ocria.NET.LayoutBlock",
        "Ocria.NET.LayoutBlockKind",
        "Ocria.NET.ModelProvenance",
        "Ocria.NET.Models.OcriaModelArtifactDescriptor",
        "Ocria.NET.Models.OcriaModelArtifactRole",
        "Ocria.NET.Models.OcriaModelManifest",
        "Ocria.NET.Models.OcriaNano1PinnedManifest",
        "Ocria.NET.NullOcriaDiagnosticsObserver",
        "Ocria.NET.OcriaErrorCode",
        "Ocria.NET.OcriaException",
        "Ocria.NET.OcriaIncompatibleManifestException",
        "Ocria.NET.OcriaIngestedDocument",
        "Ocria.NET.OcriaIngestedPage",
        "Ocria.NET.OcriaMissingArtifactException",
        "Ocria.NET.OcriaResourceLimits",
        "Ocria.NET.OcriaRuntimeOptions",
        "Ocria.NET.OcriaSchemaVersions",
        "Ocria.NET.OcriaSdkInfo",
        "Ocria.NET.OcriaStageTelemetry",
        "Ocria.NET.OcriaUnsupportedFormatException",
        "Ocria.NET.PageContentSource",
        "Ocria.NET.PageDimensions",
        "Ocria.NET.PageResult",
        "Ocria.NET.ParseDiagnostic",
        "Ocria.NET.PdfTextExtractionMode",
        "Ocria.NET.Serialization.OcriaDocumentJsonSerializer",
        "Ocria.NET.TableCell",
        "Ocria.NET.TableResult",
        "Ocria.NET.TextItem"
    ];

    [Fact]
    public void CoreAssembly_PublicExportedTypeSurfaceMatchesApprovedReleaseList()
    {
        var actual = typeof(IOcriaParser).Assembly
            .GetExportedTypes()
            .Select(static t => t.FullName!)
            .OrderBy(static n => n, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(ExpectedCoreExportedTypes, actual);
    }

    [Fact]
    public void CoreAssembly_UsesOnlyApprovedNamespaces()
    {
        var namespaces = typeof(IOcriaParser).Assembly
            .GetExportedTypes()
            .Select(static t => t.Namespace)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(static n => n, StringComparer.Ordinal)
            .ToArray();

        string[] expectedNamespaces =
        [
            "Ocria.NET",
            "Ocria.NET.Export",
            "Ocria.NET.Models",
            "Ocria.NET.Serialization"
        ];

        Assert.Equal(expectedNamespaces, namespaces);
    }
}
