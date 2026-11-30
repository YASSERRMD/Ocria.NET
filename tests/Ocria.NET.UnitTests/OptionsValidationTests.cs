using Xunit;

namespace Ocria.NET.UnitTests;

public sealed class OptionsValidationTests
{
    [Fact]
    public void DefaultResourceLimits_AreValidAndBounded()
    {
        var limits = OcriaResourceLimits.Default;

        limits.Validate();

        Assert.Equal(OcriaResourceLimits.DefaultMaxInputBytes, limits.MaxInputBytes);
        Assert.Equal(OcriaResourceLimits.DefaultMaxPageCount, limits.MaxPageCount);
        Assert.Equal(OcriaResourceLimits.DefaultMaxImagePixels, limits.MaxImagePixels);
        Assert.Equal(OcriaResourceLimits.DefaultPerDocumentTimeout, limits.PerDocumentTimeout);
        Assert.Equal(1, limits.MaxConcurrentDocuments);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1024)]
    public void ResourceLimits_RejectsNonPositiveInputBytes(long maxInputBytes)
    {
        var limits = new OcriaResourceLimits { MaxInputBytes = maxInputBytes };

        var ex = Assert.Throws<OcriaException>(limits.Validate);

        Assert.Equal(OcriaErrorCode.InvalidOptions, ex.ErrorCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ResourceLimits_RejectsNonPositivePageCount(int maxPageCount)
    {
        var limits = new OcriaResourceLimits { MaxPageCount = maxPageCount };

        var ex = Assert.Throws<OcriaException>(limits.Validate);

        Assert.Equal(OcriaErrorCode.InvalidOptions, ex.ErrorCode);
    }

    [Fact]
    public void ResourceLimits_RejectsNonPositiveTimeoutAndConcurrency()
    {
        var badTimeout = new OcriaResourceLimits { PerDocumentTimeout = TimeSpan.Zero };
        var badConcurrency = new OcriaResourceLimits { MaxConcurrentDocuments = 0 };
        var badPixels = new OcriaResourceLimits { MaxImagePixels = 0 };

        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(badTimeout.Validate).ErrorCode);
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(badConcurrency.Validate).ErrorCode);
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(badPixels.Validate).ErrorCode);
    }

    [Fact]
    public void RuntimeOptions_RequiresExplicitModelDirectoryAndValidThreads()
    {
        var valid = new OcriaRuntimeOptions { ModelDirectory = "/models/ocria-nano-1" };
        valid.Validate();

        Assert.True(valid.VerifyArtifactHashes);
        Assert.True(valid.DeterministicCpuExecution);
        Assert.Equal(1, valid.InterOpNumThreads);

        var emptyDir = new OcriaRuntimeOptions { ModelDirectory = "   " };
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(emptyDir.Validate).ErrorCode);

        var emptyManifest = new OcriaRuntimeOptions { ModelDirectory = "/models", ManifestFileName = "" };
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(emptyManifest.Validate).ErrorCode);

        var badIntra = new OcriaRuntimeOptions { ModelDirectory = "/models", IntraOpNumThreads = 0 };
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(badIntra.Validate).ErrorCode);

        var badInter = new OcriaRuntimeOptions { ModelDirectory = "/models", InterOpNumThreads = -2 };
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(badInter.Validate).ErrorCode);
    }

    [Fact]
    public void DocumentInputOptions_ValidatesPageRangeAndEnums()
    {
        DocumentInputOptions.Default.Validate();

        var validRange = new DocumentInputOptions { StartPage = 2, EndPage = 5 };
        validRange.Validate();

        var reversedRange = new DocumentInputOptions { StartPage = 5, EndPage = 2 };
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(reversedRange.Validate).ErrorCode);

        var zeroStart = new DocumentInputOptions { StartPage = 0 };
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(zeroStart.Validate).ErrorCode);

        var zeroEnd = new DocumentInputOptions { EndPage = 0 };
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(zeroEnd.Validate).ErrorCode);

        var invalidFormat = new DocumentInputOptions { Format = (DocumentInputFormat)999 };
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(invalidFormat.Validate).ErrorCode);

        var invalidPdfMode = new DocumentInputOptions { PdfTextMode = (PdfTextExtractionMode)999 };
        Assert.Equal(OcriaErrorCode.InvalidOptions, Assert.Throws<OcriaException>(invalidPdfMode.Validate).ErrorCode);
    }
}
