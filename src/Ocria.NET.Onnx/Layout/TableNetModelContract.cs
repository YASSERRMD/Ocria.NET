// Contract aligned with run-llama/liteparse (crates/liteparse/src/table_model/net.rs and mod.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using System.Text.Json;
using Microsoft.ML.OnnxRuntime;

namespace Ocria.NET.Onnx.Layout;

/// <summary>
/// Represents the verified structural metadata embedded inside <c>tablenet.onnx</c> under key <c>liteparse.tablenet</c>.
/// </summary>
public sealed record TableNetModelContract
{
    /// <summary>
    /// ONNX custom metadata property key storing the TableNet configuration JSON.
    /// </summary>
    public const string OnnxMetadataKey = "liteparse.tablenet";

    /// <summary>
    /// Expected input feature vector dimension per unit for OCRia-nano-1 v1.0.0.
    /// </summary>
    public const int ExpectedFeatureDimension = 68;

    /// <summary>
    /// Square canvas side length (1024 px) expected by the TableNet image branch.
    /// </summary>
    public const int CanvasSide = 1024;

    /// <summary>
    /// Upstream layout block class labels ordered by the 13-way <c>cls</c> head output index.
    /// </summary>
    public static IReadOnlyList<string> UpstreamBlockClasses { get; } =
    [
        "Text",
        "Heading",
        "Title",
        "PageHeader",
        "PageFooter",
        "List",
        "Table",
        "Caption",
        "Footnote",
        "Formula",
        "Code",
        "FigureText",
        "KeyValue"
    ];

    /// <summary>
    /// Gets the model unit feature dimension (68 for OCRia-nano-1 v1.0.0).
    /// </summary>
    public required int FeatureDimension { get; init; }

    /// <summary>
    /// Gets a value indicating whether the model includes the joint layout class head and <c>same_block</c> pair head.
    /// </summary>
    public required bool HasLayoutHead { get; init; }

    /// <summary>
    /// Gets the number of layout classes emitted by the <c>cls</c> head (13 for OCRia-nano-1 v1.0.0).
    /// </summary>
    public required int LayoutClassCount { get; init; }

    /// <summary>
    /// Gets a value indicating whether the model expects ruling-line features.
    /// </summary>
    public required bool UsesRuleFeatures { get; init; }

    /// <summary>
    /// Gets a value indicating whether the model includes the CNN image branch (<c>image</c>, <c>boxes</c>, <c>valid</c> inputs).
    /// </summary>
    public required bool UsesImageBranch { get; init; }

    /// <summary>
    /// Inspects and validates an initialized <c>tablenet.onnx</c> <see cref="InferenceSession"/> against the expected contract.
    /// </summary>
    /// <param name="session">Initialized ONNX session for <c>tablenet.onnx</c>.</param>
    /// <returns>The parsed and validated <see cref="TableNetModelContract"/>.</returns>
    public static TableNetModelContract Inspect(InferenceSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var requiredInputs = new[] { "feats", "mask", "pairf", "image", "boxes", "valid" };
        foreach (var name in requiredInputs)
        {
            if (!session.InputMetadata.ContainsKey(name))
            {
                throw new OcriaIncompatibleManifestException(
                    $"TableNet ONNX model is missing required input tensor '{name}'.");
            }
        }

        var requiredOutputs = new[] { "node", "pair", "cls" };
        foreach (var name in requiredOutputs)
        {
            if (!session.OutputMetadata.ContainsKey(name))
            {
                throw new OcriaIncompatibleManifestException(
                    $"TableNet ONNX model is missing required output tensor '{name}'.");
            }
        }

        if (!session.ModelMetadata.CustomMetadataMap.TryGetValue(OnnxMetadataKey, out var headerJson) ||
            string.IsNullOrWhiteSpace(headerJson))
        {
            throw new OcriaIncompatibleManifestException(
                $"TableNet ONNX model is missing required metadata property '{OnnxMetadataKey}'.");
        }

        return ParseMetadataJson(headerJson);
    }

    /// <summary>
    /// Parses the <c>liteparse.tablenet</c> JSON header string into a validated <see cref="TableNetModelContract"/>.
    /// </summary>
    /// <param name="headerJson">JSON string embedded in the ONNX model metadata.</param>
    /// <returns>The parsed <see cref="TableNetModelContract"/>.</returns>
    public static TableNetModelContract ParseMetadataJson(string headerJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(headerJson);

        try
        {
            using var doc = JsonDocument.Parse(headerJson);
            var root = doc.RootElement;
            var featDim = root.TryGetProperty("feat_dim", out var fd) ? fd.GetInt32() : ExpectedFeatureDimension;
            if (featDim != ExpectedFeatureDimension)
            {
                throw new OcriaIncompatibleManifestException(
                    $"Unsupported TableNet feat_dim {featDim}; expected {ExpectedFeatureDimension}.");
            }

            var hasLayout = false;
            var nCls = 0;
            var ruleFeats = false;
            var usesImg = false;

            if (root.TryGetProperty("cfg", out var cfg) && cfg.ValueKind == JsonValueKind.Object)
            {
                hasLayout = cfg.TryGetProperty("layout", out var lay) && lay.GetBoolean();
                nCls = cfg.TryGetProperty("n_cls", out var nc) ? nc.GetInt32() : 0;
                ruleFeats = cfg.TryGetProperty("rule_feats", out var rf) && rf.GetBoolean();
                usesImg = cfg.TryGetProperty("img", out var img) && img.ValueKind == JsonValueKind.Object;
            }

            return new TableNetModelContract
            {
                FeatureDimension = featDim,
                HasLayoutHead = hasLayout,
                LayoutClassCount = nCls,
                UsesRuleFeatures = ruleFeats,
                UsesImageBranch = usesImg
            };
        }
        catch (OcriaException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new OcriaIncompatibleManifestException("Failed to parse TableNet metadata header.", manifestVersion: null, ex);
        }
    }

    /// <summary>
    /// Maps an upstream TableNet layout class index (0..12) to the SDK <see cref="LayoutBlockKind"/> enum.
    /// </summary>
    /// <param name="classIndex">Zero-based upstream class index.</param>
    /// <returns>The mapped <see cref="LayoutBlockKind"/>.</returns>
    public static LayoutBlockKind MapBlockClass(int classIndex) => classIndex switch
    {
        0 => LayoutBlockKind.Paragraph,  // Text
        1 => LayoutBlockKind.Heading,    // Heading
        2 => LayoutBlockKind.Heading,    // Title
        3 => LayoutBlockKind.Header,     // PageHeader
        4 => LayoutBlockKind.Footer,     // PageFooter
        5 => LayoutBlockKind.List,       // List
        6 => LayoutBlockKind.Table,      // Table
        7 => LayoutBlockKind.Caption,    // Caption
        8 => LayoutBlockKind.Footer,     // Footnote
        9 => LayoutBlockKind.Paragraph,  // Formula
        10 => LayoutBlockKind.Paragraph, // Code
        11 => LayoutBlockKind.Figure,    // FigureText
        12 => LayoutBlockKind.Paragraph, // KeyValue
        _ => LayoutBlockKind.Unknown
    };
}
