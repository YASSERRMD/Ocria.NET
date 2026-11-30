// Ported from run-llama/liteparse (crates/liteparse/src/ocr/ocria/rec.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using Ocria.NET.Onnx.Imaging;

namespace Ocria.NET.Onnx.Routing;

/// <summary>
/// Maps raw <c>router.onnx</c> per-crop probabilities into page-level script assignments and upside-down page votes.
/// </summary>
public static class ScriptRoutingPolicy
{
    /// <summary>
    /// Minimum probability required for an individual wide crop to override the page's dominant script group.
    /// </summary>
    public const float LineOverrideThreshold = 0.9f;

    /// <summary>
    /// Minimum width-to-height aspect ratio required for a line crop to override the page's dominant script group.
    /// </summary>
    public const double MinOverrideAspectRatio = 4.0;

    /// <summary>
    /// Minimum number of line crops required before a page can be voted upside down.
    /// </summary>
    public const int FlipMinimumLines = 3;

    /// <summary>
    /// Minimum width-weighted flip vote ratio required to rotate a page 180 degrees.
    /// </summary>
    public const double FlipVoteThreshold = 0.7;

    /// <summary>
    /// Minimum width-weighted page share required for a non-Latin group to become the page's dominant group.
    /// </summary>
    public const double NonLatinDominantShareThreshold = 0.65;

    /// <summary>
    /// Computes per-line script group assignments and page flip decision from raw crop probabilities and crop dimensions.
    /// </summary>
    /// <param name="crops">Cropped line images.</param>
    /// <param name="probabilities">Per-crop probabilities from <c>router.onnx</c>.</param>
    /// <param name="inferenceElapsed">Optional elapsed ONNX inference time.</param>
    /// <returns>The <see cref="PageRoutingDecision"/>.</returns>
    public static PageRoutingDecision Select(
        IReadOnlyList<OcriaPixelBuffer> crops,
        IReadOnlyList<RouterCropProbabilities> probabilities,
        TimeSpan inferenceElapsed = default)
    {
        ArgumentNullException.ThrowIfNull(crops);
        ArgumentNullException.ThrowIfNull(probabilities);

        if (crops.Count != probabilities.Count)
        {
            throw new ArgumentException("Crop count must match probability count.", nameof(probabilities));
        }

        if (crops.Count == 0)
        {
            return new PageRoutingDecision
            {
                LineGroups = [],
                DominantGroup = OcriaScriptGroup.Latin,
                FlipPage180 = false,
                GroupShares = [0.0, 0.0, 0.0, 0.0],
                InferenceElapsed = inferenceElapsed
            };
        }

        var wSum = 0.0;
        var share = new double[4];
        var flipVote = 0.0;

        for (var i = 0; i < crops.Count; i++)
        {
            double w = crops[i].Width;
            wSum += w;
            var gp = probabilities[i].GroupProbabilities;
            for (var k = 0; k < 4; k++)
            {
                share[k] += gp[k] * w;
            }

            flipVote += probabilities[i].FlipProbability * w;
        }

        if (wSum > 0.0)
        {
            for (var k = 0; k < 4; k++)
            {
                share[k] /= wSum;
            }
        }

        var domIndex = ArgMax(share);
        if (domIndex != 0 && share[domIndex] <= NonLatinDominantShareThreshold)
        {
            domIndex = 0;
        }

        var lineGroups = new OcriaScriptGroup[crops.Count];
        for (var i = 0; i < crops.Count; i++)
        {
            var gp = probabilities[i].GroupProbabilities;
            var own = ArgMax(gp);
            var pMax = gp[own];
            var crop = crops[i];
            var selected = own != domIndex &&
                           pMax > LineOverrideThreshold &&
                           crop.Width >= MinOverrideAspectRatio * crop.Height
                ? own
                : domIndex;
            lineGroups[i] = (OcriaScriptGroup)selected;
        }

        var flip = crops.Count >= FlipMinimumLines && flipVote > FlipVoteThreshold * wSum;

        return new PageRoutingDecision
        {
            LineGroups = lineGroups,
            DominantGroup = (OcriaScriptGroup)domIndex,
            FlipPage180 = flip,
            GroupShares = share,
            InferenceElapsed = inferenceElapsed
        };
    }

    /// <summary>
    /// Converts an <see cref="OcriaScriptGroup"/> to its canonical string label for <see cref="TextItem.Script"/>.
    /// </summary>
    /// <param name="group">Script group enum value.</param>
    /// <returns>Canonical script name.</returns>
    public static string ToScriptLabel(OcriaScriptGroup group) => group switch
    {
        OcriaScriptGroup.Latin => "latin",
        OcriaScriptGroup.Cjk => "cjk",
        OcriaScriptGroup.Rtl => "rtl",
        OcriaScriptGroup.World => "world",
        _ => "unknown"
    };

    private static int ArgMax(double[] values)
    {
        var best = 0;
        for (var i = 1; i < values.Length; i++)
        {
            if (values[i] > values[best])
            {
                best = i;
            }
        }

        return best;
    }

    private static int ArgMax(float[] values)
    {
        var best = 0;
        for (var i = 1; i < values.Length; i++)
        {
            if (values[i] > values[best])
            {
                best = i;
            }
        }

        return best;
    }
}
