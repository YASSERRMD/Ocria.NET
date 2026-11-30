using System.Buffers.Binary;
using System.Text;
using Ocria.NET.Documents;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Pipeline;
using Xunit;

namespace Ocria.NET.IntegrationTests;

public sealed class HostileInputSecurityTests
{
    private sealed class NonSeekableRepeatingStream : Stream
    {
        private readonly long _totalLength;
        private long _position;
        public long BytesRead { get; private set; }

        public NonSeekableRepeatingStream(long totalLength)
        {
            _totalLength = totalLength;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = _totalLength - _position;
            if (remaining <= 0)
            {
                return 0;
            }

            var toRead = (int)Math.Min(count, remaining);
            Array.Fill<byte>(buffer, (byte)'A', offset, toRead);
            _position += toRead;
            BytesRead += toRead;
            return toRead;
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = _totalLength - _position;
            if (remaining <= 0)
            {
                return ValueTask.FromResult(0);
            }

            var toRead = (int)Math.Min(buffer.Length, remaining);
            buffer.Span[..toRead].Fill((byte)'A');
            _position += toRead;
            BytesRead += toRead;
            return ValueTask.FromResult(toRead);
        }

        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task CraftedPngPixelBomb_RejectedBeforeAllocation()
    {
        // Valid PNG signature + IHDR chunk claiming 100,000 x 100,000 pixels (10 billion pixels).
        var pngBomb = new byte[33];
        byte[] sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        sig.CopyTo(pngBomb, 0);
        BinaryPrimitives.WriteUInt32BigEndian(pngBomb.AsSpan(8, 4), 13);
        Encoding.ASCII.GetBytes("IHDR").CopyTo(pngBomb, 12);
        BinaryPrimitives.WriteUInt32BigEndian(pngBomb.AsSpan(16, 4), 100_000);
        BinaryPrimitives.WriteUInt32BigEndian(pngBomb.AsSpan(20, 4), 100_000);
        pngBomb[24] = 8; // bit depth
        pngBomb[25] = 2; // RGB

        var ingestor = new DocumentIngestionService();
        using var parser = new OcriaDocumentParser(
            new OcriaRuntimeOptions { ModelDirectory = Path.GetTempPath() },
            ingestor);

        using var ms = new MemoryStream(pngBomb);
        var ex = await Assert.ThrowsAsync<OcriaException>(
            () => parser.ParseAsync(ms, DocumentInputOptions.Default));

        Assert.True(
            ex.ErrorCode is OcriaErrorCode.InputLimitExceeded or OcriaErrorCode.CorruptDocument,
            $"Expected InputLimitExceeded or CorruptDocument, got {ex.ErrorCode}: {ex.Message}");
    }

    [Fact]
    public async Task OversizedNonSeekableStream_AbortsEarlyAtMaxInputBytes()
    {
        var limits = OcriaResourceLimits.Default with { MaxInputBytes = 4096 };
        var ingestor = new DocumentIngestionService(limits);
        using var parser = new OcriaDocumentParser(
            new OcriaRuntimeOptions { ModelDirectory = Path.GetTempPath(), ResourceLimits = limits },
            ingestor);

        using var hostileStream = new NonSeekableRepeatingStream(100L * 1024 * 1024);
        var ex = await Assert.ThrowsAsync<OcriaException>(
            () => parser.ParseAsync(hostileStream, DocumentInputOptions.Default));

        Assert.Equal(OcriaErrorCode.InputLimitExceeded, ex.ErrorCode);
        Assert.True(hostileStream.BytesRead < 1024 * 1024, $"Stream should have aborted early, read {hostileStream.BytesRead} bytes.");
    }

    [Theory]
    [InlineData(new byte[] { })]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00 })]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 })]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37, 0x0A, 0x00 })]
    public async Task TruncatedOrEmptyPayloads_RejectedCleanly(byte[] payload)
    {
        var ingestor = new DocumentIngestionService();
        using var parser = new OcriaDocumentParser(
            new OcriaRuntimeOptions { ModelDirectory = Path.GetTempPath() },
            ingestor);

        using var ms = new MemoryStream(payload);
        var ex = await Assert.ThrowsAnyAsync<OcriaException>(
            () => parser.ParseAsync(ms, DocumentInputOptions.Default));

        Assert.True(
            ex.ErrorCode is OcriaErrorCode.CorruptDocument or OcriaErrorCode.UnsupportedFormat,
            $"Unexpected error code {ex.ErrorCode}");
    }

    [Fact]
    public async Task SpoofedFileNameHint_DoesNotBypassMagicByteSnifferAndDoesNotLeakSecretText()
    {
        var secretPayload = Encoding.UTF8.GetBytes("TOP_SECRET_CUSTOMER_TOKEN_999111222");
        var ingestor = new DocumentIngestionService();
        using var parser = new OcriaDocumentParser(
            new OcriaRuntimeOptions { ModelDirectory = Path.GetTempPath() },
            ingestor);

        using var ms = new MemoryStream(secretPayload);
        var ex = await Assert.ThrowsAsync<OcriaUnsupportedFormatException>(
            () => parser.ParseAsync(ms, new DocumentInputOptions { FileNameHint = "innocent.pdf" }));

        Assert.Equal(OcriaErrorCode.UnsupportedFormat, ex.ErrorCode);
        Assert.DoesNotContain("TOP_SECRET_CUSTOMER_TOKEN", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../det.onnx")]
    [InlineData("sub/det.onnx")]
    [InlineData(@"sub\det.onnx")]
    [InlineData("/etc/passwd")]
    public void ManifestPathTraversal_RejectedByValidation(string hostileFileName)
    {
        var manifest = new OcriaModelManifest
        {
            ManifestSchemaVersion = OcriaModelManifest.SupportedSchemaVersion,
            ModelName = "llamaindex/OCRia-nano-1",
            ModelVersion = "1.0.0",
            ModelRevision = OcriaNano1PinnedManifest.PinnedRevision,
            BaseDownloadUrl = "https://huggingface.co/llamaindex/OCRia-nano-1/resolve/main",
            Artifacts =
            [
                new OcriaModelArtifactDescriptor
                {
                    FileName = hostileFileName,
                    Role = OcriaModelArtifactRole.Detector,
                    SizeBytes = 100,
                    Sha256 = new string('a', 64),
                    Required = true
                }
            ]
        };

        var ex = Assert.Throws<OcriaIncompatibleManifestException>(() => manifest.Validate());
        Assert.Equal(OcriaErrorCode.IncompatibleModelManifest, ex.ErrorCode);
    }

    [Theory]
    [InlineData("http://huggingface.co/llamaindex/OCRia-nano-1")]
    [InlineData("file:///tmp/models")]
    public void ManifestNonHttpsUrl_RejectedByValidation(string hostileUrl)
    {
        var manifest = new OcriaModelManifest
        {
            ManifestSchemaVersion = OcriaModelManifest.SupportedSchemaVersion,
            ModelName = "llamaindex/OCRia-nano-1",
            ModelVersion = "1.0.0",
            ModelRevision = OcriaNano1PinnedManifest.PinnedRevision,
            BaseDownloadUrl = hostileUrl,
            Artifacts =
            [
                new OcriaModelArtifactDescriptor
                {
                    FileName = "det.onnx",
                    Role = OcriaModelArtifactRole.Detector,
                    SizeBytes = 100,
                    Sha256 = new string('a', 64),
                    Required = true
                }
            ]
        };

        var ex = Assert.Throws<OcriaIncompatibleManifestException>(() => manifest.Validate());
        Assert.Equal(OcriaErrorCode.IncompatibleModelManifest, ex.ErrorCode);
    }
}
