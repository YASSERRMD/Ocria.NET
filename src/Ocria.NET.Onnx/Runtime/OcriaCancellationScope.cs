namespace Ocria.NET.Onnx.Runtime;

/// <summary>
/// Combines caller cancellation with the effective per-document deadline and distinguishes timeout exhaustion
/// from explicit caller cancellation across every pipeline stage.
/// </summary>
public sealed class OcriaCancellationScope : IDisposable
{
    private readonly CancellationToken _callerToken;
    private readonly CancellationTokenSource _timeoutCts;
    private readonly CancellationTokenSource _linkedCts;

    private OcriaCancellationScope(TimeSpan timeout, CancellationToken callerToken)
    {
        Timeout = timeout;
        _callerToken = callerToken;
        _timeoutCts = new CancellationTokenSource(timeout);
        _linkedCts = CancellationTokenSource.CreateLinkedTokenSource(callerToken, _timeoutCts.Token);
    }

    /// <summary>
    /// Gets the effective per-document timeout enforced by this scope.
    /// </summary>
    public TimeSpan Timeout { get; }

    /// <summary>
    /// Gets the linked token propagated through concurrency waits, ingestion, and ONNX inference stages.
    /// </summary>
    public CancellationToken Token => _linkedCts.Token;

    /// <summary>
    /// Gets a value indicating whether the per-document timeout fired independently of caller cancellation.
    /// </summary>
    public bool IsTimedOut => _timeoutCts.IsCancellationRequested && !_callerToken.IsCancellationRequested;

    /// <summary>
    /// Creates an <see cref="OcriaCancellationScope"/> using the stricter of runtime baseline and per-document timeout overrides.
    /// </summary>
    /// <param name="runtimeLimits">Global runtime resource limits.</param>
    /// <param name="perDocumentOverride">Optional per-document resource limit override.</param>
    /// <param name="callerToken">Caller-supplied cancellation token.</param>
    /// <returns>An active <see cref="OcriaCancellationScope"/>.</returns>
    public static OcriaCancellationScope Create(
        OcriaResourceLimits runtimeLimits,
        OcriaResourceLimits? perDocumentOverride,
        CancellationToken callerToken)
    {
        ArgumentNullException.ThrowIfNull(runtimeLimits);

        var effectiveTimeout = runtimeLimits.PerDocumentTimeout;
        if (perDocumentOverride is not null && perDocumentOverride.PerDocumentTimeout < effectiveTimeout)
        {
            effectiveTimeout = perDocumentOverride.PerDocumentTimeout;
        }

        return new OcriaCancellationScope(effectiveTimeout, callerToken);
    }

    /// <summary>
    /// Checks the linked token and throws either <see cref="OperationCanceledException"/> (caller cancelled)
    /// or <see cref="OcriaException"/> with <see cref="OcriaErrorCode.InputLimitExceeded"/> (timeout expired).
    /// </summary>
    /// <param name="stage">Logical pipeline stage name for non-sensitive diagnostics.</param>
    public void ThrowIfCancelledOrTimedOut(string stage)
    {
        if (!_linkedCts.IsCancellationRequested)
        {
            return;
        }

        if (_callerToken.IsCancellationRequested)
        {
            _callerToken.ThrowIfCancellationRequested();
        }

        throw CreateTimeoutException(stage);
    }

    /// <summary>
    /// Creates a typed timeout exception without exposing document contents.
    /// </summary>
    /// <param name="stage">Logical pipeline stage name.</param>
    /// <returns>An <see cref="OcriaException"/> with <see cref="OcriaErrorCode.InputLimitExceeded"/>.</returns>
    public OcriaException CreateTimeoutException(string stage) =>
        new(
            OcriaErrorCode.InputLimitExceeded,
            $"Document parsing exceeded PerDocumentTimeout ({Timeout}) during stage '{stage}'.");

    /// <inheritdoc />
    public void Dispose()
    {
        _linkedCts.Dispose();
        _timeoutCts.Dispose();
    }
}
