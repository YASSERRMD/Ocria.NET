using Ocria.NET.Models;

namespace Ocria.NET.Onnx.Models;

/// <summary>
/// Represents a validated local model directory and the resolved absolute file paths for each present artifact.
/// </summary>
public sealed record ResolvedModelArtifacts
{
    /// <summary>
    /// Gets the normalized absolute path to the local model directory.
    /// </summary>
    public required string ModelDirectory { get; init; }

    /// <summary>
    /// Gets the validated model manifest governing these artifacts.
    /// </summary>
    public required OcriaModelManifest Manifest { get; init; }

    /// <summary>
    /// Gets the resolved absolute file paths keyed by <see cref="OcriaModelArtifactRole"/>.
    /// </summary>
    public required IReadOnlyDictionary<OcriaModelArtifactRole, string> ArtifactPaths { get; init; }

    /// <summary>
    /// Returns the resolved file path for the requested role or throws <see cref="OcriaMissingArtifactException"/>.
    /// </summary>
    /// <param name="role">Artifact role to look up.</param>
    /// <returns>The absolute local file path.</returns>
    /// <exception cref="OcriaMissingArtifactException">Thrown when the artifact is absent.</exception>
    public string GetRequiredPath(OcriaModelArtifactRole role)
    {
        if (ArtifactPaths.TryGetValue(role, out var path))
        {
            return path;
        }

        var descriptor = Manifest.FindByRole(role);
        throw new OcriaMissingArtifactException(
            $"Required OCRia model artifact for role '{role}' was not found in the local model directory.",
            descriptor?.FileName ?? role.ToString());
    }
}
