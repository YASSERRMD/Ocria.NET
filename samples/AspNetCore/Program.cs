using Ocria.NET;
using Ocria.NET.Documents;
using Ocria.NET.Export;
using Ocria.NET.Onnx;
using Ocria.NET.Serialization;

var builder = WebApplication.CreateBuilder(args);

var modelDirectory = builder.Configuration["Ocria:ModelDirectory"]
    ?? Environment.GetEnvironmentVariable("OCRIA_MODEL_DIR")
    ?? Path.Combine(AppContext.BaseDirectory, "models");

var limits = OcriaResourceLimits.Default;

builder.Services
    .AddOcriaDocuments(limits)
    .AddOcriaParser(new OcriaRuntimeOptions
    {
        ModelDirectory = modelDirectory,
        VerifyArtifactHashes = true,
        ResourceLimits = limits
    });

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    sdk = OcriaSdkInfo.SdkName,
    modelFamily = OcriaSdkInfo.TargetModelFamily,
    schemaVersion = OcriaSchemaVersions.CurrentDraft
}));

app.MapPost("/parse", async (
    HttpRequest request,
    IOcriaParser parser,
    string? format,
    bool? tables,
    CancellationToken cancellationToken) =>
{
    var options = new DocumentInputOptions
    {
        EnableLayoutAnalysis = true,
        EnableTableExtraction = tables ?? true
    };

    try
    {
        var result = await parser.ParseAsync(request.Body, options, cancellationToken).ConfigureAwait(false);
        if (string.Equals(format, "markdown", StringComparison.OrdinalIgnoreCase))
        {
            return Results.Text(DocumentExporter.ToMarkdown(result), "text/markdown; charset=utf-8");
        }

        if (string.Equals(format, "text", StringComparison.OrdinalIgnoreCase))
        {
            return Results.Text(DocumentExporter.ToPlainText(result), "text/plain; charset=utf-8");
        }

        var json = OcriaDocumentJsonSerializer.Serialize(result, indented: false);
        return Results.Text(json, "application/json; charset=utf-8");
    }
    catch (OcriaException ex)
    {
        var statusCode = ex.ErrorCode switch
        {
            OcriaErrorCode.InvalidOptions => StatusCodes.Status400BadRequest,
            OcriaErrorCode.UnsupportedFormat => StatusCodes.Status415UnsupportedMediaType,
            OcriaErrorCode.CorruptDocument => StatusCodes.Status422UnprocessableEntity,
            OcriaErrorCode.InputLimitExceeded => StatusCodes.Status413PayloadTooLarge,
            OcriaErrorCode.ModelArtifactMissing or
            OcriaErrorCode.ModelArtifactIntegrityFailed or
            OcriaErrorCode.IncompatibleModelManifest => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError
        };

        return Results.Problem(
            title: ex.ErrorCode.ToString(),
            detail: ex.Message,
            statusCode: statusCode);
    }
});

app.Run();
