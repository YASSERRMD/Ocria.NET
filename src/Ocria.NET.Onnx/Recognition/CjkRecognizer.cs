using Ocria.NET.Models;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// CJK-script OCRia-nano-1 line recognizer backed by <c>rec_cjk.onnx</c> and <c>rec_cjk.charset.json</c>.
/// </summary>
public sealed class CjkRecognizer : OcriaLineRecognizer
{
    /// <summary>
    /// Initializes a new <see cref="CjkRecognizer"/> from resolved local artifacts.
    /// </summary>
    /// <param name="artifacts">Resolved local model artifacts.</param>
    /// <param name="sessionFactory">Reusable ONNX session factory.</param>
    public CjkRecognizer(ResolvedModelArtifacts artifacts, OcriaOnnxSessionFactory sessionFactory)
        : base(
            (artifacts ?? throw new ArgumentNullException(nameof(artifacts))).GetRequiredPath(OcriaModelArtifactRole.RecognizerCjk),
            RecognitionCharsetLoader.Load(artifacts, OcriaScriptGroup.Cjk),
            sessionFactory)
    {
    }
}
