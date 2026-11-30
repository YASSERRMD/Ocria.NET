using System.Diagnostics;

namespace Ocria.NET.Onnx.Runtime;

/// <summary>
/// Represents an acquired execution slot from <see cref="OcriaConcurrencyGate"/>.
/// Disposing the lease returns the slot to the gate.
/// </summary>
public sealed class OcriaConcurrencyLease : IDisposable
{
    private readonly Action _release;
    private int _released;

    internal OcriaConcurrencyLease(TimeSpan waitDuration, Action release)
    {
        WaitDuration = waitDuration;
        _release = release;
    }

    /// <summary>
    /// Gets the duration spent waiting to acquire the concurrency slot.
    /// </summary>
    public TimeSpan WaitDuration { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _released, 1) == 0)
        {
            _release();
        }
    }
}

/// <summary>
/// Enforces bounded concurrent document execution based on <see cref="OcriaResourceLimits.MaxConcurrentDocuments"/>.
/// </summary>
public sealed class OcriaConcurrencyGate : IDisposable
{
    private readonly SemaphoreSlim _semaphore;
    private int _activeCount;
    private int _disposed;

    /// <summary>
    /// Initializes a new <see cref="OcriaConcurrencyGate"/> with the specified concurrency limit.
    /// </summary>
    /// <param name="maxConcurrentDocuments">Maximum number of documents allowed to execute concurrently (must be &gt;= 1).</param>
    public OcriaConcurrencyGate(int maxConcurrentDocuments)
    {
        if (maxConcurrentDocuments <= 0)
        {
            throw new OcriaException(
                OcriaErrorCode.InvalidOptions,
                "MaxConcurrentDocuments must be greater than zero.");
        }

        MaxConcurrentDocuments = maxConcurrentDocuments;
        _semaphore = new SemaphoreSlim(maxConcurrentDocuments, maxConcurrentDocuments);
    }

    /// <summary>
    /// Gets the maximum number of concurrently executing documents permitted by this gate.
    /// </summary>
    public int MaxConcurrentDocuments { get; }

    /// <summary>
    /// Gets the current number of active in-flight document executions.
    /// </summary>
    public int ActiveCount => Volatile.Read(ref _activeCount);

    /// <summary>
    /// Asynchronously acquires an execution slot, observing <paramref name="cancellationToken"/>.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An <see cref="OcriaConcurrencyLease"/> that releases the slot upon disposal.</returns>
    public async Task<OcriaConcurrencyLease> AcquireAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var started = Stopwatch.GetTimestamp();
        await _semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        var waitDuration = Stopwatch.GetElapsedTime(started);

        if (Volatile.Read(ref _disposed) != 0)
        {
            _semaphore.Release();
            throw new ObjectDisposedException(nameof(OcriaConcurrencyGate));
        }

        Interlocked.Increment(ref _activeCount);
        return new OcriaConcurrencyLease(waitDuration, ReleaseSlot);
    }

    private void ReleaseSlot()
    {
        Interlocked.Decrement(ref _activeCount);
        if (Volatile.Read(ref _disposed) == 0)
        {
            try
            {
                _semaphore.Release();
            }
            catch (ObjectDisposedException)
            {
                // Gate disposed while an in-flight lease was finishing.
            }
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _semaphore.Dispose();
        }
    }
}
