using Ocria.NET.Onnx.Models;

namespace Ocria.NET.Cli;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length < 2 || !string.Equals(args[0], "models", StringComparison.OrdinalIgnoreCase))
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

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        try
        {
            if (string.Equals(subcommand, "verify", StringComparison.OrdinalIgnoreCase))
            {
                var options = new OcriaRuntimeOptions { ModelDirectory = modelDirectory };
                var resolved = ModelDirectoryResolver.Resolve(options);
                var digests = await ArtifactIntegrityVerifier.VerifyAllAsync(resolved, cts.Token).ConfigureAwait(false);
                Console.WriteLine($"Verified {digests.Count} artifacts for {resolved.Manifest.ModelName}@{resolved.Manifest.ModelVersion} ({resolved.Manifest.ModelRevision}).");
                return 0;
            }

            if (string.Equals(subcommand, "pull", StringComparison.OrdinalIgnoreCase))
            {
                var includeOptional = args.Any(a => string.Equals(a, "--include-optional", StringComparison.OrdinalIgnoreCase));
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
                    cancellationToken: cts.Token).ConfigureAwait(false);
                Console.WriteLine($"Ready: {resolved.Manifest.ModelName}@{resolved.Manifest.ModelVersion} in {resolved.ModelDirectory}");
                return 0;
            }

            Console.Error.WriteLine($"Unknown models subcommand: '{subcommand}'.");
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
    }
}
