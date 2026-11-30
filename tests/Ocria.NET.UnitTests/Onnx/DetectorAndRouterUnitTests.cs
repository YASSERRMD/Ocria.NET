using Ocria.NET.Onnx.Detection;
using Ocria.NET.Onnx.Imaging;
using Ocria.NET.Onnx.Routing;
using Xunit;

namespace Ocria.NET.UnitTests.Onnx;

public sealed class DetectorAndRouterUnitTests
{
    [Fact]
    public void ImageOps_Rot90ToGrayAndMinAreaRect_MatchReferenceDefinitions()
    {
        var img = new OcriaPixelBuffer(3, 2, 1, [1, 2, 3, 4, 5, 6]);
        var r1 = OcriaImageOps.Rot90CounterClockwise(img, 1);
        Assert.Equal(2, r1.Width);
        Assert.Equal(3, r1.Height);
        Assert.Equal([3, 6, 2, 5, 1, 4], r1.Data);

        var r2 = OcriaImageOps.Rot90CounterClockwise(img, 2);
        Assert.Equal([6, 5, 4, 3, 2, 1], r2.Data);

        // BT.601 pure white stays 255, pure black stays 0
        var rgb = new OcriaPixelBuffer(2, 1, 3, [255, 255, 255, 0, 0, 0]);
        var gray = OcriaImageOps.ToGray(rgb);
        Assert.Equal([255, 0], gray.Data);

        var rect = OcriaImageOps.MinAreaRect([(0f, 0f), (10f, 0f), (10f, 4f), (0f, 4f)]);
        Assert.InRange(rect.CenterX, 4.99f, 5.01f);
        Assert.InRange(rect.CenterY, 1.99f, 2.01f);
        Assert.InRange(MathF.Max(rect.Width, rect.Height), 9.99f, 10.01f);
        Assert.InRange(MathF.Min(rect.Width, rect.Height), 3.99f, 4.01f);
    }

    [Fact]
    public void DetectorPreprocessor_RoundsToMultipleOf32AndNormalizes()
    {
        var white = new byte[100 * 50 * 3];
        Array.Fill(white, (byte)255);
        var buf = new OcriaPixelBuffer(100, 50, 3, white);

        var prepared = DetectorPreprocessor.Prepare(buf, longSide: 1600);

        Assert.Equal(0, prepared.Width % 32);
        Assert.Equal(0, prepared.Height % 32);
        Assert.Equal(3 * prepared.Width * prepared.Height, prepared.TensorData.Length);
        Assert.All(prepared.TensorData, static v => Assert.InRange(v, 0.999f, 1.001f));
    }

    [Fact]
    public void DetectorPostprocessor_DecodesComponentsAndMergesCollinearSegments()
    {
        const int pw = 100;
        const int ph = 40;
        var prob = new float[pw * ph];

        // Two collinear horizontal segments on same baseline separated by small gap
        for (var y = 12; y < 18; y++)
        {
            for (var x = 10; x < 35; x++)
            {
                prob[(y * pw) + x] = 0.95f;
            }

            for (var x = 38; x < 65; x++)
            {
                prob[(y * pw) + x] = 0.95f;
            }
        }

        var raw = new DetectorRawOutput
        {
            Probabilities = prob,
            MapWidth = pw,
            MapHeight = ph,
            Stride = 2.0f,
            PreparedInput = new DetectorTensorInput
            {
                TensorData = [],
                Width = pw * 2,
                Height = ph * 2,
                ScaleX = 1.0,
                ScaleY = 1.0,
                ResizeScale = 1.0,
                OriginalWidth = pw * 2,
                OriginalHeight = ph * 2
            },
            InferenceElapsed = TimeSpan.Zero
        };

        var unmerged = DetectorPostprocessor.Decode(raw, threshold: 0.55f, minScore: 0.6f, mergeRatio: 0.0f);
        Assert.Equal(2, unmerged.Count);

        var merged = DetectorPostprocessor.Decode(raw, threshold: 0.55f, minScore: 0.6f, mergeRatio: 0.6f);
        Assert.Single(merged);
        var box = merged[0].ToBoundingBox();
        Assert.True(box.Width > 100);
    }

    [Fact]
    public void RouterPreprocessorAndPolicy_EnforceTilingThresholdsAndFlipVoting()
    {
        var crop = new OcriaPixelBuffer(40, 16, 3, new byte[40 * 16 * 3]);
        var flat = RouterPreprocessor.PrepareSingle(crop);
        Assert.Equal(RouterPreprocessor.LineHeight * RouterPreprocessor.RouterWidth, flat.Length);
        Assert.All(flat, static v => Assert.InRange(v, -1.001f, -0.999f));

        // 3 wide RTL crops voting upside down
        var wideCrops = new[]
        {
            new OcriaPixelBuffer(200, 30, 1, new byte[200 * 30]),
            new OcriaPixelBuffer(200, 30, 1, new byte[200 * 30]),
            new OcriaPixelBuffer(200, 30, 1, new byte[200 * 30])
        };

        var probs = new[]
        {
            new RouterCropProbabilities { GroupProbabilities = [0.02f, 0.01f, 0.95f, 0.02f], FlipProbability = 0.9f },
            new RouterCropProbabilities { GroupProbabilities = [0.02f, 0.01f, 0.95f, 0.02f], FlipProbability = 0.85f },
            new RouterCropProbabilities { GroupProbabilities = [0.96f, 0.01f, 0.02f, 0.01f], FlipProbability = 0.8f }
        };

        var decision = ScriptRoutingPolicy.Select(wideCrops, probs);

        // Dominant group is Rtl (share = (0.95+0.95+0.02)/3 = 0.64 <= 0.65 -> falls back to Latin!)
        Assert.Equal(OcriaScriptGroup.Latin, decision.DominantGroup);
        // First two lines have pMax=0.95 > 0.9 and aspect 200/30=6.67 >= 4.0 -> override to Rtl!
        Assert.Equal(OcriaScriptGroup.Rtl, decision.LineGroups[0]);
        Assert.Equal(OcriaScriptGroup.Rtl, decision.LineGroups[1]);
        Assert.Equal(OcriaScriptGroup.Latin, decision.LineGroups[2]);
        Assert.True(decision.FlipPage180);
    }
}
