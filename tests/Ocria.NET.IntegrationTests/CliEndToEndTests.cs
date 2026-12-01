using System.Diagnostics;
using Ocria.NET.Serialization;
using Xunit;

namespace Ocria.NET.IntegrationTests;

public sealed class CliEndToEndTests
{
    private static string CliDllPath => Path.Combine(AppContext.BaseDirectory, "Ocria.NET.Cli.dll");

    private static string FixturePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    private static string ResolveModelDirectory()
    {
        var env = Environment.GetEnvironmentVariable("OCRIA_MODEL_DIR");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env))
        {
            return env;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, ".ocria-cache", "ocria-nano-1");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("OCRia-nano-1 model directory not found.");
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunCliAsync(params string[] args)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        psi.ArgumentList.Add("--roll-forward");
        psi.ArgumentList.Add("Major");
        psi.ArgumentList.Add(CliDllPath);
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start CLI process.");
        var stdOutTask = proc.StandardOutput.ReadToEndAsync();
        var stdErrTask = proc.StandardError.ReadToEndAsync();
        await proc.WaitForExitAsync();

        return (proc.ExitCode, await stdOutTask, await stdErrTask);
    }

    [Fact]
    public async Task Cli_NoArgsAndUnknownCommand_ReturnNonZeroUsageExitCodes()
    {
        var noArgs = await RunCliAsync();
        Assert.Equal(1, noArgs.ExitCode);
        Assert.Contains("Usage:", noArgs.StdErr, StringComparison.Ordinal);

        var unknown = await RunCliAsync("invalid-cmd");
        Assert.Equal(2, unknown.ExitCode);
        Assert.Contains("Unknown command", unknown.StdErr, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cli_ParseNativePdfToJsonFileAndMarkdownStdout_SucceedsOffline()
    {
        var outFile = Path.Combine(Path.GetTempPath(), $"ocria-cli-out-{Guid.NewGuid():N}.json");
        try
        {
            var jsonRun = await RunCliAsync(
                "parse",
                "--input", FixturePath("digital_multipage.pdf"),
                "--models", Path.GetTempPath(),
                "--pdf-mode", "native",
                "--format", "json",
                "--start-page", "1",
                "--end-page", "1",
                "--output", outFile);

            Assert.Equal(0, jsonRun.ExitCode);
            Assert.True(File.Exists(outFile));

            var parsed = OcriaDocumentJsonSerializer.Deserialize(await File.ReadAllTextAsync(outFile));
            Assert.Equal("1.0.0", parsed.SchemaVersion);
            Assert.Equal(1, parsed.PageCount);
            Assert.Contains("This page contains a native embedded PDF text layer.", parsed.NormalizedText, StringComparison.Ordinal);

            var mdRun = await RunCliAsync(
                "parse",
                "--input", FixturePath("digital_multipage.pdf"),
                "--models", Path.GetTempPath(),
                "--pdf-mode", "native",
                "--format", "markdown");

            Assert.Equal(0, mdRun.ExitCode);
            Assert.Contains("Ocria.NET Digital PDF Page 1", mdRun.StdOut, StringComparison.Ordinal);
            Assert.Contains("Ocria.NET Digital PDF Page 2", mdRun.StdOut, StringComparison.Ordinal);
        }
        finally
        {
            if (File.Exists(outFile))
            {
                File.Delete(outFile);
            }
        }
    }

    [Fact]
    public async Task Cli_MissingInputFile_ReturnsExitCode2()
    {
        var run = await RunCliAsync(
            "parse",
            "--input", Path.Combine(Path.GetTempPath(), $"nonexistent-{Guid.NewGuid():N}.pdf"),
            "--models", Path.GetTempPath());

        Assert.Equal(2, run.ExitCode);
        Assert.Contains("does not exist", run.StdErr, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Category", "RequiresModels")]
    public async Task Cli_ModelsVerifyAndRealTableParse_SucceedEndToEnd()
    {
        var modelDir = ResolveModelDirectory();

        var verify = await RunCliAsync("models", "verify", "--dir", modelDir);
        Assert.Equal(0, verify.ExitCode);
        Assert.Contains("Verified 14 artifacts", verify.StdOut, StringComparison.Ordinal);

        var parse = await RunCliAsync(
            "parse",
            "--input", FixturePath("table_sample.png"),
            "--models", modelDir,
            "--format", "markdown");

        Assert.Equal(0, parse.ExitCode);
        Assert.Contains("## Quarterly Summary Table", parse.StdOut, StringComparison.Ordinal);
        Assert.Contains("| Region | Quarter | Units | Status |", parse.StdOut, StringComparison.Ordinal);
        Assert.Contains("| West | Q3 2026 | 1510 | Review |", parse.StdOut, StringComparison.Ordinal);
    }
}
