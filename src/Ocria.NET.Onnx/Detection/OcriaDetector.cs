using System.Diagnostics;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Imaging;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Detection;

/// <summary>
/// Holds raw segmentation probability map output from <c>det.onnx</c>.
/// </summary>
public sealed record DetectorRawOutput
{
    /// <summary>
    /// Gets the flattened segmentation probabilities of length <c>MapWidth * MapHeight</c>.
    /// </summary>
    public required float[] Probabilities { get; init; }

    /// <summary>
    /// Gets the width of the probability map.
    /// </summary>
    public required int MapWidth { get; init; }

    /// <summary>
    /// Gets the height of the probability map.
    /// </summary>
    public required int MapHeight { get; init; }

    /// <summary>
    /// Gets the input-to-probability-map stride (<c>InputHeight / MapHeight</c>).
    /// </summary>
    public required float Stride { get; init; }

    /// <summary>
    /// Gets the prepared tensor metadata used to produce this map.
    /// </summary>
    public required DetectorTensorInput PreparedInput { get; init; }

    /// <summary>
    /// Gets the wall-clock duration of the ONNX inference step.
    /// </summary>
    public required TimeSpan InferenceElapsed { get; init; }
}

/// <summary>
/// Executes OCRia-nano-1 text-line detection via a reusable <c>det.onnx</c> ONNX Runtime session.
/// </summary>
public sealed class OcriaDetector : IDisposable
{
    /// <summary>
    /// Default probability threshold when <c>det.meta.json</c> is absent.
    /// </summary>
    public const float DefaultThreshold = 0.5f;

    /// <summary>
    /// Default minimum mean component score.
    /// </summary>
    public const float DefaultMinScore = 0.6f;

    /// <summary>
    /// Default collinear box merge threshold in line heights.
    /// </summary>
    public const float DefaultMergeRatio = 0.6f;

    private readonly InferenceSession _session;
    private readonly bool _ownsSession;

    /// <summary>
    /// Initializes a new <see cref="OcriaDetector"/> from resolved local artifacts and an ONNX session factory.
    /// </summary>
    /// <param name="artifacts">Resolved model artifacts containing <c>det.onnx</c> and optional <c>det.meta.json</c>.</param>
    /// <param name="sessionFactory">Reusable ONNX session factory.</param>
    /// <param name="longSide">Maximum long-side dimension for detection passes.</param>
    public OcriaDetector(
        ResolvedModelArtifacts artifacts,
        OcriaOnnxSessionFactory sessionFactory,
        int longSide = DetectorPreprocessor.DefaultLongSide)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        ArgumentNullException.ThrowIfNull(sessionFactory);

        var modelPath = artifacts.GetRequiredPath(OcriaModelArtifactRole.Detector);
        _session = sessionFactory.CreateSession(modelPath);
        _ownsSession = true;

        var (metaThresh, metaMerge) = LoadDetectorMetadata(artifacts);
        LongSide = longSide;
        Threshold = metaThresh ?? DefaultThreshold;
        MinScore = DefaultMinScore;
        MergeRatio = metaMerge ?? DefaultMergeRatio;
    }

    /// <summary>
    /// Gets the configured maximum detection long side in pixels.
    /// </summary>
    public int LongSide { get; }

    /// <summary>
    /// Gets the segmentation probability threshold (0.55 for OCRia-nano-1 v1.0.0).
    /// </summary>
    public float Threshold { get; }

    /// <summary>
    /// Gets the minimum mean probability score required to accept a connected component.
    /// </summary>
    public float MinScore { get; }

    /// <summary>
    /// Gets the collinear box merge gap multiplier in line heights.
    /// </summary>
    public float MergeRatio { get; }

    /// <summary>
    /// Runs <c>det.onnx</c> inference and decodes detected text-line quadrilaterals in original image pixel coordinates.
    /// </summary>
    /// <param name="image">Input 3-channel RGB image.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The ordered list of detected <see cref="TextQuad"/> instances.</returns>
    public IReadOnlyList<TextQuad> Detect(OcriaPixelBuffer image, CancellationToken cancellationToken = default)
    {
        var raw = InferRaw(image, cancellationToken: cancellationToken);
        return DetectorPostprocessor.Decode(raw, Threshold, MinScore, MergeRatio);
    }

    /// <summary>
    /// Runs <c>det.onnx</c> on <paramref name="image"/> and returns the raw segmentation probability map.
    /// </summary>
    /// <param name="image">Input 3-channel RGB image.</param>
    /// <param name="longSideOverride">Optional long-side override for adaptive passes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The raw detector probability map and timing metadata.</returns>
    public DetectorRawOutput InferRaw(
        OcriaPixelBuffer image,
        int? longSideOverride = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var prepared = DetectorPreprocessor.Prepare(image, longSideOverride ?? LongSide);
        var inputTensor = new DenseTensor<float>(
            prepared.TensorData,
            [1, 3, prepared.Height, prepared.Width]);

        var inputs = new List<NamedOnnxValue>(1)
        {
            NamedOnnxValue.CreateFromTensor("x", inputTensor)
        };

        var sw = Stopwatch.StartNew();
        using var results = _session.Run(inputs, ["prob"]);
        sw.Stop();

        var probTensor = results[0].AsTensor<float>();
        var dims = probTensor.Dimensions;
        if (dims.Length != 4 || dims[0] != 1 || dims[1] != 1)
        {
            throw new OcriaException(
                OcriaErrorCode.InferenceFailed,
                $"Unexpected detector output tensor rank/shape ({dims.Length} dims).");
        }

        var mapHeight = dims[2];
        var mapWidth = dims[3];
        var probData = probTensor is DenseTensor<float> dense
            ? dense.Buffer.ToArray()
            : probTensor.ToArray();

        return new DetectorRawOutput
        {
            Probabilities = probData,
            MapWidth = mapWidth,
            MapHeight = mapHeight,
            Stride = (float)prepared.Height / Math.Max(1, mapHeight),
            PreparedInput = prepared,
            InferenceElapsed = sw.Elapsed
        };
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_ownsSession)
        {
            _session.Dispose();
        }
    }

    private static (float? Thresh, float? Merge) LoadDetectorMetadata(ResolvedModelArtifacts artifacts)
    {
        if (!artifacts.ArtifactPaths.TryGetValue(OcriaModelArtifactRole.DetectorMetadata, out var metaPath) ||
            !File.Exists(metaPath))
        {
            return (null, null);
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(metaPath));
            float? thresh = doc.RootElement.TryGetProperty("thresh", out var tProp) && tProp.ValueKind == JsonValueKind.Number
                ? tProp.GetSingle()
                : null;
            float? merge = doc.RootElement.TryGetProperty("merge", out var mProp) && mProp.ValueKind == JsonValueKind.Number
                ? mProp.GetSingle()
                : null;
            return (thresh, merge);
        }
        catch (JsonException ex)
        {
            throw new OcriaIncompatibleManifestException("Failed to parse det.meta.json metadata.", manifestVersion: null, ex);
        }
    }
}
