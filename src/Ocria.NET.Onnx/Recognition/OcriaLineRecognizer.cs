// Ported from run-llama/liteparse (crates/liteparse/src/ocr/ocria/rec.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using System.Diagnostics;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Ocria.NET.Onnx.Imaging;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Holds raw per-timestep CTC outputs emitted by an OCRia-nano-1 recognizer for a single line crop.
/// </summary>
public sealed record RawLineSequence
{
    /// <summary>
    /// Gets the raw CTC token IDs for the valid timesteps of this line (0 = blank, id &gt;= 1 maps to charset[id - 1]).
    /// </summary>
    public required long[] TokenIds { get; init; }

    /// <summary>
    /// Gets the raw per-timestep confidence probabilities aligned with <see cref="TokenIds"/>.
    /// </summary>
    public required float[] StepConfidences { get; init; }

    /// <summary>
    /// Gets the resized line width in pixels prior to batch right-padding.
    /// </summary>
    public required int ResizedWidth { get; init; }

    /// <summary>
    /// Gets the probed input-pixels-per-timestep stride (4 or 8).
    /// </summary>
    public required int TimestepStride { get; init; }
}

/// <summary>
/// Reusable ONNX Runtime CTC line recognizer implementing width-sorted batching and 128-pixel bucket padding.
/// </summary>
public class OcriaLineRecognizer : IDisposable
{
    /// <summary>
    /// Recognizer input height (32 pixels).
    /// </summary>
    public const int InputHeight = RouterPreprocessor.LineHeight;

    /// <summary>
    /// Minimum resized line width in pixels.
    /// </summary>
    public const int MinWidth = 8;

    /// <summary>
    /// Maximum resized line width in pixels.
    /// </summary>
    public const int MaxWidth = 1280;

    /// <summary>
    /// Width padding bucket granularity in pixels.
    /// </summary>
    public const int WidthBucket = 128;

    /// <summary>
    /// Maximum number of lines executed per recognizer batch.
    /// </summary>
    public const int MaxBatchSize = 32;

    private readonly InferenceSession _session;

    /// <summary>
    /// Initializes a new <see cref="OcriaLineRecognizer"/> and probes its output timestep stride.
    /// </summary>
    /// <param name="modelPath">Path to a verified recognizer <c>.onnx</c> model.</param>
    /// <param name="charset">Loaded character vocabulary and RTL metadata.</param>
    /// <param name="sessionFactory">Reusable ONNX session factory.</param>
    public OcriaLineRecognizer(
        string modelPath,
        RecognitionCharset charset,
        OcriaOnnxSessionFactory sessionFactory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        ArgumentNullException.ThrowIfNull(charset);
        ArgumentNullException.ThrowIfNull(sessionFactory);

        Charset = charset;
        _session = sessionFactory.CreateSession(modelPath);
        TimestepStride = ProbeStride(_session);
    }

    /// <summary>
    /// Gets the character vocabulary and RTL ordering metadata for this recognizer.
    /// </summary>
    public RecognitionCharset Charset { get; }

    /// <summary>
    /// Gets the probed input-pixels-per-output-timestep stride (4 or 8).
    /// </summary>
    public int TimestepStride { get; }

    /// <summary>
    /// Runs batched ONNX inference and CTC decoding for all provided line crops.
    /// </summary>
    /// <param name="crops">Cropped line images.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Decoded line readings in input crop order and total ONNX inference elapsed time.</returns>
    public (IReadOnlyList<DecodedLineReading> Readings, TimeSpan InferenceElapsed) Recognize(
        IReadOnlyList<OcriaPixelBuffer> crops,
        CancellationToken cancellationToken = default)
    {
        var (sequences, elapsed) = InferRawSequences(crops, cancellationToken);
        var decoded = new DecodedLineReading[sequences.Count];
        for (var i = 0; i < sequences.Count; i++)
        {
            decoded[i] = CtcSequenceDecoder.Decode(sequences[i], Charset);
        }

        return (decoded, elapsed);
    }

    /// <summary>
    /// Runs width-sorted batched ONNX inference on <paramref name="crops"/> and returns raw CTC sequences in original crop order.
    /// </summary>
    /// <param name="crops">Cropped line images.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Raw CTC sequences aligned 1:1 with <paramref name="crops"/> and total ONNX inference time.</returns>
    public (IReadOnlyList<RawLineSequence> Sequences, TimeSpan InferenceElapsed) InferRawSequences(
        IReadOnlyList<OcriaPixelBuffer> crops,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(crops);
        if (crops.Count == 0)
        {
            return ([], TimeSpan.Zero);
        }

        var resized = new OcriaPixelBuffer[crops.Count];
        var order = new int[crops.Count];
        for (var i = 0; i < crops.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            resized[i] = RouterPreprocessor.ResizeLineToHeight32(crops[i], MinWidth, MaxWidth);
            order[i] = i;
        }

        Array.Sort(order, (a, b) => resized[a].Width.CompareTo(resized[b].Width));

        var results = new RawLineSequence[crops.Count];
        var totalTicks = 0L;

        for (var offset = 0; offset < order.Length; offset += MaxBatchSize)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var batchCount = Math.Min(MaxBatchSize, order.Length - offset);
            var maxW = 1;
            for (var j = 0; j < batchCount; j++)
            {
                var w = resized[order[offset + j]].Width;
                if (w > maxW)
                {
                    maxW = w;
                }
            }

            var paddedW = ((maxW + WidthBucket - 1) / WidthBucket) * WidthBucket;
            var tensorData = new float[batchCount * InputHeight * paddedW];
            Array.Fill(tensorData, 1.0f);

            for (var j = 0; j < batchCount; j++)
            {
                var line = resized[order[offset + j]];
                var src = line.Data;
                var lw = line.Width;
                for (var y = 0; y < InputHeight; y++)
                {
                    var srcRow = y * lw;
                    var dstRow = (((j * InputHeight) + y) * paddedW);
                    for (var x = 0; x < lw; x++)
                    {
                        tensorData[dstRow + x] = (float)((src[srcRow + x] / 127.5) - 1.0);
                    }
                }
            }

            var inputTensor = new DenseTensor<float>(tensorData, [batchCount, 1, InputHeight, paddedW]);
            var inputs = new List<NamedOnnxValue>(1)
            {
                NamedOnnxValue.CreateFromTensor("x", inputTensor)
            };

            var sw = Stopwatch.StartNew();
            using var outputs = _session.Run(inputs, ["ids", "conf"]);
            sw.Stop();
            totalTicks += sw.ElapsedTicks;

            var idsTensor = outputs[0].AsTensor<long>();
            var confTensor = outputs[1].AsTensor<float>();
            var tAll = idsTensor.Dimensions[1];
            var idsArray = idsTensor.ToArray();
            var confArray = confTensor.ToArray();

            for (var j = 0; j < batchCount; j++)
            {
                var origIndex = order[offset + j];
                var lineW = resized[origIndex].Width;
                var validT = Math.Min(lineW / TimestepStride, tAll);

                var lineIds = new long[validT];
                var lineConfs = new float[validT];
                Array.Copy(idsArray, j * tAll, lineIds, 0, validT);
                Array.Copy(confArray, j * tAll, lineConfs, 0, validT);

                results[origIndex] = new RawLineSequence
                {
                    TokenIds = lineIds,
                    StepConfidences = lineConfs,
                    ResizedWidth = lineW,
                    TimestepStride = TimestepStride
                };
            }
        }

        var elapsed = TimeSpan.FromTicks((long)(totalTicks * (double)TimeSpan.TicksPerSecond / Stopwatch.Frequency));
        return (results, elapsed);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Releases managed ONNX session resources.
    /// </summary>
    /// <param name="disposing">True when called from <see cref="Dispose()"/>.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (disposing)
        {
            _session.Dispose();
        }
    }

    private static int ProbeStride(InferenceSession session)
    {
        const int probeWidth = 64;
        var probeData = new float[InputHeight * probeWidth];
        Array.Fill(probeData, 1.0f);

        var tensor = new DenseTensor<float>(probeData, [1, 1, InputHeight, probeWidth]);
        var inputs = new List<NamedOnnxValue>(1) { NamedOnnxValue.CreateFromTensor("x", tensor) };
        using var outputs = session.Run(inputs, ["ids"]);
        var steps = outputs[0].AsTensor<long>().Dimensions[1];
        return probeWidth / Math.Max(1, steps);
    }
}
