// Ported from run-llama/liteparse (crates/liteparse/src/ocr/ocria/rec.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Imaging;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Routing;

/// <summary>
/// Holds per-crop softmax script group probabilities ([Latin, Cjk, Rtl, World]) and upside-down probability emitted by <c>router.onnx</c>.
/// </summary>
public sealed record RouterCropProbabilities
{
    /// <summary>
    /// Gets the four-element softmax probability distribution ordered as [Latin, Cjk, Rtl, World].
    /// </summary>
    public required float[] GroupProbabilities { get; init; }

    /// <summary>
    /// Gets the softmax probability that the crop is upside-down (rotated 180 degrees).
    /// </summary>
    public required float FlipProbability { get; init; }
}

/// <summary>
/// Holds raw probabilities and timing returned by <see cref="OcriaScriptRouter.InferProbabilities"/>.
/// </summary>
public sealed record RouterInferenceOutput
{
    /// <summary>
    /// Gets the per-crop probability outputs in input crop order.
    /// </summary>
    public required IReadOnlyList<RouterCropProbabilities> CropProbabilities { get; init; }

    /// <summary>
    /// Gets the total ONNX inference wall-clock elapsed time across all batches.
    /// </summary>
    public required TimeSpan InferenceElapsed { get; init; }
}

/// <summary>
/// Executes OCRia-nano-1 script routing and orientation voting via a reusable <c>router.onnx</c> ONNX Runtime session.
/// </summary>
public sealed class OcriaScriptRouter : IDisposable
{
    /// <summary>
    /// Maximum crops processed in a single router batch.
    /// </summary>
    public const int MaxBatchSize = 64;

    private readonly InferenceSession _session;

    /// <summary>
    /// Initializes a new <see cref="OcriaScriptRouter"/> from resolved artifacts and an ONNX session factory.
    /// </summary>
    /// <param name="artifacts">Resolved model artifacts containing <c>router.onnx</c>.</param>
    /// <param name="sessionFactory">Reusable ONNX session factory.</param>
    public OcriaScriptRouter(ResolvedModelArtifacts artifacts, OcriaOnnxSessionFactory sessionFactory)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        ArgumentNullException.ThrowIfNull(sessionFactory);

        var modelPath = artifacts.GetRequiredPath(OcriaModelArtifactRole.Router);
        _session = sessionFactory.CreateSession(modelPath);
    }

    /// <summary>
    /// Runs <c>router.onnx</c> over <paramref name="crops"/> and computes page-level script routing and flip voting.
    /// </summary>
    /// <param name="crops">Line crops to route.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The computed <see cref="PageRoutingDecision"/>.</returns>
    public PageRoutingDecision Route(
        IReadOnlyList<OcriaPixelBuffer> crops,
        CancellationToken cancellationToken = default)
    {
        var raw = InferProbabilities(crops, cancellationToken);
        return ScriptRoutingPolicy.Select(crops, raw.CropProbabilities, raw.InferenceElapsed);
    }

    /// <summary>
    /// Runs <c>router.onnx</c> over <paramref name="crops"/> in batches up to <see cref="MaxBatchSize"/>.
    /// </summary>
    /// <param name="crops">Line crops to classify.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Per-crop probabilities and elapsed ONNX inference time.</returns>
    public RouterInferenceOutput InferProbabilities(
        IReadOnlyList<OcriaPixelBuffer> crops,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(crops);

        if (crops.Count == 0)
        {
            return new RouterInferenceOutput
            {
                CropProbabilities = [],
                InferenceElapsed = TimeSpan.Zero
            };
        }

        var output = new List<RouterCropProbabilities>(crops.Count);
        var totalTicks = 0L;

        for (var offset = 0; offset < crops.Count; offset += MaxBatchSize)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var count = Math.Min(MaxBatchSize, crops.Count - offset);
            var batchCrops = new OcriaPixelBuffer[count];
            for (var i = 0; i < count; i++)
            {
                batchCrops[i] = crops[offset + i];
            }

            var batchData = RouterPreprocessor.PrepareBatch(batchCrops);
            var tensor = new DenseTensor<float>(
                batchData,
                [count, 1, RouterPreprocessor.LineHeight, RouterPreprocessor.RouterWidth]);

            var inputs = new List<NamedOnnxValue>(1)
            {
                NamedOnnxValue.CreateFromTensor("x", tensor)
            };

            var sw = Stopwatch.StartNew();
            using var results = _session.Run(inputs, ["group", "flip"]);
            sw.Stop();
            totalTicks += sw.ElapsedTicks;

            var groupValues = results[0].AsTensor<float>().ToArray();
            var flipValues = results[1].AsTensor<float>().ToArray();

            for (var j = 0; j < count; j++)
            {
                var gProbs = Softmax4(
                    groupValues[j * 4],
                    groupValues[(j * 4) + 1],
                    groupValues[(j * 4) + 2],
                    groupValues[(j * 4) + 3]);
                var flipProb = Softmax2Second(flipValues[j * 2], flipValues[(j * 2) + 1]);

                output.Add(new RouterCropProbabilities
                {
                    GroupProbabilities = gProbs,
                    FlipProbability = flipProb
                });
            }
        }

        return new RouterInferenceOutput
        {
            CropProbabilities = output,
            InferenceElapsed = TimeSpan.FromTicks((long)(totalTicks * (double)TimeSpan.TicksPerSecond / Stopwatch.Frequency))
        };
    }

    /// <inheritdoc />
    public void Dispose() => _session.Dispose();

    internal static float[] Softmax4(float a, float b, float c, float d)
    {
        var max = MathF.Max(MathF.Max(a, b), MathF.Max(c, d));
        var ea = MathF.Exp(a - max);
        var eb = MathF.Exp(b - max);
        var ec = MathF.Exp(c - max);
        var ed = MathF.Exp(d - max);
        var sum = ea + eb + ec + ed;
        return [ea / sum, eb / sum, ec / sum, ed / sum];
    }

    internal static float Softmax2Second(float a, float b)
    {
        var max = MathF.Max(a, b);
        var ea = MathF.Exp(a - max);
        var eb = MathF.Exp(b - max);
        return eb / (ea + eb);
    }
}
