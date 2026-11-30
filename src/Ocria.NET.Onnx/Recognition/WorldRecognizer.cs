using Ocria.NET.Models;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Routing;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Multilingual world-script OCRia-nano-1 line recognizer backed by <c>rec_world.onnx</c> and <c>rec_world.charset.json</c>.
/// </summary>
public sealed class WorldRecognizer : OcriaLineRecognizer
{
    /// <summary>
    /// Initializes a new <see cref="WorldRecognizer"/> from resolved local artifacts.
    /// </summary>
    /// <param name="artifacts">Resolved local model artifacts.</param>
    /// <param name="sessionFactory">Reusable ONNX session factory.</param>
    public WorldRecognizer(ResolvedModelArtifacts artifacts, OcriaOnnxSessionFactory sessionFactory)
        : base(
            (artifacts ?? throw new ArgumentNullException(nameof(artifacts))).GetRequiredPath(OcriaModelArtifactRole.RecognizerWorld),
            RecognitionCharsetLoader.Load(artifacts, OcriaScriptGroup.World),
            sessionFactory)
    {
    }
}
