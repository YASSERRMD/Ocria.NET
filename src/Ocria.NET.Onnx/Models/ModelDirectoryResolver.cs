using Ocria.NET.Models;

namespace Ocria.NET.Onnx.Models;

/// <summary>
/// Resolves local OCRia-nano-1 model directories and manifests without performing any network operations.
/// </summary>
public static class ModelDirectoryResolver
{
    /// <summary>
    /// Resolves and checks required artifact presence for the provided <paramref name="runtimeOptions"/>.
    /// </summary>
    /// <param name="runtimeOptions">Runtime options specifying the local model directory and manifest file name.</param>
    /// <param name="fallbackManifest">
    /// Optional manifest used when no manifest JSON file exists inside the model directory.
    /// Defaults to <see cref="OcriaNano1PinnedManifest.CreateDefault"/>.
    /// </param>
    /// <returns>A <see cref="ResolvedModelArtifacts"/> describing all present artifacts.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="runtimeOptions"/> is <see langword="null"/>.</exception>
    /// <exception cref="OcriaMissingArtifactException">Thrown when the model directory or any required artifact does not exist.</exception>
    /// <exception cref="OcriaIncompatibleManifestException">Thrown when the manifest file is invalid or incompatible.</exception>
    public static ResolvedModelArtifacts Resolve(
        OcriaRuntimeOptions runtimeOptions,
        OcriaModelManifest? fallbackManifest = null)
    {
        ArgumentNullException.ThrowIfNull(runtimeOptions);
        runtimeOptions.Validate();

        var fullDirectory = Path.GetFullPath(runtimeOptions.ModelDirectory);
        if (!Directory.Exists(fullDirectory))
        {
            throw new OcriaMissingArtifactException(
                "The configured OCRia model directory does not exist. Models must be explicitly provisioned before inference.",
                runtimeOptions.ManifestFileName);
        }

        var manifest = LoadOrSelectManifest(fullDirectory, runtimeOptions.ManifestFileName, fallbackManifest);
        return ResolveWithManifest(fullDirectory, manifest);
    }

    /// <summary>
    /// Resolves local files in <paramref name="modelDirectory"/> against an explicit <paramref name="manifest"/>.
    /// </summary>
    /// <param name="modelDirectory">Local directory containing OCRia model files.</param>
    /// <param name="manifest">Manifest specifying expected files and roles.</param>
    /// <returns>A <see cref="ResolvedModelArtifacts"/> instance.</returns>
    public static ResolvedModelArtifacts ResolveWithManifest(string modelDirectory, OcriaModelManifest manifest)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelDirectory);
        ArgumentNullException.ThrowIfNull(manifest);
        manifest.Validate();

        var fullDirectory = Path.GetFullPath(modelDirectory);
        if (!Directory.Exists(fullDirectory))
        {
            throw new OcriaMissingArtifactException(
                "The configured OCRia model directory does not exist.",
                modelDirectory);
        }

        var normalizedRoot = EnsureTrailingSeparator(fullDirectory);
        var resolvedPaths = new Dictionary<OcriaModelArtifactRole, string>(manifest.Artifacts.Count);

        foreach (var artifact in manifest.Artifacts)
        {
            var candidatePath = Path.GetFullPath(Path.Combine(fullDirectory, artifact.FileName));
            if (!candidatePath.StartsWith(normalizedRoot, StringComparison.Ordinal))
            {
                throw new OcriaIncompatibleManifestException(
                    $"Artifact '{artifact.FileName}' resolves outside the configured model directory.",
                    manifest.ManifestSchemaVersion);
            }

            if (File.Exists(candidatePath))
            {
                resolvedPaths[artifact.Role] = candidatePath;
            }
            else if (artifact.Required)
            {
                throw new OcriaMissingArtifactException(
                    $"Required OCRia model artifact '{artifact.FileName}' is missing from the local model directory.",
                    artifact.FileName);
            }
        }

        return new ResolvedModelArtifacts
        {
            ModelDirectory = fullDirectory,
            Manifest = manifest,
            ArtifactPaths = resolvedPaths
        };
    }

    private static OcriaModelManifest LoadOrSelectManifest(
        string fullDirectory,
        string manifestFileName,
        OcriaModelManifest? fallbackManifest)
    {
        if (manifestFileName.Contains("..", StringComparison.Ordinal) ||
            manifestFileName.Contains('/', StringComparison.Ordinal) ||
            manifestFileName.Contains('\\', StringComparison.Ordinal) ||
            Path.IsPathRooted(manifestFileName))
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "ManifestFileName must be a plain file name.");
        }

        var manifestPath = Path.GetFullPath(Path.Combine(fullDirectory, manifestFileName));
        if (File.Exists(manifestPath))
        {
            var json = File.ReadAllText(manifestPath);
            return OcriaModelManifest.FromJson(json);
        }

        var selected = fallbackManifest ?? OcriaNano1PinnedManifest.CreateDefault();
        selected.Validate();
        return selected;
    }

    private static string EnsureTrailingSeparator(string path)
    {
        return path.EndsWith(Path.DirectorySeparatorChar)
            ? path
            : path + Path.DirectorySeparatorChar;
    }
}
