using System.Runtime.InteropServices;
using Ocria.NET.Documents;
using Ocria.NET.Onnx.Runtime;
using Xunit;

namespace Ocria.NET.IntegrationTests;

public sealed class PlatformCompatibilityTests
{
    private static string FixturePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    [Fact]
    public async Task ActivePlatform_LoadsSkiaPdfiumAndOnnxRuntimeNativeAssetsCleanly()
    {
        // 1. Verify SkiaSharp native image decoder works on this RID.
        var pngBytes = await File.ReadAllBytesAsync(FixturePath("english_sample.png"));
        var raster = SkiaImageDecoder.Decode(pngBytes, OcriaResourceLimits.DefaultMaxImagePixels);
        Assert.Equal(900, raster.Width);
        Assert.Equal(420, raster.Height);

        // 2. Verify PDFtoImage / PDFium native rasterizer works on this RID.
        var pdfBytes = await File.ReadAllBytesAsync(FixturePath("digital_multipage.pdf"));
        var pdfRaster = PdfRenderAdapter.RenderPage(pdfBytes, 0, OcriaResourceLimits.DefaultMaxImagePixels);
        Assert.True(pdfRaster.Width > 0 && pdfRaster.Height > 0);

        // 3. Verify ONNX Runtime native SessionOptions initialization works on this RID.
        var factory = new OcriaOnnxSessionFactory(new OcriaRuntimeOptions
        {
            ModelDirectory = Path.GetTempPath(),
            DeterministicCpuExecution = true,
            InterOpNumThreads = 1
        });
        using var sessionOptions = factory.CreateSessionOptions();
        Assert.NotNull(sessionOptions);
    }

    [Fact]
    public void WindowsX64_NativeRuntimeContractCheck()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.Equal(Architecture.X64, RuntimeInformation.ProcessArchitecture);
        Assert.StartsWith("win", RuntimeInformation.RuntimeIdentifier, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LinuxX64_NativeRuntimeContractCheck()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        Assert.Equal(Architecture.X64, RuntimeInformation.ProcessArchitecture);
        Assert.StartsWith("linux", RuntimeInformation.RuntimeIdentifier, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MacOsArm64_NativeRuntimeContractCheck()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        Assert.Equal(Architecture.Arm64, RuntimeInformation.ProcessArchitecture);
        Assert.StartsWith("osx", RuntimeInformation.RuntimeIdentifier, StringComparison.OrdinalIgnoreCase);
    }
}
