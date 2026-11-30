using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Layout;

/// <summary>
/// Holds raw logits returned by <c>tablenet.onnx</c> for a page of <see cref="UnitCount"/> text units.
/// </summary>
public sealed record TableNetRawLogits
{
    /// <summary>
    /// Gets the number of input text units (<c>N</c>).
    /// </summary>
    public required int UnitCount { get; init; }

    /// <summary>
    /// Gets node logits of shape <c>[N, 2]</c> (<c>[in_table, is_header]</c> per unit).
    /// </summary>
    public required float[] NodeLogits { get; init; }

    /// <summary>
    /// Gets the number of pairwise heads (<c>P</c>, typically 4 or 5: same_table, same_row, same_col, same_cell, optional same_block).
    /// </summary>
    public required int PairHeadCount { get; init; }

    /// <summary>
    /// Gets pairwise logits of shape <c>[P, N, N]</c>.
    /// </summary>
    public required float[] PairLogits { get; init; }

    /// <summary>
    /// Gets the number of layout block classes (<c>C</c>, 13 for OCRia-nano-1 v1.0.0).
    /// </summary>
    public required int ClassCount { get; init; }

    /// <summary>
    /// Gets layout class logits of shape <c>[N, C]</c>.
    /// </summary>
    public required float[] ClassLogits { get; init; }

    /// <summary>
    /// Gets the wall-clock ONNX inference elapsed duration.
    /// </summary>
    public required TimeSpan InferenceElapsed { get; init; }
}

/// <summary>
/// Executes OCRia-nano-1 table structure and layout analysis via a reusable <c>tablenet.onnx</c> session.
/// </summary>
public sealed class OcriaTableLayoutModel : IDisposable
{
    private readonly InferenceSession _session;

    /// <summary>
    /// Initializes a new <see cref="OcriaTableLayoutModel"/> and inspects the embedded ONNX metadata contract.
    /// </summary>
    /// <param name="artifacts">Resolved local model artifacts containing <c>tablenet.onnx</c>.</param>
    /// <param name="sessionFactory">Reusable ONNX session factory.</param>
    public OcriaTableLayoutModel(ResolvedModelArtifacts artifacts, OcriaOnnxSessionFactory sessionFactory)
    {
        ArgumentNullException.ThrowIfNull(artifacts);
        ArgumentNullException.ThrowIfNull(sessionFactory);

        var modelPath = artifacts.GetRequiredPath(OcriaModelArtifactRole.TableLayoutOnnx);
        _session = sessionFactory.CreateSession(modelPath);
        Contract = TableNetModelContract.Inspect(_session);
    }

    /// <summary>
    /// Gets the verified model contract inspected from <c>tablenet.onnx</c>.
    /// </summary>
    public TableNetModelContract Contract { get; }

    /// <summary>
    /// Runs <c>tablenet.onnx</c> on prepared page tensors and returns raw node, pair, and layout class logits.
    /// </summary>
    /// <param name="inputs">Prepared <see cref="TableNetTensorInputs"/>.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The raw <see cref="TableNetRawLogits"/>.</returns>
    public TableNetRawLogits Infer(TableNetTensorInputs inputs, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        cancellationToken.ThrowIfCancellationRequested();

        var n = inputs.UnitCount;
        var fd = Contract.FeatureDimension;
        const int side = TableNetModelContract.CanvasSide;

        var onnxInputs = new List<NamedOnnxValue>(6)
        {
            NamedOnnxValue.CreateFromTensor("feats", new DenseTensor<float>(inputs.Feats, [1, n, fd])),
            NamedOnnxValue.CreateFromTensor("mask", new DenseTensor<bool>(inputs.Mask, [1, n])),
            NamedOnnxValue.CreateFromTensor("pairf", new DenseTensor<float>(inputs.PairFeatures, [1, n, n, 2])),
            NamedOnnxValue.CreateFromTensor("image", new DenseTensor<float>(inputs.ImageCanvas, [1, 1, side, side])),
            NamedOnnxValue.CreateFromTensor("boxes", new DenseTensor<float>(inputs.CanvasBoxes, [1, n, 4])),
            NamedOnnxValue.CreateFromTensor("valid", new DenseTensor<float>(inputs.ValidExtent, [1, 2]))
        };

        var sw = Stopwatch.StartNew();
        using var results = _session.Run(onnxInputs, ["node", "pair", "cls"]);
        sw.Stop();

        var nodeTensor = results[0].AsTensor<float>();
        var pairTensor = results[1].AsTensor<float>();
        var clsTensor = results[2].AsTensor<float>();

        var pairDims = pairTensor.Dimensions;
        var clsDims = clsTensor.Dimensions;

        var pairHeadCount = pairDims.Length >= 4 ? pairDims[1] : 4;
        var classCount = clsDims.Length >= 3 ? clsDims[2] : Contract.LayoutClassCount;

        return new TableNetRawLogits
        {
            UnitCount = n,
            NodeLogits = nodeTensor.ToArray(),
            PairHeadCount = pairHeadCount,
            PairLogits = pairTensor.ToArray(),
            ClassCount = classCount,
            ClassLogits = clsTensor.ToArray(),
            InferenceElapsed = sw.Elapsed
        };
    }

    /// <inheritdoc />
    public void Dispose() => _session.Dispose();
}
