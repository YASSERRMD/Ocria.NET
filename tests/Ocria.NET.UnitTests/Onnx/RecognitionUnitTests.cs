using Ocria.NET.Onnx.Detection;
using Ocria.NET.Onnx.Recognition;
using Ocria.NET.Onnx.Routing;
using Xunit;

namespace Ocria.NET.UnitTests.Onnx;

public sealed class RecognitionUnitTests
{
    [Fact]
    public void CtcSequenceDecoder_CollapsesRepeatsAndSkipsBlanks()
    {
        var charset = new RecognitionCharset
        {
            Group = OcriaScriptGroup.Latin,
            Tokens = ["H", "i", " ", "4", "2"],
            VisualRtl = false
        };

        // Sequence: [0, 1, 1, 0, 2, 3, 4, 4, 0, 5] -> "Hi 42"
        var raw = new RawLineSequence
        {
            TokenIds = [0, 1, 1, 0, 2, 3, 4, 4, 0, 5],
            StepConfidences = [0.99f, 0.90f, 0.80f, 0.99f, 0.95f, 0.85f, 0.92f, 0.88f, 0.99f, 0.98f],
            ResizedWidth = 40,
            TimestepStride = 4
        };

        var decoded = CtcSequenceDecoder.Decode(raw, charset);

        Assert.Equal("Hi 42", decoded.RawText);
        Assert.Equal("Hi 42", decoded.NormalizedText);
        Assert.Equal(5, decoded.EmittedStepConfidences.Count);
        Assert.Equal(2, decoded.WordSpans.Count);

        var conf = ConfidenceMapper.ComputeLineConfidence(decoded.EmittedStepConfidences);
        Assert.NotNull(conf);
        Assert.InRange(conf!.Value, 0.919, 0.921);
    }

    [Fact]
    public void RtlBidiReorderer_PreservesArabicOrderAndEmbeddedDigits()
    {
        // Visual L->R string for logical "مرحبا 2026" is "2026 ابحرم"
        var logical = RtlBidiReorderer.VisualToLogical("2026 ابحرم");
        Assert.Equal("مرحبا 2026", logical);

        Assert.True(RtlBidiReorderer.IsRtlText("تقرير المستند الرقمي رقم 12345"));
        Assert.False(RtlBidiReorderer.IsRtlText("Total amount 123.45"));
        Assert.False(RtlBidiReorderer.IsRtlText("0123456789"));
    }

    [Fact]
    public void ConfidenceMapper_DistinguishesUnavailableFromZeroAndFiltersJunk()
    {
        Assert.Null(ConfidenceMapper.ComputeLineConfidence([]));
        Assert.Equal(0.0, ConfidenceMapper.ComputeLineConfidence([0.0f]));
        Assert.True(ConfidenceMapper.IsLikelyJunk("---", 0.99));
        Assert.True(ConfidenceMapper.IsLikelyJunk("l", 0.2));
        Assert.False(ConfidenceMapper.IsLikelyJunk("A", 0.95));
    }

    [Fact]
    public void CoordinateBackprojector_InvertsFlipAndSidewaysRotations()
    {
        var quad = new TextQuad((10, 20), (110, 20), (110, 40), (10, 40));

        var flippedBack = CoordinateBackprojector.BackprojectQuad(quad, flipped180: true, turnedSidewaysCcw90: false, 200, 100);
        var box = flippedBack.ToBoundingBox();
        Assert.InRange(box.X, 88.9, 89.1);
        Assert.InRange(box.Y, 58.9, 59.1);

        var wordBox = CoordinateBackprojector.ProjectWordSpan(quad, new LineWordSpan(0.25f, 0.75f));
        Assert.InRange(wordBox.X, 34.9, 35.1);
        Assert.InRange(wordBox.Width, 49.9, 50.1);
    }

    [Fact]
    public void ReadingOrderReconstructor_OrdersLtrAndRtlRowsProperly()
    {
        var candidates = new[]
        {
            new RecognizedLineCandidate
            {
                RawText = "World",
                NormalizedText = "World",
                Bounds = new BoundingBox(150, 10, 80, 20),
                Confidence = 0.95,
                Script = OcriaScriptGroup.Latin
            },
            new RecognizedLineCandidate
            {
                RawText = "Hello",
                NormalizedText = "Hello",
                Bounds = new BoundingBox(20, 12, 80, 20),
                Confidence = 0.98,
                Script = OcriaScriptGroup.Latin
            },
            new RecognizedLineCandidate
            {
                RawText = "الأول",
                NormalizedText = "الأول",
                Bounds = new BoundingBox(200, 60, 70, 22),
                Confidence = 0.91,
                Script = OcriaScriptGroup.Rtl
            },
            new RecognizedLineCandidate
            {
                RawText = "الثاني",
                NormalizedText = "الثاني",
                Bounds = new BoundingBox(80, 61, 70, 22),
                Confidence = 0.90,
                Script = OcriaScriptGroup.Rtl
            }
        };

        var (items, _, normalized) = ReadingOrderReconstructor.Reconstruct(0, candidates);

        Assert.Equal(4, items.Count);
        Assert.Equal("Hello", items[0].NormalizedText);
        Assert.Equal("World", items[1].NormalizedText);
        // RTL row orders rightmost item first!
        Assert.Equal("الأول", items[2].NormalizedText);
        Assert.Equal("الثاني", items[3].NormalizedText);
        Assert.Equal("Hello World\nالأول الثاني", normalized);
    }
}
