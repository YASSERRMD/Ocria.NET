using Microsoft.ML.OnnxRuntime;

namespace Ocria.NET.Onnx.Runtime;

/// <summary>
/// Creates reusable, deterministic CPU <see cref="InferenceSession"/> instances configured from <see cref="OcriaRuntimeOptions"/>.
/// </summary>
public sealed class OcriaOnnxSessionFactory
{
    private readonly OcriaRuntimeOptions _options;

    /// <summary>
    /// Initializes a new <see cref="OcriaOnnxSessionFactory"/>.
    /// </summary>
    /// <param name="options">Validated runtime options.</param>
    public OcriaOnnxSessionFactory(OcriaRuntimeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        _options = options;

        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ORT_DISABLE_TELEMETRY")))
        {
            Environment.SetEnvironmentVariable("ORT_DISABLE_TELEMETRY", "1");
        }
    }

    /// <summary>
    /// Gets the ONNX Runtime managed assembly version string for provenance reporting.
    /// </summary>
    public static string RuntimeVersion =>
        typeof(InferenceSession).Assembly.GetName().Version?.ToString() ?? "unknown";

    /// <summary>
    /// Creates a reusable <see cref="InferenceSession"/> from a local ONNX model file path.
    /// </summary>
    /// <param name="modelPath">Path to a verified local <c>.onnx</c> model file.</param>
    /// <returns>An initialized <see cref="InferenceSession"/> owned by the caller.</returns>
    public InferenceSession CreateSession(string modelPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);

        if (!File.Exists(modelPath))
        {
            throw new OcriaMissingArtifactException(
                $"ONNX model file '{Path.GetFileName(modelPath)}' was not found.",
                Path.GetFileName(modelPath));
        }

        using var sessionOptions = CreateSessionOptions();
        try
        {
            return new InferenceSession(modelPath, sessionOptions);
        }
        catch (Exception ex) when (ex is not OcriaException)
        {
            throw new OcriaException(
                OcriaErrorCode.InferenceFailed,
                $"Failed to initialize ONNX Runtime session for '{Path.GetFileName(modelPath)}'.",
                ex);
        }
    }

    /// <summary>
    /// Builds deterministic CPU <see cref="SessionOptions"/> reflecting the configured thread bounds.
    /// </summary>
    /// <returns>A new <see cref="SessionOptions"/> instance.</returns>
    public SessionOptions CreateSessionOptions()
    {
        var sessionOptions = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            EnableCpuMemArena = true,
            EnableMemoryPattern = true,
            LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_ERROR
        };

        var intraThreads = _options.IntraOpNumThreads ?? Math.Clamp(Environment.ProcessorCount, 1, 4);
        var interThreads = _options.InterOpNumThreads ?? 1;

        sessionOptions.IntraOpNumThreads = intraThreads;
        sessionOptions.InterOpNumThreads = interThreads;

        if (_options.DeterministicCpuExecution)
        {
            sessionOptions.AddSessionConfigEntry("session.intra_op.allow_spinning", "0");
            sessionOptions.AddSessionConfigEntry("session.inter_op.allow_spinning", "0");
        }

        return sessionOptions;
    }
}
