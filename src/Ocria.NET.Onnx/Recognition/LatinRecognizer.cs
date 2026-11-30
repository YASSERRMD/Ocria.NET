using Ocria.NET.Models;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Latin-script OCRia-nano-1 line recognizer backed by <c>rec_latin.onnx</c> and <c>rec_latin.charset.json</c>.
/// </summary>
public sealed class LatinRecognizer : OcriaLineRecognizer
{
    /// <summary>
    /// Initializes a new <see cref="LatinRecognizer"/> from resolved local artifacts.
    /// </summary>
    /// <param name="artifacts">Resolved local model artifacts.</param>
    /// <param name="sessionFactory">Reusable ONNX session factory.</param>
    public LatinRecognizer(ResolvedModelArtifacts artifacts, OcriaOnnxSessionFactory sessionFactory)
        : base(
            (artifacts ?? throw new ArgumentNullException(nameof(artifacts))).GetRequiredPath(OcriaModelArtifactRole.RecognizerLatin),
            RecognitionCharsetLoader.Load(artifacts, OcriaScriptGroup.Latin),
            sessionFactory)
    {
    }
}
