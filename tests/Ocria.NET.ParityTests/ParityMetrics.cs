using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ocria.NET.ParityTests;

public sealed record BenchmarkCorpusManifest
{
    [JsonPropertyName("schemaVersion")]
    public required string SchemaVersion { get; init; }

    [JsonPropertyName("corpusId")]
    public required string CorpusId { get; init; }

    [JsonPropertyName("license")]
    public required string License { get; init; }

    [JsonPropertyName("documents")]
    public required IReadOnlyList<BenchmarkCorpusDocument> Documents { get; init; }
}

public sealed record BenchmarkCorpusDocument
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("fileName")]
    public required string FileName { get; init; }

    [JsonPropertyName("format")]
    public required string Format { get; init; }

    [JsonPropertyName("sha256")]
    public required string Sha256 { get; init; }

    [JsonPropertyName("pageCount")]
    public required int PageCount { get; init; }

    [JsonPropertyName("scripts")]
    public required IReadOnlyList<string> Scripts { get; init; }

    [JsonPropertyName("mode")]
    public required string Mode { get; init; }

    [JsonPropertyName("expectedText")]
    public required string ExpectedText { get; init; }

    [JsonPropertyName("maxCer")]
    public double? MaxCer { get; init; }

    [JsonPropertyName("maxWer")]
    public double? MaxWer { get; init; }

    [JsonPropertyName("expectedSupported")]
    public required bool ExpectedSupported { get; init; }

    [JsonPropertyName("expectedTable")]
    public ExpectedTableSpec? ExpectedTable { get; init; }
}

public sealed record ExpectedTableSpec
{
    [JsonPropertyName("rowCount")]
    public required int RowCount { get; init; }

    [JsonPropertyName("columnCount")]
    public required int ColumnCount { get; init; }

    [JsonPropertyName("rows")]
    public required IReadOnlyList<IReadOnlyList<string>> Rows { get; init; }
}

public sealed record TableAccuracyScore(
    int ExpectedRows,
    int ActualRows,
    int ExpectedColumns,
    int ActualColumns,
    int ExactCellMatches,
    int ExpectedCellCount,
    int ActualCellCount,
    double CellPrecision,
    double CellRecall,
    double CellF1,
    double MeanCellCer);

public static class ParityMetrics
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static BenchmarkCorpusManifest LoadCorpusManifest()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "corpus-manifest.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<BenchmarkCorpusManifest>(json, JsonOptions)
            ?? throw new InvalidOperationException("Failed to deserialize corpus-manifest.json.");
    }

    public static string FixturePath(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

    public static string ComputeFileSha256(string path)
    {
        using var stream = File.OpenRead(path);
        var hash = SHA256.HashData(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string NormalizeForComparison(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', parts);
    }

    public static double ComputeCer(string reference, string hypothesis)
    {
        var refNorm = NormalizeForComparison(reference);
        var hypNorm = NormalizeForComparison(hypothesis);
        if (refNorm.Length == 0)
        {
            return hypNorm.Length == 0 ? 0.0 : 1.0;
        }

        var distance = LevenshteinDistance(refNorm.AsSpan(), hypNorm.AsSpan());
        return (double)distance / refNorm.Length;
    }

    public static double ComputeWer(string reference, string hypothesis)
    {
        var refWords = NormalizeForComparison(reference).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hypWords = NormalizeForComparison(hypothesis).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (refWords.Length == 0)
        {
            return hypWords.Length == 0 ? 0.0 : 1.0;
        }

        var distance = LevenshteinDistance(refWords, hypWords);
        return (double)distance / refWords.Length;
    }

    public static TableAccuracyScore EvaluateTable(ExpectedTableSpec expected, TableResult actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        var actualGrid = new Dictionary<(int Row, int Col), string>();
        foreach (var cell in actual.Cells)
        {
            var key = (cell.RowIndex, cell.ColumnIndex);
            var text = NormalizeForComparison(cell.NormalizedText);
            actualGrid[key] = actualGrid.TryGetValue(key, out var existing)
                ? $"{existing} {text}"
                : text;
        }

        var exactMatches = 0;
        var expectedCount = 0;
        var cerSum = 0.0;

        for (var r = 0; r < expected.Rows.Count; r++)
        {
            for (var c = 0; c < expected.Rows[r].Count; c++)
            {
                expectedCount++;
                var expText = NormalizeForComparison(expected.Rows[r][c]);
                var actText = actualGrid.GetValueOrDefault((r, c), string.Empty);
                if (string.Equals(expText, actText, StringComparison.Ordinal))
                {
                    exactMatches++;
                }

                cerSum += ComputeCer(expText, actText);
            }
        }

        var actualCount = actualGrid.Count;
        var precision = actualCount > 0 ? (double)exactMatches / actualCount : 0.0;
        var recall = expectedCount > 0 ? (double)exactMatches / expectedCount : 0.0;
        var f1 = (precision + recall) > 0.0 ? (2.0 * precision * recall) / (precision + recall) : 0.0;
        var meanCer = expectedCount > 0 ? cerSum / expectedCount : 0.0;

        return new TableAccuracyScore(
            expected.RowCount,
            actual.RowCount,
            expected.ColumnCount,
            actual.ColumnCount,
            exactMatches,
            expectedCount,
            actualCount,
            precision,
            recall,
            f1,
            meanCer);
    }

    public static int LevenshteinDistance(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
    {
        if (a.Length == 0)
        {
            return b.Length;
        }

        if (b.Length == 0)
        {
            return a.Length;
        }

        var prev = new int[b.Length + 1];
        var curr = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            prev[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                curr[j] = Math.Min(
                    Math.Min(curr[j - 1] + 1, prev[j] + 1),
                    prev[j - 1] + cost);
            }

            (prev, curr) = (curr, prev);
        }

        return prev[b.Length];
    }

    public static int LevenshteinDistance(string[] a, string[] b)
    {
        if (a.Length == 0)
        {
            return b.Length;
        }

        if (b.Length == 0)
        {
            return a.Length;
        }

        var prev = new int[b.Length + 1];
        var curr = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++)
        {
            prev[j] = j;
        }

        for (var i = 1; i <= a.Length; i++)
        {
            curr[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = string.Equals(a[i - 1], b[j - 1], StringComparison.Ordinal) ? 0 : 1;
                curr[j] = Math.Min(
                    Math.Min(curr[j - 1] + 1, prev[j] + 1),
                    prev[j - 1] + cost);
            }

            (prev, curr) = (curr, prev);
        }

        return prev[b.Length];
    }

    public static string ResolveModelDirectory()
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
}
