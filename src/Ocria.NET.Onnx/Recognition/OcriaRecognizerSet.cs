using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Owns and disposes the four reusable OCRia-nano-1 script recognizers (Latin, CJK, RTL, World).
/// </summary>
public sealed class OcriaRecognizerSet : IDisposable
{
    private readonly ResolvedModelArtifacts _artifacts;
    private readonly OcriaOnnxSessionFactory _sessionFactory;
    private readonly Dictionary<OcriaScriptGroup, OcriaLineRecognizer> _recognizers = new(4);
    private readonly object _gate = new();
    private bool _disposed;

    /// <summary>
    /// Initializes a new <see cref="OcriaRecognizerSet"/> bound to verified local artifacts.
    /// </summary>
    /// <param name="artifacts">Resolved local model artifacts.</param>
    /// <param name="sessionFactory">Reusable ONNX session factory.</param>
    public OcriaRecognizerSet(ResolvedModelArtifacts artifacts, OcriaOnnxSessionFactory sessionFactory)
    {
        _artifacts = artifacts ?? throw new ArgumentNullException(nameof(artifacts));
        _sessionFactory = sessionFactory ?? throw new ArgumentNullException(nameof(sessionFactory));
    }

    /// <summary>
    /// Returns the reusable <see cref="OcriaLineRecognizer"/> for <paramref name="group"/>, initializing it on first use.
    /// </summary>
    /// <param name="group">Target script group.</param>
    /// <returns>The initialized recognizer instance.</returns>
    public OcriaLineRecognizer GetRecognizer(OcriaScriptGroup group)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_recognizers.TryGetValue(group, out var existing))
            {
                return existing;
            }

            OcriaLineRecognizer created = group switch
            {
                OcriaScriptGroup.Latin => new LatinRecognizer(_artifacts, _sessionFactory),
                OcriaScriptGroup.Cjk => new CjkRecognizer(_artifacts, _sessionFactory),
                OcriaScriptGroup.Rtl => new RtlRecognizer(_artifacts, _sessionFactory),
                OcriaScriptGroup.World => new WorldRecognizer(_artifacts, _sessionFactory),
                _ => throw new ArgumentOutOfRangeException(nameof(group), group, "Unsupported script group.")
            };

            _recognizers[group] = created;
            return created;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            foreach (var rec in _recognizers.Values)
            {
                rec.Dispose();
            }

            _recognizers.Clear();
        }
    }
}
