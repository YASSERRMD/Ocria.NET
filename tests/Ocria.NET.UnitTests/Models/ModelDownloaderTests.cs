using System.Net;
using System.Text;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Models;
using Xunit;

namespace Ocria.NET.UnitTests.Models;

public sealed class ModelDownloaderTests
{
    [Fact]
    public async Task Downloader_FetchesVerifiesReusesExistingAndWritesManifest()
    {
        var payload = Encoding.UTF8.GetBytes("verified-model-bytes");
        var manifest = ModelDirectoryAndIntegrityTests.CreateSyntheticManifest(
            [("det.onnx", OcriaModelArtifactRole.Detector, payload)]);

        var requestCount = 0;
        using var handler = new StubHttpMessageHandler(_ =>
        {
            requestCount++;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(payload)
            };
        });
        using var client = new HttpClient(handler);
        using var downloader = new OcriaModelDownloader(client);

        var tempDir = Path.Combine(Path.GetTempPath(), $"ocria-dl-{Guid.NewGuid():N}");
        try
        {
            var resolved = await downloader.DownloadAsync(tempDir, manifest);
            Assert.Equal(1, requestCount);
            Assert.True(File.Exists(Path.Combine(tempDir, OcriaRuntimeOptions.DefaultManifestFileName)));
            Assert.True(File.Exists(resolved.GetRequiredPath(OcriaModelArtifactRole.Detector)));

            // Second invocation should skip already-verified local files without hitting HTTP.
            await downloader.DownloadAsync(tempDir, manifest);
            Assert.Equal(1, requestCount);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Downloader_RejectsCorruptDownloadAndCleansUpTempFiles()
    {
        var expected = Encoding.UTF8.GetBytes("expected-bytes-1234");
        var tampered = Encoding.UTF8.GetBytes("tampered-bytes-1234");
        var manifest = ModelDirectoryAndIntegrityTests.CreateSyntheticManifest(
            [("det.onnx", OcriaModelArtifactRole.Detector, expected)]);

        using var handler = new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(tampered)
        });
        using var client = new HttpClient(handler);
        using var downloader = new OcriaModelDownloader(client);

        var tempDir = Path.Combine(Path.GetTempPath(), $"ocria-dl-bad-{Guid.NewGuid():N}");
        try
        {
            var ex = await Assert.ThrowsAsync<OcriaException>(() => downloader.DownloadAsync(tempDir, manifest));
            Assert.Equal(OcriaErrorCode.ModelArtifactIntegrityFailed, ex.ErrorCode);
            Assert.False(File.Exists(Path.Combine(tempDir, "det.onnx")));
            Assert.Empty(Directory.GetFiles(tempDir, "*.part"));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(responder(request));
        }
    }
}
