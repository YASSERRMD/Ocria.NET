using Microsoft.ML.OnnxRuntime;
using Ocria.NET.Models;
using Ocria.NET.Onnx.Detection;
using Ocria.NET.Onnx.Layout;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Recognition;
using Ocria.NET.Onnx.Routing;

namespace Ocria.NET.Onnx.Runtime;

/// <summary>
/// Holds initialized, thread-safe, reusable OCRia-nano-1 ONNX model wrappers and verified provenance metadata.
/// </summary>
public sealed class OcriaSessionBundle
{
    internal OcriaSessionBundle(
        ResolvedModelArtifacts artifacts,
        OcriaDetector detector,
        OcriaScriptRouter router,
        OcriaRecognizerSet recognizers,
        OcriaTableLayoutModel? tableModel,
        ModelProvenance provenance)
    {
        Artifacts = artifacts;
        Detector = detector;
        Router = router;
        Recognizers = recognizers;
        TableModel = tableModel;
        Provenance = provenance;
    }

    /// <summary>
    /// Gets the resolved local model artifacts backing these sessions.
    /// </summary>
    public ResolvedModelArtifacts Artifacts { get; }

    /// <summary>
    /// Gets the reusable text-line detector session wrapper.
    /// </summary>
    public OcriaDetector Detector { get; }

    /// <summary>
    /// Gets the reusable script-router session wrapper.
    /// </summary>
    public OcriaScriptRouter Router { get; }

    /// <summary>
    /// Gets the reusable set of four script recognizers.
    /// </summary>
    public OcriaRecognizerSet Recognizers { get; }

    /// <summary>
    /// Gets the optional reusable TableNet layout/table model wrapper, or <see langword="null"/> if absent.
    /// </summary>
    public OcriaTableLayoutModel? TableModel { get; }

    /// <summary>
    /// Gets immutable model and runtime provenance metadata captured from the verified local artifacts.
    /// </summary>
    public ModelProvenance Provenance { get; }
}

/// <summary>
/// Manages single-flight SHA-256 verification, reusable ONNX session creation, warm-up, and deterministic disposal
/// for an OCRia-nano-1 runtime instance. Never downloads model weights.
/// </summary>
public sealed class OcriaSessionManager : IDisposable
{
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private volatile OcriaSessionBundle? _bundle;
    private volatile bool _disposed;

    /// <summary>
    /// Initializes a new <see cref="OcriaSessionManager"/> for the given validated runtime options.
    /// </summary>
    /// <param name="options">Validated OCRia runtime options.</param>
    public OcriaSessionManager(OcriaRuntimeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        Options = options;
    }

    /// <summary>
    /// Gets the validated runtime options governing this session manager.
    /// </summary>
    public OcriaRuntimeOptions Options { get; }

    /// <summary>
    /// Gets a value indicating whether ONNX model sessions have been verified and loaded.
    /// </summary>
    public bool IsInitialized => _bundle is not null && !_disposed;

    /// <summary>
    /// Eagerly resolves local artifacts, verifies SHA-256 digests when configured, and initializes reusable ONNX sessions.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The initialized <see cref="OcriaSessionBundle"/>.</returns>
    public Task<OcriaSessionBundle> WarmUpAsync(CancellationToken cancellationToken = default) =>
        GetOrInitializeAsync(cancellationToken);

    /// <summary>
    /// Returns the initialized <see cref="OcriaSessionBundle"/>, performing single-flight verification and session loading on first access.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The reusable <see cref="OcriaSessionBundle"/>.</returns>
    public async Task<OcriaSessionBundle> GetOrInitializeAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var existing = _bundle;
        if (existing is not null)
        {
            return existing;
        }

        await _initLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            existing = _bundle;
            if (existing is not null)
            {
                return existing;
            }

            var resolved = ModelDirectoryResolver.Resolve(Options);
            IReadOnlyDictionary<string, string>? verifiedDigests = null;
            if (Options.VerifyArtifactHashes)
            {
                verifiedDigests = await ArtifactIntegrityVerifier
                    .VerifyAllAsync(resolved, cancellationToken)
                    .ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();

            var factory = new OcriaOnnxSessionFactory(Options);
            OcriaDetector? detector = null;
            OcriaScriptRouter? router = null;
            OcriaRecognizerSet? recognizers = null;
            OcriaTableLayoutModel? tableModel = null;

            try
            {
                detector = new OcriaDetector(resolved, factory);
                router = new OcriaScriptRouter(resolved, factory);
                recognizers = new OcriaRecognizerSet(resolved, factory);

                if (resolved.ArtifactPaths.ContainsKey(OcriaModelArtifactRole.TableLayoutOnnx))
                {
                    tableModel = new OcriaTableLayoutModel(resolved, factory);
                }
            }
            catch
            {
                tableModel?.Dispose();
                recognizers?.Dispose();
                router?.Dispose();
                detector?.Dispose();
                throw;
            }

            var provenance = new ModelProvenance
            {
                ModelName = resolved.Manifest.ModelName,
                ModelRevision = resolved.Manifest.ModelRevision,
                ManifestVersion = resolved.Manifest.ManifestSchemaVersion,
                RuntimeName = "ONNX Runtime",
                RuntimeVersion = typeof(InferenceSession).Assembly.GetName().Version?.ToString(),
                ArtifactSha256Digests = verifiedDigests
            };

            var bundle = new OcriaSessionBundle(
                resolved,
                detector,
                router,
                recognizers,
                tableModel,
                provenance);

            _bundle = bundle;
            return bundle;
        }
        finally
        {
            _initLock.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _initLock.Wait();
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            var bundle = _bundle;
            _bundle = null;

            if (bundle is not null)
            {
                bundle.TableModel?.Dispose();
                bundle.Recognizers.Dispose();
                bundle.Router.Dispose();
                bundle.Detector.Dispose();
            }
        }
        finally
        {
            _initLock.Release();
            _initLock.Dispose();
        }
    }
}
