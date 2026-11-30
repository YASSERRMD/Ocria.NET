using System.Security.Cryptography;
using System.Text;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Models;
using Xunit;

namespace Ocria.NET.UnitTests.Models;

public sealed class ModelDirectoryAndIntegrityTests
{
    [Fact]
    public void Resolver_ThrowsTypedException_WhenDirectoryOrRequiredArtifactIsMissing()
    {
        var missingDir = Path.Combine(Path.GetTempPath(), $"ocria-missing-{Guid.NewGuid():N}");
        var options = new OcriaRuntimeOptions { ModelDirectory = missingDir };

        var dirEx = Assert.Throws<OcriaMissingArtifactException>(() => ModelDirectoryResolver.Resolve(options));
        Assert.Equal(OcriaErrorCode.ModelArtifactMissing, dirEx.ErrorCode);

        var tempDir = Path.Combine(Path.GetTempPath(), $"ocria-partial-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var manifest = CreateSyntheticManifest([("det.onnx", OcriaModelArtifactRole.Detector, "hello"u8.ToArray())]);
            var artifactEx = Assert.Throws<OcriaMissingArtifactException>(
                () => ModelDirectoryResolver.ResolveWithManifest(tempDir, manifest));
            Assert.Equal("det.onnx", artifactEx.ArtifactName);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task Verifier_DetectsSizeMismatchCorruptHashAndValidArtifacts()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ocria-verify-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            var goodBytes = Encoding.UTF8.GetBytes("synthetic-onnx-payload");
            var manifest = CreateSyntheticManifest([("det.onnx", OcriaModelArtifactRole.Detector, goodBytes)]);
            var filePath = Path.Combine(tempDir, "det.onnx");

            await File.WriteAllBytesAsync(filePath, goodBytes);
            var resolved = ModelDirectoryResolver.ResolveWithManifest(tempDir, manifest);
            var digests = await ArtifactIntegrityVerifier.VerifyAllAsync(resolved);
            Assert.Single(digests);
            Assert.Equal(manifest.Artifacts[0].Sha256, digests["det.onnx"]);

            // Corrupt content with identical length -> SHA-256 mismatch
            var corruptSameLen = Encoding.UTF8.GetBytes("synthetic-onnx-payloaX");
            await File.WriteAllBytesAsync(filePath, corruptSameLen);
            var hashEx = await Assert.ThrowsAsync<OcriaException>(() => ArtifactIntegrityVerifier.VerifyAllAsync(resolved));
            Assert.Equal(OcriaErrorCode.ModelArtifactIntegrityFailed, hashEx.ErrorCode);

            // Truncated content -> size mismatch
            await File.WriteAllBytesAsync(filePath, "short"u8.ToArray());
            var sizeEx = await Assert.ThrowsAsync<OcriaException>(() => ArtifactIntegrityVerifier.VerifyAllAsync(resolved));
            Assert.Equal(OcriaErrorCode.ModelArtifactIntegrityFailed, sizeEx.ErrorCode);
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    internal static OcriaModelManifest CreateSyntheticManifest(
        IEnumerable<(string FileName, OcriaModelArtifactRole Role, byte[] Payload)> items)
    {
        var descriptors = items.Select(static item => new OcriaModelArtifactDescriptor
        {
            FileName = item.FileName,
            Role = item.Role,
            SizeBytes = item.Payload.Length,
            Sha256 = Convert.ToHexString(SHA256.HashData(item.Payload)).ToLowerInvariant(),
            Required = true
        }).ToArray();

        return new OcriaModelManifest
        {
            ManifestSchemaVersion = OcriaModelManifest.SupportedSchemaVersion,
            ModelName = "llamaindex/OCRia-nano-1",
            ModelVersion = "1.0.0-test",
            ModelRevision = "0123456789abcdef0123456789abcdef01234567",
            BaseDownloadUrl = "https://example.test/models",
            Artifacts = descriptors
        };
    }
}
