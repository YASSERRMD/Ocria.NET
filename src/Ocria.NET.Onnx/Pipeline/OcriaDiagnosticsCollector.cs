using System.Diagnostics;

namespace Ocria.NET.Onnx.Pipeline;

/// <summary>
/// Accumulates non-sensitive <see cref="ParseDiagnostic"/> entries and forwards stage timings to an <see cref="IOcriaDiagnosticsObserver"/>.
/// </summary>
internal sealed class OcriaDiagnosticsCollector
{
    private readonly IOcriaDiagnosticsObserver _observer;
    private readonly List<ParseDiagnostic> _diagnostics = [];

    public OcriaDiagnosticsCollector(IOcriaDiagnosticsObserver? observer)
    {
        _observer = observer ?? NullOcriaDiagnosticsObserver.Instance;
    }

    public IReadOnlyList<ParseDiagnostic> Diagnostics => _diagnostics;

    public void Add(
        OcriaErrorCode code,
        DiagnosticSeverity severity,
        string message,
        int? pageIndex = null)
    {
        var diagnostic = new ParseDiagnostic
        {
            Code = code,
            Severity = severity,
            Message = message,
            PageIndex = pageIndex
        };

        _diagnostics.Add(diagnostic);
        _observer.OnDiagnostic(diagnostic);
    }

    public void RecordStage(
        string stageName,
        long startTimestamp,
        int? pageIndex = null,
        int? itemCount = null,
        bool succeeded = true,
        OcriaErrorCode? errorCode = null)
    {
        RecordStage(
            stageName,
            Stopwatch.GetElapsedTime(startTimestamp),
            pageIndex,
            itemCount,
            succeeded,
            errorCode);
    }

    public void RecordStage(
        string stageName,
        TimeSpan elapsed,
        int? pageIndex = null,
        int? itemCount = null,
        bool succeeded = true,
        OcriaErrorCode? errorCode = null)
    {
        _observer.OnStageCompleted(new OcriaStageTelemetry
        {
            StageName = stageName,
            Elapsed = elapsed,
            PageIndex = pageIndex,
            ItemCount = itemCount,
            Succeeded = succeeded,
            ErrorCode = errorCode
        });
    }
}
