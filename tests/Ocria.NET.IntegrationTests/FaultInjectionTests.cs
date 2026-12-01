using System.Security.Cryptography;
using Ocria.NET.Documents;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Pipeline;
using Ocria.NET.Onnx.Runtime;
using Xunit;

namespace Ocria.NET.IntegrationTests;

public sealed class FaultInjectionTests
{
    private static string FixturePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    private static string CreateTempModelBundle(out OcriaModelManifest manifest, bool tamperDetector = false, bool omitDetector = false)
    {
        var dir = Path.Combine(Path.GetTempPath(), $"ocria-fault-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);

        var artifacts = new List<OcriaModelArtifactDescriptor>();
        var requiredRoles = new (string FileName, OcriaModelArtifactRole Role)[]
        {
            ("det.onnx", OcriaModelArtifactRole.Detector),
            ("det.meta.json", OcriaModelArtifactRole.DetectorMetadata),
            ("router.onnx", OcriaModelArtifactRole.Router),
            ("rec_latin.onnx", OcriaModelArtifactRole.RecognizerLatin),
            ("rec_latin.charset.json", OcriaModelArtifactRole.RecognizerLatinCharset),
            ("rec_cjk.onnx", OcriaModelArtifactRole.RecognizerCjk),
            ("rec_cjk.charset.json", OcriaModelArtifactRole.RecognizerCjkCharset),
            ("rec_rtl.onnx", OcriaModelArtifactRole.RecognizerRtl),
            ("rec_rtl.charset.json", OcriaModelArtifactRole.RecognizerRtlCharset),
            ("rec_rtl.meta.json", OcriaModelArtifactRole.RecognizerRtlMetadata),
            ("rec_world.onnx", OcriaModelArtifactRole.RecognizerWorld),
            ("rec_world.charset.json", OcriaModelArtifactRole.RecognizerWorldCharset)
        };

        foreach (var (fileName, role) in requiredRoles)
        {
            var payload = System.Text.Encoding.UTF8.GetBytes($"synthetic-placeholder-{fileName}");
            var expectedHash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
            artifacts.Add(new OcriaModelArtifactDescriptor
            {
                FileName = fileName,
                Role = role,
                SizeBytes = payload.Length,
                Sha256 = expectedHash,
                Required = true
            });

            if (omitDetector && role == OcriaModelArtifactRole.Detector)
            {
                continue;
            }

            if (tamperDetector && role == OcriaModelArtifactRole.Detector)
            {
                payload[0] ^= 0xFF;
            }

            File.WriteAllBytes(Path.Combine(dir, fileName), payload);
        }

        manifest = new OcriaModelManifest
        {
            ManifestSchemaVersion = OcriaModelManifest.SupportedSchemaVersion,
            ModelName = "llamaindex/OCRia-nano-1",
            ModelVersion = "1.0.0",
            ModelRevision = OcriaNano1PinnedManifest.PinnedRevision,
            BaseDownloadUrl = "https://huggingface.co/llamaindex/OCRia-nano-1/resolve/main",
            Artifacts = artifacts
        };

        File.WriteAllText(Path.Combine(dir, OcriaRuntimeOptions.DefaultManifestFileName), manifest.ToJson());
        return dir;
    }

    [Fact]
    public async Task SingleByteTamperedArtifact_FailsClosedWithIntegrityError()
    {
        var dir = CreateTempModelBundle(out _, tamperDetector: true);
        try
        {
            var opts = new OcriaRuntimeOptions { ModelDirectory = dir, VerifyArtifactHashes = true };
            using var parser = new OcriaDocumentParser(opts, new DocumentIngestionService());

            var ex = await Assert.ThrowsAsync<OcriaException>(() => parser.WarmUpAsync());
            Assert.Equal(OcriaErrorCode.ModelArtifactIntegrityFailed, ex.ErrorCode);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task MissingRequiredArtifact_FailsClosedWithModelArtifactMissing()
    {
        var dir = CreateTempModelBundle(out _, omitDetector: true);
        try
        {
            var opts = new OcriaRuntimeOptions { ModelDirectory = dir, VerifyArtifactHashes = true };
            using var parser = new OcriaDocumentParser(opts, new DocumentIngestionService());

            var ex = await Assert.ThrowsAsync<OcriaMissingArtifactException>(() => parser.WarmUpAsync());
            Assert.Equal(OcriaErrorCode.ModelArtifactMissing, ex.ErrorCode);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task CorruptManifestJson_FailsClosedWithIncompatibleModelManifest()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"ocria-corrupt-manifest-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(dir, OcriaRuntimeOptions.DefaultManifestFileName), "{not-valid-json");
            var opts = new OcriaRuntimeOptions { ModelDirectory = dir, VerifyArtifactHashes = true };
            using var parser = new OcriaDocumentParser(opts, new DocumentIngestionService());

            var ex = await Assert.ThrowsAsync<OcriaIncompatibleManifestException>(() => parser.WarmUpAsync());
            Assert.Equal(OcriaErrorCode.IncompatibleModelManifest, ex.ErrorCode);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task DoubleDisposeAndPostDisposeCalls_AreIdempotentAndThrowObjectDisposed()
    {
        var opts = new OcriaRuntimeOptions { ModelDirectory = Path.GetTempPath() };
        var sessionManager = new OcriaSessionManager(opts);
        var parser = new OcriaDocumentParser(sessionManager, new DocumentIngestionService(), ownsSessionManager: true);

        parser.Dispose();
        parser.Dispose(); // Must be idempotent
        sessionManager.Dispose(); // Must be idempotent

        await Assert.ThrowsAsync<ObjectDisposedException>(() => parser.WarmUpAsync());
        using var ms = new MemoryStream([1, 2, 3]);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => parser.ParseAsync(ms, DocumentInputOptions.Default));
    }

    [Fact]
    public async Task DisabledLayoutAndTableOptions_EmitNullBlocksAndTables()
    {
        var opts = new OcriaRuntimeOptions { ModelDirectory = Path.GetTempPath() };
        using var parser = new OcriaDocumentParser(opts, new DocumentIngestionService());

        await using var stream = File.OpenRead(FixturePath("digital_multipage.pdf"));
        var result = await parser.ParseAsync(
            stream,
            new DocumentInputOptions
            {
                PdfTextMode = PdfTextExtractionMode.NativeTextOnly,
                EnableLayoutAnalysis = false,
                EnableTableExtraction = false,
                PreserveRawText = false
            });

        Assert.All(result.Pages, p =>
        {
            Assert.Null(p.Blocks);
            Assert.Null(p.Tables);
            Assert.Equal(p.NormalizedText, p.RawText);
        });
    }
}
