using System.Globalization;
using System.Text;
using Ocria.NET.Onnx.Routing;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Input candidate representing a recognized text line prior to reading-order assembly.
/// </summary>
public sealed record RecognizedLineCandidate
{
    /// <summary>
    /// Gets the raw recognized text.
    /// </summary>
    public required string RawText { get; init; }

    /// <summary>
    /// Gets the normalized recognized text.
    /// </summary>
    public required string NormalizedText { get; init; }

    /// <summary>
    /// Gets the axis-aligned bounding box in page coordinates.
    /// </summary>
    public required BoundingBox Bounds { get; init; }

    /// <summary>
    /// Gets the recognition confidence in [0.0, 1.0], or <see langword="null"/> when unavailable.
    /// </summary>
    public double? Confidence { get; init; }

    /// <summary>
    /// Gets the routed script group for this line.
    /// </summary>
    public required OcriaScriptGroup Script { get; init; }
}

/// <summary>
/// Reconstructs visual rows, direction-aware reading order (LTR and RTL), stable item IDs, and page text.
/// </summary>
public static class ReadingOrderReconstructor
{
    /// <summary>
    /// Orders <paramref name="candidates"/> into direction-aware reading order and emits immutable <see cref="TextItem"/> records.
    /// </summary>
    /// <param name="pageIndex">Zero-based page index.</param>
    /// <param name="candidates">Recognized text line candidates on the page.</param>
    /// <returns>Ordered <see cref="TextItem"/> list together with assembled raw and normalized page text.</returns>
    public static (IReadOnlyList<TextItem> Items, string RawText, string NormalizedText) Reconstruct(
        int pageIndex,
        IReadOnlyList<RecognizedLineCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (candidates.Count == 0)
        {
            return ([], string.Empty, string.Empty);
        }

        var sortedByY = candidates
            .OrderBy(static c => c.Bounds.Y + (c.Bounds.Height * 0.5))
            .ThenBy(static c => c.Bounds.X)
            .ToList();

        // Cluster vertically overlapping candidates into logical visual rows.
        var rows = new List<List<RecognizedLineCandidate>>();
        foreach (var candidate in sortedByY)
        {
            List<RecognizedLineCandidate>? targetRow = null;
            foreach (var row in rows)
            {
                if (BelongsToRow(row, candidate))
                {
                    targetRow = row;
                    break;
                }
            }

            if (targetRow is null)
            {
                rows.Add([candidate]);
            }
            else
            {
                targetRow.Add(candidate);
            }
        }

        // Order rows top-to-bottom by average center Y.
        rows.Sort(static (a, b) =>
        {
            var ay = a.Average(static x => x.Bounds.Y + (x.Bounds.Height * 0.5));
            var by = b.Average(static x => x.Bounds.Y + (x.Bounds.Height * 0.5));
            return ay.CompareTo(by);
        });

        var items = new List<TextItem>(candidates.Count);
        var rawBuilder = new StringBuilder();
        var normBuilder = new StringBuilder();
        var orderIndex = 0;

        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            var combinedRowText = string.Join(' ', row.Select(static x => x.NormalizedText));
            var isRtlRow = RtlBidiReorderer.IsRtlText(combinedRowText);

            row.Sort((a, b) => isRtlRow
                ? b.Bounds.Right.CompareTo(a.Bounds.Right)
                : a.Bounds.X.CompareTo(b.Bounds.X));

            var lineId = string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-l{rowIndex}");
            if (rowIndex > 0)
            {
                rawBuilder.Append('\n');
                normBuilder.Append('\n');
            }

            for (var i = 0; i < row.Count; i++)
            {
                var c = row[i];
                if (i > 0)
                {
                    rawBuilder.Append(' ');
                    normBuilder.Append(' ');
                }

                rawBuilder.Append(c.RawText);
                normBuilder.Append(c.NormalizedText);

                items.Add(new TextItem
                {
                    Id = string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-t{orderIndex}"),
                    PageIndex = pageIndex,
                    RawText = c.RawText,
                    NormalizedText = c.NormalizedText,
                    Bounds = c.Bounds,
                    ReadingOrderIndex = orderIndex,
                    Confidence = c.Confidence,
                    Script = ScriptRoutingPolicy.ToScriptLabel(c.Script),
                    LineId = lineId
                });
                orderIndex++;
            }
        }

        return (items, rawBuilder.ToString(), normBuilder.ToString());
    }

    private static bool BelongsToRow(List<RecognizedLineCandidate> row, RecognizedLineCandidate candidate)
    {
        var rowTop = row.Min(static x => x.Bounds.Y);
        var rowBottom = row.Max(static x => x.Bounds.Bottom);
        var overlap = Math.Min(rowBottom, candidate.Bounds.Bottom) - Math.Max(rowTop, candidate.Bounds.Y);
        var minHeight = Math.Max(1.0, Math.Min(rowBottom - rowTop, candidate.Bounds.Height));
        return overlap >= 0.45 * minHeight;
    }
}
