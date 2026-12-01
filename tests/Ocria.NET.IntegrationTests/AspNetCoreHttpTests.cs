using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Ocria.NET.Serialization;
using Xunit;

namespace Ocria.NET.IntegrationTests;

public sealed class AspNetCoreHttpTests
{
    private static string FixturePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Ocria.NET.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Repository root not found.");
    }

    private static string ResolveAspNetCoreSampleDll()
    {
        var repoRoot = FindRepoRoot();
        var binDir = new DirectoryInfo(AppContext.BaseDirectory);
        var tfm = binDir.Name;
        var config = binDir.Parent?.Name ?? "Release";

        var candidate = Path.Combine(
            repoRoot,
            "samples",
            "AspNetCore",
            "bin",
            config,
            tfm,
            "Ocria.NET.Sample.AspNetCore.dll");

        if (!File.Exists(candidate))
        {
            throw new FileNotFoundException("Built ASP.NET Core sample DLL not found.", candidate);
        }

        return candidate;
    }

    private static string ResolveModelDirectory()
    {
        var env = Environment.GetEnvironmentVariable("OCRIA_MODEL_DIR");
        if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env))
        {
            return env;
        }

        var candidate = Path.Combine(FindRepoRoot(), ".ocria-cache", "ocria-nano-1");
        if (Directory.Exists(candidate))
        {
            return candidate;
        }

        throw new InvalidOperationException("OCRia-nano-1 model directory not found.");
    }

    private static int GetFreeLoopbackPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static async Task<(Process Server, string BaseUrl)> StartSampleServerAsync(string modelDir)
    {
        var port = GetFreeLoopbackPort();
        var baseUrl = $"http://127.0.0.1:{port}";
        var dll = ResolveAspNetCoreSampleDll();

        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        psi.ArgumentList.Add("--roll-forward");
        psi.ArgumentList.Add("Major");
        psi.ArgumentList.Add(dll);
        psi.Environment["ASPNETCORE_URLS"] = baseUrl;
        psi.Environment["OCRIA_MODEL_DIR"] = modelDir;
        psi.Environment["DOTNET_ENVIRONMENT"] = "Production";

        var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start ASP.NET Core sample.");

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            if (proc.HasExited)
            {
                var err = await proc.StandardError.ReadToEndAsync();
                throw new InvalidOperationException($"ASP.NET Core sample exited early ({proc.ExitCode}): {err}");
            }

            try
            {
                using var resp = await client.GetAsync($"{baseUrl}/health");
                if (resp.IsSuccessStatusCode)
                {
                    return (proc, baseUrl);
                }
            }
            catch
            {
                await Task.Delay(100);
            }
        }

        proc.Kill(entireProcessTree: true);
        throw new TimeoutException("Timed out waiting for ASP.NET Core sample /health endpoint.");
    }

    [Fact]
    public async Task AspNetCoreSample_HealthNativePdfAndTypedHttpErrors_WorkEndToEndOffline()
    {
        var (server, baseUrl) = await StartSampleServerAsync(Path.Combine(Path.GetTempPath(), $"ocria-unused-{Guid.NewGuid():N}"));
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };

            // 1. GET /health
            using (var healthResp = await client.GetAsync("/health"))
            {
                Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);
                var body = await healthResp.Content.ReadAsStringAsync();
                using var json = JsonDocument.Parse(body);
                Assert.Equal("ok", json.RootElement.GetProperty("status").GetString());
                Assert.Equal("1.0.0", json.RootElement.GetProperty("schemaVersion").GetString());
            }

            // 2. POST /parse (JSON) with native PDF
            var pdfBytes = await File.ReadAllBytesAsync(FixturePath("digital_multipage.pdf"));
            using (var content = new ByteArrayContent(pdfBytes))
            using (var resp = await client.PostAsync("/parse?format=json", content))
            {
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
                var parsed = OcriaDocumentJsonSerializer.Deserialize(await resp.Content.ReadAsStringAsync());
                Assert.Equal("1.0.0", parsed.SchemaVersion);
                Assert.Equal(2, parsed.PageCount);
                Assert.Contains("This page contains a native embedded PDF text layer.", parsed.NormalizedText, StringComparison.Ordinal);
            }

            // 3. POST /parse?format=markdown
            using (var content = new ByteArrayContent(pdfBytes))
            using (var resp = await client.PostAsync("/parse?format=markdown", content))
            {
                Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
                var md = await resp.Content.ReadAsStringAsync();
                Assert.Contains("Ocria.NET Digital PDF Page 1", md, StringComparison.Ordinal);
            }

            // 4. POST /parse with unsupported format -> 415 without leaking payload text
            using (var content = new ByteArrayContent(Encoding.UTF8.GetBytes("PRIVATE_API_SECRET_778899")))
            using (var resp = await client.PostAsync("/parse", content))
            {
                Assert.Equal(HttpStatusCode.UnsupportedMediaType, resp.StatusCode);
                var problem = await resp.Content.ReadAsStringAsync();
                Assert.Contains("UnsupportedFormat", problem, StringComparison.Ordinal);
                Assert.DoesNotContain("PRIVATE_API_SECRET", problem, StringComparison.Ordinal);
            }

            // 5. POST /parse with truncated PDF -> 422 Unprocessable Entity
            using (var content = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.7\n%corrupt")))
            using (var resp = await client.PostAsync("/parse", content))
            {
                Assert.Equal(HttpStatusCode.UnprocessableEntity, resp.StatusCode);
            }
        }
        finally
        {
            if (!server.HasExited)
            {
                server.Kill(entireProcessTree: true);
                await server.WaitForExitAsync();
            }

            server.Dispose();
        }
    }

    [Fact]
    [Trait("Category", "RequiresModels")]
    public async Task AspNetCoreSample_RealOcrTableUpload_ReturnsExactMarkdownTable()
    {
        var (server, baseUrl) = await StartSampleServerAsync(ResolveModelDirectory());
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(baseUrl) };
            var pngBytes = await File.ReadAllBytesAsync(FixturePath("table_sample.png"));

            using var content = new ByteArrayContent(pngBytes);
            using var resp = await client.PostAsync("/parse?format=markdown", content);

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var md = await resp.Content.ReadAsStringAsync();
            Assert.Contains("## Quarterly Summary Table", md, StringComparison.Ordinal);
            Assert.Contains("| Region | Quarter | Units | Status |", md, StringComparison.Ordinal);
            Assert.Contains("| North | Q1 2026 | 1240 | Active |", md, StringComparison.Ordinal);
        }
        finally
        {
            if (!server.HasExited)
            {
                server.Kill(entireProcessTree: true);
                await server.WaitForExitAsync();
            }

            server.Dispose();
        }
    }
}
