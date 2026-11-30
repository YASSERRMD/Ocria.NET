using Ocria.NET.Models;
using Xunit;

namespace Ocria.NET.UnitTests.Models;

public sealed class ModelManifestTests
{
    [Fact]
    public void PinnedManifest_IsValidAndRoundTripsThroughJson()
    {
        var manifest = OcriaNano1PinnedManifest.CreateDefault();
        manifest.Validate();

        Assert.Equal("llamaindex/OCRia-nano-1", manifest.ModelName);
        Assert.Equal("1.0.0", manifest.ModelVersion);
        Assert.Equal(OcriaNano1PinnedManifest.PinnedRevision, manifest.ModelRevision);
        Assert.Equal(15, manifest.Artifacts.Count);
        Assert.NotNull(manifest.FindByRole(OcriaModelArtifactRole.Detector));
        Assert.NotNull(manifest.FindByRole(OcriaModelArtifactRole.Router));
        Assert.NotNull(manifest.FindByRole(OcriaModelArtifactRole.TableLayoutOnnx));

        var json = manifest.ToJson();
        var roundTripped = OcriaModelManifest.FromJson(json);

        Assert.Equal(manifest.ModelRevision, roundTripped.ModelRevision);
        Assert.Equal(manifest.Artifacts.Count, roundTripped.Artifacts.Count);
    }

    [Fact]
    public void ManifestValidation_RejectsIncompatibleSchemaAndPathTraversal()
    {
        var baseManifest = OcriaNano1PinnedManifest.CreateDefault();

        var badSchema = baseManifest with { ManifestSchemaVersion = "9.9" };
        var schemaEx = Assert.Throws<OcriaIncompatibleManifestException>(badSchema.Validate);
        Assert.Equal(OcriaErrorCode.IncompatibleModelManifest, schemaEx.ErrorCode);
        Assert.Equal("9.9", schemaEx.ManifestVersion);

        var traversal = baseManifest with
        {
            Artifacts =
            [
                new OcriaModelArtifactDescriptor
                {
                    FileName = "../det.onnx",
                    Role = OcriaModelArtifactRole.Detector,
                    SizeBytes = 10,
                    Sha256 = new string('a', 64)
                }
            ]
        };
        Assert.Throws<OcriaIncompatibleManifestException>(traversal.Validate);

        var badHash = baseManifest with
        {
            Artifacts =
            [
                new OcriaModelArtifactDescriptor
                {
                    FileName = "det.onnx",
                    Role = OcriaModelArtifactRole.Detector,
                    SizeBytes = 10,
                    Sha256 = "NOT-A-VALID-SHA256"
                }
            ]
        };
        Assert.Throws<OcriaIncompatibleManifestException>(badHash.Validate);

        var nonHttps = baseManifest with { BaseDownloadUrl = "http://example.com/models" };
        Assert.Throws<OcriaIncompatibleManifestException>(nonHttps.Validate);
    }
}
