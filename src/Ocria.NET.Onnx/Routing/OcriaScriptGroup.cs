namespace Ocria.NET.Onnx.Routing;

/// <summary>
/// Identifies the four OCRia-nano-1 script recognizer groups in the exact router output index order.
/// </summary>
public enum OcriaScriptGroup
{
    /// <summary>
    /// Latin script group (<c>rec_latin.onnx</c>, router index 0).
    /// </summary>
    Latin = 0,

    /// <summary>
    /// CJK script group (<c>rec_cjk.onnx</c>, router index 1).
    /// </summary>
    Cjk = 1,

    /// <summary>
    /// Right-to-left script group (<c>rec_rtl.onnx</c>, router index 2; Arabic/Hebrew/Persian).
    /// </summary>
    Rtl = 2,

    /// <summary>
    /// Multilingual world script group (<c>rec_world.onnx</c>, router index 3).
    /// </summary>
    World = 3
}

/// <summary>
/// Represents the page-level script assignment and upside-down orientation decision produced by <see cref="ScriptRoutingPolicy"/>.
/// </summary>
public sealed record PageRoutingDecision
{
    /// <summary>
    /// Gets the assigned <see cref="OcriaScriptGroup"/> for each input line crop.
    /// </summary>
    public required IReadOnlyList<OcriaScriptGroup> LineGroups { get; init; }

    /// <summary>
    /// Gets the dominant page script group.
    /// </summary>
    public required OcriaScriptGroup DominantGroup { get; init; }

    /// <summary>
    /// Gets a value indicating whether the router voted that the page is upside down (180 degrees).
    /// </summary>
    public required bool FlipPage180 { get; init; }

    /// <summary>
    /// Gets the width-weighted probability share for each of the four groups [Latin, Cjk, Rtl, World].
    /// </summary>
    public required double[] GroupShares { get; init; }

    /// <summary>
    /// Gets the router inference elapsed duration, if executed via ONNX Runtime.
    /// </summary>
    public TimeSpan InferenceElapsed { get; init; }
}
