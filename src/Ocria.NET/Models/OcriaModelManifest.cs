using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ocria.NET.Models;

/// <summary>
/// Pinned manifest describing the exact OCRia-nano-1 model revision, download base URL, and SHA-256 verified artifacts.
/// </summary>
public sealed record OcriaModelManifest
{
    /// <summary>
    /// Supported manifest schema version.
    /// </summary>
    public const string SupportedSchemaVersion = "1.0";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Gets the manifest schema version.
    /// </summary>
    public required string ManifestSchemaVersion { get; init; }

    /// <summary>
    /// Gets the upstream model repository identifier (for example, <c>llamaindex/OCRia-nano-1</c>).
    /// </summary>
    public required string ModelName { get; init; }

    /// <summary>
    /// Gets the semantic model version (for example, <c>1.0.0</c>).
    /// </summary>
    public required string ModelVersion { get; init; }

    /// <summary>
    /// Gets the pinned upstream commit SHA or immutable revision tag.
    /// </summary>
    public required string ModelRevision { get; init; }

    /// <summary>
    /// Gets the immutable HTTPS base URL used only when explicit acquisition is invoked.
    /// </summary>
    public required string BaseDownloadUrl { get; init; }

    /// <summary>
    /// Gets the ordered list of pinned artifact descriptors.
    /// </summary>
    public required IReadOnlyList<OcriaModelArtifactDescriptor> Artifacts { get; init; }

    /// <summary>
    /// Validates manifest schema version, metadata fields, safe file names, byte sizes, and SHA-256 format.
    /// </summary>
    /// <exception cref="OcriaIncompatibleManifestException">
    /// Thrown when the manifest schema version is unsupported or any manifest entry is malformed or unsafe.
    /// </exception>
    public void Validate()
    {
        if (!string.Equals(ManifestSchemaVersion, SupportedSchemaVersion, StringComparison.Ordinal))
        {
            throw new OcriaIncompatibleManifestException(
                $"Unsupported OCRia manifest schema version '{ManifestSchemaVersion}'. Expected '{SupportedSchemaVersion}'.",
                ManifestSchemaVersion);
        }

        if (string.IsNullOrWhiteSpace(ModelName) || string.IsNullOrWhiteSpace(ModelVersion) || string.IsNullOrWhiteSpace(ModelRevision))
        {
            throw new OcriaIncompatibleManifestException(
                "Manifest must declare non-empty modelName, modelVersion, and modelRevision.",
                ManifestSchemaVersion);
        }

        if (!Uri.TryCreate(BaseDownloadUrl, UriKind.Absolute, out var baseUri) ||
            !string.Equals(baseUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new OcriaIncompatibleManifestException(
                "Manifest baseDownloadUrl must be a valid HTTPS URI.",
                ManifestSchemaVersion);
        }

        if (Artifacts is null || Artifacts.Count == 0)
        {
            throw new OcriaIncompatibleManifestException(
                "Manifest must contain at least one artifact descriptor.",
                ManifestSchemaVersion);
        }

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenRoles = new HashSet<OcriaModelArtifactRole>();

        foreach (var artifact in Artifacts)
        {
            if (artifact is null)
            {
                throw new OcriaIncompatibleManifestException("Manifest contains a null artifact entry.", ManifestSchemaVersion);
            }

            ValidateSafeFileName(artifact.FileName, ManifestSchemaVersion);

            if (!seenNames.Add(artifact.FileName))
            {
                throw new OcriaIncompatibleManifestException(
                    $"Manifest contains duplicate artifact file name '{artifact.FileName}'.",
                    ManifestSchemaVersion);
            }

            if (!Enum.IsDefined(artifact.Role))
            {
                throw new OcriaIncompatibleManifestException(
                    $"Manifest artifact '{artifact.FileName}' specifies an unrecognized role.",
                    ManifestSchemaVersion);
            }

            if (!seenRoles.Add(artifact.Role))
            {
                throw new OcriaIncompatibleManifestException(
                    $"Manifest contains duplicate artifact role '{artifact.Role}'.",
                    ManifestSchemaVersion);
            }

            if (artifact.SizeBytes <= 0)
            {
                throw new OcriaIncompatibleManifestException(
                    $"Manifest artifact '{artifact.FileName}' must have a positive sizeBytes value.",
                    ManifestSchemaVersion);
            }

            if (!IsValidLowercaseSha256(artifact.Sha256))
            {
                throw new OcriaIncompatibleManifestException(
                    $"Manifest artifact '{artifact.FileName}' has an invalid SHA-256 hex digest.",
                    ManifestSchemaVersion);
            }

            if (artifact.DictionaryEntries is <= 0)
            {
                throw new OcriaIncompatibleManifestException(
                    $"Manifest artifact '{artifact.FileName}' dictionaryEntries must be positive when specified.",
                    ManifestSchemaVersion);
            }
        }
    }

    /// <summary>
    /// Looks up an artifact descriptor by role.
    /// </summary>
    /// <param name="role">The artifact role to locate.</param>
    /// <returns>The matching descriptor, or <see langword="null"/> if not declared in this manifest.</returns>
    public OcriaModelArtifactDescriptor? FindByRole(OcriaModelArtifactRole role)
    {
        for (var i = 0; i < Artifacts.Count; i++)
        {
            if (Artifacts[i].Role == role)
            {
                return Artifacts[i];
            }
        }

        return null;
    }

    /// <summary>
    /// Serializes this manifest to indented UTF-8 JSON.
    /// </summary>
    /// <returns>The serialized JSON string.</returns>
    public string ToJson()
    {
        Validate();
        return JsonSerializer.Serialize(this, SerializerOptions);
    }

    /// <summary>
    /// Deserializes and validates an <see cref="OcriaModelManifest"/> from JSON.
    /// </summary>
    /// <param name="json">JSON manifest text.</param>
    /// <returns>The validated <see cref="OcriaModelManifest"/>.</returns>
    /// <exception cref="OcriaIncompatibleManifestException">
    /// Thrown when the JSON is malformed or fails manifest validation.
    /// </exception>
    public static OcriaModelManifest FromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        OcriaModelManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<OcriaModelManifest>(json, SerializerOptions);
        }
        catch (JsonException ex)
        {
            throw new OcriaIncompatibleManifestException("Failed to parse OCRia model manifest JSON.", manifestVersion: null, ex);
        }

        if (manifest is null)
        {
            throw new OcriaIncompatibleManifestException("OCRia model manifest JSON deserialized to null.");
        }

        manifest.Validate();
        return manifest;
    }

    private static void ValidateSafeFileName(string fileName, string schemaVersion)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            throw new OcriaIncompatibleManifestException("Manifest artifact fileName must be non-empty.", schemaVersion);
        }

        if (fileName.Contains("..", StringComparison.Ordinal) ||
            fileName.Contains('/', StringComparison.Ordinal) ||
            fileName.Contains('\\', StringComparison.Ordinal) ||
            Path.IsPathRooted(fileName) ||
            !string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
        {
            throw new OcriaIncompatibleManifestException(
                $"Manifest artifact fileName '{fileName}' must be a plain file name without path separators or traversal segments.",
                schemaVersion);
        }
    }

    private static bool IsValidLowercaseSha256(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length != 64)
        {
            return false;
        }

        foreach (var ch in value)
        {
            var isHex = (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f');
            if (!isHex)
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// Provides the built-in pinned manifest for <c>llamaindex/OCRia-nano-1</c> v1.0.0.
/// </summary>
public static class OcriaNano1PinnedManifest
{
    /// <summary>
    /// Pinned upstream Hugging Face commit SHA for <c>llamaindex/OCRia-nano-1</c> v1.0.0.
    /// </summary>
    public const string PinnedRevision = "e11dd1bc9fd346baaa8aa619f735341673ff6578";

    /// <summary>
    /// Pinned upstream LiteParse reference commit SHA (Apache-2.0).
    /// </summary>
    public const string LiteParseReferenceRevision = "820d7ded1c59168d88a3f1a8376ebae90e39012e";

    /// <summary>
    /// Creates the default pinned <see cref="OcriaModelManifest"/> for <c>llamaindex/OCRia-nano-1</c> v1.0.0.
    /// </summary>
    /// <returns>A validated <see cref="OcriaModelManifest"/> instance.</returns>
    public static OcriaModelManifest CreateDefault()
    {
        var manifest = new OcriaModelManifest
        {
            ManifestSchemaVersion = OcriaModelManifest.SupportedSchemaVersion,
            ModelName = "llamaindex/OCRia-nano-1",
            ModelVersion = "1.0.0",
            ModelRevision = PinnedRevision,
            BaseDownloadUrl = $"https://huggingface.co/llamaindex/OCRia-nano-1/resolve/{PinnedRevision}",
            Artifacts =
            [
                new OcriaModelArtifactDescriptor
                {
                    FileName = "config.json",
                    Role = OcriaModelArtifactRole.Config,
                    SizeBytes = 432,
                    Sha256 = "558aef7160c4e271b1d81297d5d924b5c6bab8d082a1df9b292ba0311bf9a58d",
                    Required = false
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "det.onnx",
                    Role = OcriaModelArtifactRole.Detector,
                    SizeBytes = 347580,
                    Sha256 = "70ea641d74c4d7d3acb734002cc1507350d8350ad44aeedc6f8ac6017dbcff7a",
                    Required = true
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "det.meta.json",
                    Role = OcriaModelArtifactRole.DetectorMetadata,
                    SizeBytes = 17,
                    Sha256 = "ada6b3c5de0800eb43fa81dbec714d47cd2a712a22952ef23cf38c805b27350e",
                    Required = true
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "router.onnx",
                    Role = OcriaModelArtifactRole.Router,
                    SizeBytes = 159029,
                    Sha256 = "daccb2e3ce3891b7cb95037ada3861e05fd288d7678d2a1e662d9483e04dd361",
                    Required = true
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "rec_latin.onnx",
                    Role = OcriaModelArtifactRole.RecognizerLatin,
                    SizeBytes = 943530,
                    Sha256 = "7ac8f6815b4b127f244c14f86c51f65224c82e022c1ee71f867f2be955be4da4",
                    Required = true
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "rec_latin.charset.json",
                    Role = OcriaModelArtifactRole.RecognizerLatinCharset,
                    SizeBytes = 4933,
                    Sha256 = "d386eea5691a4f3d9e40f48a3979cf859caf626c3ec43214c7911a713e1f4ed0",
                    Required = true,
                    DictionaryEntries = 791
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "rec_cjk.onnx",
                    Role = OcriaModelArtifactRole.RecognizerCjk,
                    SizeBytes = 5077778,
                    Sha256 = "ad7154b54a549dbfead48dd49142bcc76ee168cb0cd874f6efacab543f0b9262",
                    Required = true
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "rec_cjk.charset.json",
                    Role = OcriaModelArtifactRole.RecognizerCjkCharset,
                    SizeBytes = 43274,
                    Sha256 = "0e48eca81c1c0afa5a3e081fdf5fcbdc669e746e7e0a7f264e85ac76c496035b",
                    Required = true,
                    DictionaryEntries = 6213
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "rec_rtl.onnx",
                    Role = OcriaModelArtifactRole.RecognizerRtl,
                    SizeBytes = 2842451,
                    Sha256 = "9ccee36bb07b81ef310c6b50e707adabe8c6b92caea61105213686ea8977f4cf",
                    Required = true
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "rec_rtl.charset.json",
                    Role = OcriaModelArtifactRole.RecognizerRtlCharset,
                    SizeBytes = 1876,
                    Sha256 = "8ad9b8f6c1bdc17b42a2351948e84a73c487f5bed7f783bc5e8474efad126a80",
                    Required = true,
                    DictionaryEntries = 323
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "rec_rtl.meta.json",
                    Role = OcriaModelArtifactRole.RecognizerRtlMetadata,
                    SizeBytes = 20,
                    Sha256 = "31fd2893cc4d48ec50b4b21a1f113f527ae9a4ac1b3ea395b0cc5969f56d46b5",
                    Required = true
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "rec_world.onnx",
                    Role = OcriaModelArtifactRole.RecognizerWorld,
                    SizeBytes = 3913987,
                    Sha256 = "c57d01a945d741886d356bdedc636f0572d0810c6a7c2f26dbb9ce0466b92220",
                    Required = true
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "rec_world.charset.json",
                    Role = OcriaModelArtifactRole.RecognizerWorldCharset,
                    SizeBytes = 11602,
                    Sha256 = "ebfd39142cec3f267eda2b81b42966ac9b0f73841a52285770f4db40a016d689",
                    Required = true,
                    DictionaryEntries = 1711
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "tablenet.onnx",
                    Role = OcriaModelArtifactRole.TableLayoutOnnx,
                    SizeBytes = 17182635,
                    Sha256 = "3b913866067d6e43f73a4e4c9c1eace955b7959447043cc39ea1d30e4c552a95",
                    Required = true
                },
                new OcriaModelArtifactDescriptor
                {
                    FileName = "tablenet.bin",
                    Role = OcriaModelArtifactRole.TableLayoutBinary,
                    SizeBytes = 17084482,
                    Sha256 = "27b5f3ff2d6842d397a21954026b1e6411e8b35085b0b32c616e67e33852d1b4",
                    Required = false
                }
            ]
        };

        manifest.Validate();
        return manifest;
    }
}
