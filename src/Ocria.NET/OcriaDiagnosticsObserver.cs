namespace Ocria.NET;

/// <summary>
/// Non-sensitive structured timing and counter telemetry emitted for each pipeline stage.
/// Never includes raw document text or image payloads.
/// </summary>
public sealed record OcriaStageTelemetry
{
    /// <summary>
    /// Gets the logical stage name (for example, <c>ingestion</c>, <c>detection</c>, <c>recognition</c>, <c>table_layout</c>).
    /// </summary>
    public required string StageName { get; init; }

    /// <summary>
    /// Gets the elapsed wall-clock duration for the stage.
    /// </summary>
    public required TimeSpan Elapsed { get; init; }

    /// <summary>
    /// Gets the optional zero-based page index for page-scoped stages, or <see langword="null"/> for document-scoped stages.
    /// </summary>
    public int? PageIndex { get; init; }

    /// <summary>
    /// Gets an optional item count processed in this stage (for example, pages, detected lines, or tables).
    /// </summary>
    public int? ItemCount { get; init; }

    /// <summary>
    /// Gets a value indicating whether the stage completed without throwing an error.
    /// </summary>
    public bool Succeeded { get; init; } = true;

    /// <summary>
    /// Gets the structured error code when <see cref="Succeeded"/> is <see langword="false"/>.
    /// </summary>
    public OcriaErrorCode? ErrorCode { get; init; }
}

/// <summary>
/// Optional sink receiving non-sensitive structured stage telemetry and parse diagnostics from <see cref="IOcriaParser"/>.
/// </summary>
public interface IOcriaDiagnosticsObserver
{
    /// <summary>
    /// Invoked when a parsing pipeline stage completes or fails.
    /// </summary>
    /// <param name="telemetry">Structured, non-sensitive stage telemetry.</param>
    void OnStageCompleted(OcriaStageTelemetry telemetry);

    /// <summary>
    /// Invoked whenever a structured <see cref="ParseDiagnostic"/> is recorded.
    /// </summary>
    /// <param name="diagnostic">Non-sensitive diagnostic entry.</param>
    void OnDiagnostic(ParseDiagnostic diagnostic);
}

/// <summary>
/// No-op implementation of <see cref="IOcriaDiagnosticsObserver"/> used when no observer is registered.
/// </summary>
public sealed class NullOcriaDiagnosticsObserver : IOcriaDiagnosticsObserver
{
    /// <summary>
    /// Gets the shared singleton no-op observer instance.
    /// </summary>
    public static NullOcriaDiagnosticsObserver Instance { get; } = new();

    private NullOcriaDiagnosticsObserver()
    {
    }

    /// <inheritdoc />
    public void OnStageCompleted(OcriaStageTelemetry telemetry)
    {
    }

    /// <inheritdoc />
    public void OnDiagnostic(ParseDiagnostic diagnostic)
    {
    }
}
