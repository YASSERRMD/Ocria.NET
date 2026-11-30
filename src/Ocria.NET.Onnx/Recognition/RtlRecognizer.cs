using Ocria.NET.Models;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Right-to-left (Arabic/Hebrew/Persian) OCRia-nano-1 line recognizer backed by <c>rec_rtl.onnx</c>,
/// <c>rec_rtl.charset.json</c>, and <c>rec_rtl.meta.json</c>.
/// </summary>
public sealed class RtlRecognizer : OcriaLineRecognizer
{
    /// <summary>
    /// Initializes a new <see cref="RtlRecognizer"/> from resolved local artifacts.
    /// </summary>
    /// <param name="artifacts">Resolved local model artifacts.</param>
    /// <param name="sessionFactory">Reusable ONNX session factory.</param>
    public RtlRecognizer(ResolvedModelArtifacts artifacts, OcriaOnnxSessionFactory sessionFactory)
        : base(
            (artifacts ?? throw new ArgumentNullException(nameof(artifacts))).GetRequiredPath(OcriaModelArtifactRole.RecognizerRtl),
            RecognitionCharsetLoader.Load(artifacts, OcriaScriptGroup.Rtl),
            sessionFactory)
    {
    }
}
