using System.Globalization;
using Ocria.NET.Documents;
using Ocria.NET.Export;
using Ocria.NET.Onnx.Models;
using Ocria.NET.Onnx.Pipeline;
using Ocria.NET.Serialization;

namespace Ocria.NET.Cli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        try
        {
            if (string.Equals(args[0], "models", StringComparison.OrdinalIgnoreCase))
            {
                return await HandleModelsCommandAsync(args, cts.Token).ConfigureAwait(false);
            }

            if (string.Equals(args[0], "parse", StringComparison.OrdinalIgnoreCase))
            {
                return await HandleParseCommandAsync(args, cts.Token).ConfigureAwait(false);
            }

            Console.Error.WriteLine($"Unknown command: '{args[0]}'.");
            PrintUsage();
            return 2;
        }
        catch (OcriaException ex)
        {
            Console.Error.WriteLine($"[{ex.ErrorCode}] {ex.Message}");
            return 3;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Operation cancelled.");
            return 130;
        }
    }

    private static async Task<int> HandleModelsCommandAsync(string[] args, CancellationToken cancellationToken)
    {
        if (args.Length < 2)
        {
            PrintUsage();
            return 1;
        }

        var subcommand = args[1];
        var modelDirectory = TryGetOptionValue(args, "--dir");
        if (string.IsNullOrWhiteSpace(modelDirectory))
        {
            Console.Error.WriteLine("Missing required option: --dir <model-directory>");
            PrintUsage();
            return 2;
        }

        if (string.Equals(subcommand, "verify", StringComparison.OrdinalIgnoreCase))
        {
            var options = new OcriaRuntimeOptions { ModelDirectory = modelDirectory };
            var resolved = ModelDirectoryResolver.Resolve(options);
            var digests = await ArtifactIntegrityVerifier.VerifyAllAsync(resolved, cancellationToken).ConfigureAwait(false);
            Console.WriteLine($"Verified {digests.Count} artifacts for {resolved.Manifest.ModelName}@{resolved.Manifest.ModelVersion} ({resolved.Manifest.ModelRevision}).");
            return 0;
        }

        if (string.Equals(subcommand, "pull", StringComparison.OrdinalIgnoreCase))
        {
            var includeOptional = HasFlag(args, "--include-optional");
            using var downloader = new OcriaModelDownloader();
            var progress = new Progress<OcriaModelDownloadProgress>(p =>
            {
                var status = p.SkippedExisting ? "verified" : "downloaded";
                Console.WriteLine($"[{p.ArtifactIndex}/{p.TotalArtifacts}] {status}: {p.FileName}");
            });
            var resolved = await downloader.DownloadAsync(
                modelDirectory,
                includeOptionalArtifacts: includeOptional,
                progress: progress,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            Console.WriteLine($"Ready: {resolved.Manifest.ModelName}@{resolved.Manifest.ModelVersion} in {resolved.ModelDirectory}");
            return 0;
        }

        Console.Error.WriteLine($"Unknown models subcommand: '{subcommand}'.");
        PrintUsage();
        return 2;
    }

    private static async Task<int> HandleParseCommandAsync(string[] args, CancellationToken cancellationToken)
    {
        var inputPath = TryGetOptionValue(args, "--input");
        var modelDir = TryGetOptionValue(args, "--models") ?? TryGetOptionValue(args, "--dir");
        var format = TryGetOptionValue(args, "--format") ?? "markdown";
        var outputPath = TryGetOptionValue(args, "--output");
        var pdfModeRaw = TryGetOptionValue(args, "--pdf-mode") ?? "auto";
        var startPageRaw = TryGetOptionValue(args, "--start-page");
        var endPageRaw = TryGetOptionValue(args, "--end-page");
        var disableTables = HasFlag(args, "--no-tables");

        if (string.IsNullOrWhiteSpace(inputPath))
        {
            Console.Error.WriteLine("Missing required option: --input <file>");
            PrintUsage();
            return 2;
        }

        if (string.IsNullOrWhiteSpace(modelDir))
        {
            Console.Error.WriteLine("Missing required option: --models <model-directory>");
            PrintUsage();
            return 2;
        }

        if (!File.Exists(inputPath))
        {
            Console.Error.WriteLine($"Input file does not exist: '{inputPath}'.");
            return 2;
        }

        if (!TryParsePdfMode(pdfModeRaw, out var pdfMode))
        {
            Console.Error.WriteLine($"Invalid --pdf-mode '{pdfModeRaw}'. Expected auto, ocr, or native.");
            return 2;
        }

        int? startPage = null;
        if (startPageRaw is not null)
        {
            if (!int.TryParse(startPageRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedStart))
            {
                Console.Error.WriteLine($"Invalid --start-page '{startPageRaw}'.");
                return 2;
            }

            startPage = parsedStart;
        }

        int? endPage = null;
        if (endPageRaw is not null)
        {
            if (!int.TryParse(endPageRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedEnd))
            {
                Console.Error.WriteLine($"Invalid --end-page '{endPageRaw}'.");
                return 2;
            }

            endPage = parsedEnd;
        }

        var runtimeOptions = new OcriaRuntimeOptions
        {
            ModelDirectory = modelDir,
            VerifyArtifactHashes = true
        };

        var inputOptions = new DocumentInputOptions
        {
            FileNameHint = Path.GetFileName(inputPath),
            PdfTextMode = pdfMode,
            StartPage = startPage,
            EndPage = endPage,
            EnableTableExtraction = !disableTables,
            EnableLayoutAnalysis = true
        };

        var ingestor = new DocumentIngestionService(runtimeOptions.ResourceLimits);
        using var parser = new OcriaDocumentParser(runtimeOptions, ingestor);
        await using var stream = File.OpenRead(inputPath);
        var result = await parser.ParseAsync(stream, inputOptions, cancellationToken).ConfigureAwait(false);

        var formatted = format.ToLowerInvariant() switch
        {
            "text" => DocumentExporter.ToPlainText(result),
            "markdown" or "md" => DocumentExporter.ToMarkdown(result),
            "json" => OcriaDocumentJsonSerializer.Serialize(result, indented: true),
            _ => throw new OcriaException(
                OcriaErrorCode.InvalidOptions,
                $"Unsupported --format '{format}'. Expected text, markdown, or json.")
        };

        if (!string.IsNullOrWhiteSpace(outputPath))
        {
            var parent = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            await File.WriteAllTextAsync(outputPath, formatted, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            Console.WriteLine(formatted);
        }

        return 0;
    }

    private static bool TryParsePdfMode(string value, out PdfTextExtractionMode mode)
    {
        switch (value.ToLowerInvariant())
        {
            case "auto":
                mode = PdfTextExtractionMode.Auto;
                return true;
            case "ocr":
                mode = PdfTextExtractionMode.OcrOnly;
                return true;
            case "native":
                mode = PdfTextExtractionMode.NativeTextOnly;
                return true;
            default:
                mode = PdfTextExtractionMode.Auto;
                return false;
        }
    }

    private static bool HasFlag(string[] args, string flagName) =>
        args.Any(a => string.Equals(a, flagName, StringComparison.OrdinalIgnoreCase));

    private static string? TryGetOptionValue(string[] args, string optionName)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], optionName, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    private static void PrintUsage()
    {
        Console.Error.WriteLine("Usage:");
        Console.Error.WriteLine("  ocria models pull --dir <directory> [--include-optional]");
        Console.Error.WriteLine("  ocria models verify --dir <directory>");
        Console.Error.WriteLine("  ocria parse --input <file> --models <directory> [--format text|markdown|json] [--output <file>] [--pdf-mode auto|ocr|native] [--start-page N] [--end-page N] [--no-tables]");
    }
}
