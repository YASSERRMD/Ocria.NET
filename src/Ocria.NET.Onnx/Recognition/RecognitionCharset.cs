using System.Text.Json;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Routing;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Represents a pinned recognizer character vocabulary and RTL ordering flag loaded from local model artifacts.
/// </summary>
public sealed record RecognitionCharset
{
    /// <summary>
    /// Gets the script group associated with this vocabulary.
    /// </summary>
    public required OcriaScriptGroup Group { get; init; }

    /// <summary>
    /// Gets the ordered CTC vocabulary entries where CTC token <c>id</c> (for <c>id &gt;= 1</c>) maps to <c>Tokens[id - 1]</c>.
    /// </summary>
    public required IReadOnlyList<string> Tokens { get; init; }

    /// <summary>
    /// Gets a value indicating whether the recognizer emits characters in visual order requiring RTL BiDi reordering.
    /// </summary>
    public required bool VisualRtl { get; init; }
}

/// <summary>
/// Loads and validates pinned OCRia-nano-1 recognition character vocabularies and companion metadata JSON files.
/// </summary>
public static class RecognitionCharsetLoader
{
    /// <summary>
    /// Loads the character vocabulary and optional metadata for <paramref name="group"/> from <paramref name="artifacts"/>.
    /// </summary>
    /// <param name="artifacts">Resolved local model artifacts.</param>
    /// <param name="group">Script group whose vocabulary should be loaded.</param>
    /// <returns>The validated <see cref="RecognitionCharset"/>.</returns>
    public static RecognitionCharset Load(ResolvedModelArtifacts artifacts, OcriaScriptGroup group)
    {
        ArgumentNullException.ThrowIfNull(artifacts);

        var (charsetRole, metaRole) = GetRoles(group);
        var charsetPath = artifacts.GetRequiredPath(charsetRole);
        var descriptor = artifacts.Manifest.FindByRole(charsetRole);

        string[]? tokens;
        try
        {
            tokens = JsonSerializer.Deserialize<string[]>(File.ReadAllText(charsetPath));
        }
        catch (JsonException ex)
        {
            throw new OcriaIncompatibleManifestException(
                $"Failed to parse recognizer dictionary '{Path.GetFileName(charsetPath)}'.",
                artifacts.Manifest.ManifestSchemaVersion,
                ex);
        }

        if (tokens is null || tokens.Length == 0)
        {
            throw new OcriaIncompatibleManifestException(
                $"Recognizer dictionary '{Path.GetFileName(charsetPath)}' is empty.",
                artifacts.Manifest.ManifestSchemaVersion);
        }

        if (descriptor?.DictionaryEntries is { } expectedEntries && tokens.Length != expectedEntries)
        {
            throw new OcriaIncompatibleManifestException(
                $"Recognizer dictionary '{descriptor.FileName}' contains {tokens.Length} entries, expected {expectedEntries}.",
                artifacts.Manifest.ManifestSchemaVersion);
        }

        var visualRtl = false;
        if (metaRole.HasValue &&
            artifacts.ArtifactPaths.TryGetValue(metaRole.Value, out var metaPath) &&
            File.Exists(metaPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(metaPath));
                if (doc.RootElement.TryGetProperty("visual_rtl", out var prop) &&
                    prop.ValueKind is JsonValueKind.True or JsonValueKind.False)
                {
                    visualRtl = prop.GetBoolean();
                }
            }
            catch (JsonException ex)
            {
                throw new OcriaIncompatibleManifestException(
                    $"Failed to parse recognizer metadata '{Path.GetFileName(metaPath)}'.",
                    artifacts.Manifest.ManifestSchemaVersion,
                    ex);
            }
        }

        return new RecognitionCharset
        {
            Group = group,
            Tokens = tokens,
            VisualRtl = visualRtl
        };
    }

    /// <summary>
    /// Loads all four pinned OCRia-nano-1 recognition vocabularies (Latin, CJK, RTL, World).
    /// </summary>
    /// <param name="artifacts">Resolved local model artifacts.</param>
    /// <returns>A read-only map of script groups to loaded vocabularies.</returns>
    public static IReadOnlyDictionary<OcriaScriptGroup, RecognitionCharset> LoadAll(ResolvedModelArtifacts artifacts)
    {
        ArgumentNullException.ThrowIfNull(artifacts);

        return new Dictionary<OcriaScriptGroup, RecognitionCharset>(4)
        {
            [OcriaScriptGroup.Latin] = Load(artifacts, OcriaScriptGroup.Latin),
            [OcriaScriptGroup.Cjk] = Load(artifacts, OcriaScriptGroup.Cjk),
            [OcriaScriptGroup.Rtl] = Load(artifacts, OcriaScriptGroup.Rtl),
            [OcriaScriptGroup.World] = Load(artifacts, OcriaScriptGroup.World)
        };
    }

    private static (OcriaModelArtifactRole CharsetRole, OcriaModelArtifactRole? MetaRole) GetRoles(OcriaScriptGroup group) =>
        group switch
        {
            OcriaScriptGroup.Latin => (OcriaModelArtifactRole.RecognizerLatinCharset, null),
            OcriaScriptGroup.Cjk => (OcriaModelArtifactRole.RecognizerCjkCharset, null),
            OcriaScriptGroup.Rtl => (OcriaModelArtifactRole.RecognizerRtlCharset, OcriaModelArtifactRole.RecognizerRtlMetadata),
            OcriaScriptGroup.World => (OcriaModelArtifactRole.RecognizerWorldCharset, null),
            _ => throw new ArgumentOutOfRangeException(nameof(group), group, "Unsupported script group.")
        };
}
