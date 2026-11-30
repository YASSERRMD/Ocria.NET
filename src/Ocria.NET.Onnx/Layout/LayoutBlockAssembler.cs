using System.Globalization;

namespace Ocria.NET.Onnx.Layout;

/// <summary>
/// Associates page <see cref="TextItem"/> elements with structural <see cref="LayoutBlock"/> regions using TableNet predictions.
/// </summary>
public static class LayoutBlockAssembler
{
    /// <summary>
    /// Builds ordered <see cref="LayoutBlock"/> records associating every page <see cref="TextItem"/> with its structural block.
    /// </summary>
    /// <param name="pageIndex">Zero-based page index.</param>
    /// <param name="items">Ordered text items on the page.</param>
    /// <param name="decoded">Decoded TableNet predictions and pair probabilities.</param>
    /// <param name="tables">Extracted tables on the page.</param>
    /// <param name="sameBlockThreshold">Threshold for the optional <c>same_block</c> pair head (default 0.5).</param>
    /// <returns>Ordered read-only list of <see cref="LayoutBlock"/> records.</returns>
    public static IReadOnlyList<LayoutBlock> AssembleBlocks(
        int pageIndex,
        IReadOnlyList<TextItem> items,
        TableNetDecodedPage decoded,
        IReadOnlyList<TableResult> tables,
        float sameBlockThreshold = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(decoded);
        ArgumentNullException.ThrowIfNull(tables);

        if (items.Count == 0)
        {
            return [];
        }

        var tableItemIds = new HashSet<string>(StringComparer.Ordinal);
        var rawBlocks = new List<(LayoutBlockKind Kind, BoundingBox Bounds, int FirstOrder, IReadOnlyList<string> ItemIds)>();

        foreach (var table in tables)
        {
            var ids = table.Cells.SelectMany(static c => c.TextItemIds).Distinct(StringComparer.Ordinal).ToArray();
            if (ids.Length == 0)
            {
                continue;
            }

            foreach (var id in ids)
            {
                tableItemIds.Add(id);
            }

            var matching = items.Where(it => tableItemIds.Contains(it.Id) && ids.Contains(it.Id)).ToArray();
            var firstOrder = matching.Length > 0 ? matching.Min(static it => it.ReadingOrderIndex) : 0;
            var bounds = table.Bounds ?? UnionBounds(matching.Select(static it => it.Bounds));

            rawBlocks.Add((LayoutBlockKind.Table, bounds, firstOrder, ids));
        }

        // Collect remaining non-table unit indices.
        var nonTableIndices = new List<int>();
        for (var i = 0; i < items.Count; i++)
        {
            if (!tableItemIds.Contains(items[i].Id))
            {
                nonTableIndices.Add(i);
            }
        }

        if (nonTableIndices.Count > 0)
        {
            var groups = GroupNonTableUnits(nonTableIndices, items, decoded, sameBlockThreshold);
            foreach (var group in groups)
            {
                group.Sort((a, b) => items[a].ReadingOrderIndex.CompareTo(items[b].ReadingOrderIndex));
                var kind = SelectDominantKind(group, items, decoded);
                var bounds = UnionBounds(group.Select(idx => items[idx].Bounds));
                var firstOrder = items[group[0]].ReadingOrderIndex;
                var ids = group.Select(idx => items[idx].Id).ToArray();
                rawBlocks.Add((kind, bounds, firstOrder, ids));
            }
        }

        rawBlocks.Sort(static (a, b) => a.FirstOrder.CompareTo(b.FirstOrder));

        var result = new List<LayoutBlock>(rawBlocks.Count);
        for (var i = 0; i < rawBlocks.Count; i++)
        {
            var b = rawBlocks[i];
            result.Add(new LayoutBlock
            {
                Id = string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-blk{i}"),
                PageIndex = pageIndex,
                Kind = b.Kind,
                Bounds = b.Bounds,
                ReadingOrderIndex = i,
                TextItemIds = b.ItemIds
            });
        }

        return result;
    }

    private static List<List<int>> GroupNonTableUnits(
        List<int> indices,
        IReadOnlyList<TextItem> items,
        TableNetDecodedPage decoded,
        float threshold)
    {
        var hasSameBlockHead = decoded.PairHeadCount > TableNetPostprocessor.HeadSameBlock;
        var count = indices.Count;
        var parent = Enumerable.Range(0, count).ToArray();

        int Find(int x)
        {
            while (parent[x] != x)
            {
                parent[x] = parent[parent[x]];
                x = parent[x];
            }

            return x;
        }

        void Union(int a, int b)
        {
            var ra = Find(a);
            var rb = Find(b);
            if (ra != rb)
            {
                parent[rb] = ra;
            }
        }

        for (var i = 0; i < count; i++)
        {
            var ui = indices[i];
            var kindI = decoded.UnitPredictions[ui].PredictedKind;
            for (var j = i + 1; j < count; j++)
            {
                var uj = indices[j];
                var kindJ = decoded.UnitPredictions[uj].PredictedKind;
                if (kindI != kindJ)
                {
                    continue;
                }

                if (hasSameBlockHead)
                {
                    if (decoded.GetPairProbability(TableNetPostprocessor.HeadSameBlock, ui, uj) > threshold)
                    {
                        Union(i, j);
                    }
                }
                else
                {
                    var bi = items[ui].Bounds;
                    var bj = items[uj].Bounds;
                    var vGap = Math.Max(bj.Y - bi.Bottom, bi.Y - bj.Bottom);
                    var maxH = Math.Max(bi.Height, bj.Height);
                    if (vGap <= 1.2 * maxH)
                    {
                        Union(i, j);
                    }
                }
            }
        }

        var groups = new Dictionary<int, List<int>>();
        for (var i = 0; i < count; i++)
        {
            var root = Find(i);
            if (!groups.TryGetValue(root, out var list))
            {
                list = [];
                groups[root] = list;
            }

            list.Add(indices[i]);
        }

        return [.. groups.Values];
    }

    private static LayoutBlockKind SelectDominantKind(
        List<int> group,
        IReadOnlyList<TextItem> items,
        TableNetDecodedPage decoded)
    {
        var weights = new Dictionary<LayoutBlockKind, double>();
        foreach (var idx in group)
        {
            var pred = decoded.UnitPredictions[idx];
            var kind = pred.PredictedKind == LayoutBlockKind.Table ? LayoutBlockKind.Paragraph : pred.PredictedKind;
            var w = Math.Max(1, items[idx].NormalizedText.Length) * Math.Max(0.1, pred.BestClassProbability);
            weights[kind] = weights.TryGetValue(kind, out var existing) ? existing + w : w;
        }

        return weights.OrderByDescending(static kv => kv.Value).First().Key;
    }

    private static BoundingBox UnionBounds(IEnumerable<BoundingBox> boxes)
    {
        var minX = double.PositiveInfinity;
        var minY = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var maxY = double.NegativeInfinity;

        foreach (var b in boxes)
        {
            if (b.X < minX)
            {
                minX = b.X;
            }

            if (b.Y < minY)
            {
                minY = b.Y;
            }

            if (b.Right > maxX)
            {
                maxX = b.Right;
            }

            if (b.Bottom > maxY)
            {
                maxY = b.Bottom;
            }
        }

        return double.IsFinite(minX)
            ? new BoundingBox(minX, minY, Math.Max(0d, maxX - minX), Math.Max(0d, maxY - minY))
            : new BoundingBox(0, 0, 0, 0);
    }
}
