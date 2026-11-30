using Xunit;

namespace Ocria.NET.UnitTests;

public sealed class ExceptionContractTests
{
    [Fact]
    public void TypedExceptions_ExposeExpectedStructuredErrorCodes()
    {
        var missing = new OcriaMissingArtifactException("Detector model missing.", "detector.onnx");
        Assert.Equal(OcriaErrorCode.ModelArtifactMissing, missing.ErrorCode);
        Assert.Equal("detector.onnx", missing.ArtifactName);

        var manifest = new OcriaIncompatibleManifestException("Unsupported manifest.", "9.0");
        Assert.Equal(OcriaErrorCode.IncompatibleModelManifest, manifest.ErrorCode);
        Assert.Equal("9.0", manifest.ManifestVersion);

        var format = new OcriaUnsupportedFormatException("Unsupported format.", "application/octet-stream");
        Assert.Equal(OcriaErrorCode.UnsupportedFormat, format.ErrorCode);
        Assert.Equal("application/octet-stream", format.DetectedFormat);

        var inner = new InvalidOperationException("inner");
        var generic = new OcriaException(OcriaErrorCode.CorruptDocument, "Corrupt header.", inner);
        Assert.Equal(OcriaErrorCode.CorruptDocument, generic.ErrorCode);
        Assert.Same(inner, generic.InnerException);
    }
}
