using Microsoft.Extensions.DependencyInjection;
using Ocria.NET;
using Ocria.NET.Documents;
using Ocria.NET.Export;
using Ocria.NET.Onnx;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: Ocria.NET.Sample.Console <model-directory> <input-document-path>");
    return 1;
}

var modelDirectory = args[0];
var inputPath = args[1];

if (!File.Exists(inputPath))
{
    Console.Error.WriteLine($"Input file not found: {inputPath}");
    return 2;
}

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
};

var services = new ServiceCollection();
services
    .AddOcriaDocuments()
    .AddOcriaParser(new OcriaRuntimeOptions
    {
        ModelDirectory = modelDirectory,
        VerifyArtifactHashes = true
    });

await using var provider = services.BuildServiceProvider();
var parser = provider.GetRequiredService<IOcriaParser>();

try
{
    await using var stream = File.OpenRead(inputPath);
    var result = await parser.ParseAsync(
        stream,
        new DocumentInputOptions
        {
            FileNameHint = Path.GetFileName(inputPath),
            EnableLayoutAnalysis = true,
            EnableTableExtraction = true
        },
        cts.Token).ConfigureAwait(false);

    Console.WriteLine($"Document ID : {result.DocumentId}");
    Console.WriteLine($"Pages       : {result.PageCount}");
    Console.WriteLine($"Schema      : {result.SchemaVersion}");
    Console.WriteLine();
    Console.WriteLine(DocumentExporter.ToMarkdown(result));
    return 0;
}
catch (OcriaException ex)
{
    Console.Error.WriteLine($"Parsing failed [{ex.ErrorCode}]: {ex.Message}");
    return 3;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Parsing cancelled.");
    return 130;
}
