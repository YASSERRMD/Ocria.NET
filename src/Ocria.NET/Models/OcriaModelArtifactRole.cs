namespace Ocria.NET.Models;

/// <summary>
/// Identifies the functional role of an artifact within an OCRia-nano-1 model bundle.
/// </summary>
public enum OcriaModelArtifactRole
{
    /// <summary>
    /// Model configuration metadata JSON (<c>config.json</c>).
    /// </summary>
    Config = 0,

    /// <summary>
    /// Text-line detector ONNX model (<c>det.onnx</c>).
    /// </summary>
    Detector = 1,

    /// <summary>
    /// Detector threshold metadata JSON (<c>det.meta.json</c>).
    /// </summary>
    DetectorMetadata = 2,

    /// <summary>
    /// Script group and page-flip router ONNX model (<c>router.onnx</c>).
    /// </summary>
    Router = 3,

    /// <summary>
    /// Latin script line recognizer ONNX model (<c>rec_latin.onnx</c>).
    /// </summary>
    RecognizerLatin = 4,

    /// <summary>
    /// Latin recognizer character dictionary (<c>rec_latin.charset.json</c>).
    /// </summary>
    RecognizerLatinCharset = 5,

    /// <summary>
    /// CJK script line recognizer ONNX model (<c>rec_cjk.onnx</c>).
    /// </summary>
    RecognizerCjk = 6,

    /// <summary>
    /// CJK recognizer character dictionary (<c>rec_cjk.charset.json</c>).
    /// </summary>
    RecognizerCjkCharset = 7,

    /// <summary>
    /// RTL (Arabic/Hebrew/Persian) line recognizer ONNX model (<c>rec_rtl.onnx</c>).
    /// </summary>
    RecognizerRtl = 8,

    /// <summary>
    /// RTL recognizer character dictionary (<c>rec_rtl.charset.json</c>).
    /// </summary>
    RecognizerRtlCharset = 9,

    /// <summary>
    /// RTL recognizer metadata JSON (<c>rec_rtl.meta.json</c>).
    /// </summary>
    RecognizerRtlMetadata = 10,

    /// <summary>
    /// Multilingual world script line recognizer ONNX model (<c>rec_world.onnx</c>).
    /// </summary>
    RecognizerWorld = 11,

    /// <summary>
    /// World recognizer character dictionary (<c>rec_world.charset.json</c>).
    /// </summary>
    RecognizerWorldCharset = 12,

    /// <summary>
    /// Table and layout analysis ONNX model (<c>tablenet.onnx</c>).
    /// </summary>
    TableLayoutOnnx = 13,

    /// <summary>
    /// Optional binary weights file for non-ONNX runtimes (<c>tablenet.bin</c>).
    /// </summary>
    TableLayoutBinary = 14
}
