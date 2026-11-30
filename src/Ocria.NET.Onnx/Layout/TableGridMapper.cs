using System.Globalization;

namespace Ocria.NET.Onnx.Layout;

/// <summary>
/// Maps decoded TableNet table clusters into structured <see cref="TableResult"/> grids with rows, columns, headers, and cell spans.
/// </summary>
public static class TableGridMapper
{
    /// <summary>
    /// Converts all <see cref="TableCandidateCluster"/> instances in <paramref name="decoded"/> into immutable <see cref="TableResult"/> records.
    /// </summary>
    /// <param name="pageIndex">Zero-based page index.</param>
    /// <param name="items">Page text items aligned with <paramref name="decoded"/> unit indices.</param>
    /// <param name="decoded">Decoded TableNet probabilities and clusters.</param>
    /// <param name="pairThreshold">Pairwise affinity threshold for row, column, and cell grouping (default 0.5).</param>
    /// <returns>Ordered list of extracted <see cref="TableResult"/> instances.</returns>
    public static IReadOnlyList<TableResult> MapTables(
        int pageIndex,
        IReadOnlyList<TextItem> items,
        TableNetDecodedPage decoded,
        float pairThreshold = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(decoded);

        var tables = new List<TableResult>(decoded.TableClusters.Count);

        for (var tIdx = 0; tIdx < decoded.TableClusters.Count; tIdx++)
        {
            var cluster = decoded.TableClusters[tIdx];
            var table = BuildTable(pageIndex, tIdx, cluster.UnitIndices, items, decoded, pairThreshold);
            if (table is not null)
            {
                tables.Add(table);
            }
        }

        return tables;
    }

    private static TableResult? BuildTable(
        int pageIndex,
        int tableIndex,
        IReadOnlyList<int> unitIndices,
        IReadOnlyList<TextItem> items,
        TableNetDecodedPage decoded,
        float pairThreshold)
    {
        if (unitIndices.Count < 2)
        {
            return null;
        }

        // Cluster units into rows (same_row) and columns (same_col) using union-find.
        var rowGroups = ClusterByHead(unitIndices, decoded, TableNetPostprocessor.HeadSameRow, pairThreshold);
        var colGroups = ClusterByHead(unitIndices, decoded, TableNetPostprocessor.HeadSameCol, pairThreshold);

        if (rowGroups.Count == 0 || colGroups.Count == 0)
        {
            return null;
        }

        // Sort rows top-to-bottom and columns left-to-right by mean bounding box centers.
        rowGroups.Sort((a, b) =>
        {
            var ay = a.Average(idx => items[idx].Bounds.Y + (items[idx].Bounds.Height * 0.5));
            var by = b.Average(idx => items[idx].Bounds.Y + (items[idx].Bounds.Height * 0.5));
            return ay.CompareTo(by);
        });

        colGroups.Sort((a, b) =>
        {
            var ax = a.Average(idx => items[idx].Bounds.X + (items[idx].Bounds.Width * 0.5));
            var bx = b.Average(idx => items[idx].Bounds.X + (items[idx].Bounds.Width * 0.5));
            return ax.CompareTo(bx);
        });

        var unitToRow = new Dictionary<int, int>(unitIndices.Count);
        for (var r = 0; r < rowGroups.Count; r++)
        {
            foreach (var u in rowGroups[r])
            {
                unitToRow[u] = r;
            }
        }

        var unitToCol = new Dictionary<int, int>(unitIndices.Count);
        for (var c = 0; c < colGroups.Count; c++)
        {
            foreach (var u in colGroups[c])
            {
                unitToCol[u] = c;
            }
        }

        // Group units into cells using same_cell head OR identical (row, col) coordinates.
        var cellGroups = ClusterCells(unitIndices, unitToRow, unitToCol, decoded, pairThreshold);

        var cells = new List<TableCell>(cellGroups.Count);
        foreach (var cellUnits in cellGroups)
        {
            cellUnits.Sort((a, b) => items[a].ReadingOrderIndex.CompareTo(items[b].ReadingOrderIndex));

            var minRow = cellUnits.Min(u => unitToRow[u]);
            var maxRow = cellUnits.Max(u => unitToRow[u]);
            var minCol = cellUnits.Min(u => unitToCol[u]);
            var maxCol = cellUnits.Max(u => unitToCol[u]);

            var rowSpan = maxRow - minRow + 1;
            var colSpan = maxCol - minCol + 1;

            var isHeader = cellUnits.Average(u => decoded.UnitPredictions[u].HeaderProbability) > pairThreshold;
            var cellBounds = UnionBounds(cellUnits.Select(u => items[u].Bounds));
            var rawText = string.Join(' ', cellUnits.Select(u => items[u].RawText));
            var normText = string.Join(' ', cellUnits.Select(u => items[u].NormalizedText));
            var itemIds = cellUnits.Select(u => items[u].Id).ToArray();

            cells.Add(new TableCell
            {
                Id = string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-tbl{tableIndex}-r{minRow}-c{minCol}"),
                RowIndex = minRow,
                ColumnIndex = minCol,
                RowSpan = rowSpan,
                ColumnSpan = colSpan,
                IsHeader = isHeader,
                Bounds = cellBounds,
                RawText = rawText,
                NormalizedText = normText,
                TextItemIds = itemIds
            });
        }

        cells.Sort(static (a, b) =>
        {
            var rCmp = a.RowIndex.CompareTo(b.RowIndex);
            return rCmp != 0 ? rCmp : a.ColumnIndex.CompareTo(b.ColumnIndex);
        });

        var tableBounds = UnionBounds(unitIndices.Select(u => items[u].Bounds));

        return new TableResult
        {
            Id = string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-tbl{tableIndex}"),
            PageIndex = pageIndex,
            Bounds = tableBounds,
            RowCount = rowGroups.Count,
            ColumnCount = colGroups.Count,
            SupportsCellSpans = true,
            Cells = cells
        };
    }

    private static List<List<int>> ClusterByHead(
        IReadOnlyList<int> unitIndices,
        TableNetDecodedPage decoded,
        int pairHead,
        float threshold)
    {
        var count = unitIndices.Count;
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

        for (var i = 0; i < count; i++)
        {
            for (var j = i + 1; j < count; j++)
            {
                if (decoded.GetPairProbability(pairHead, unitIndices[i], unitIndices[j]) > threshold)
                {
                    var ri = Find(i);
                    var rj = Find(j);
                    if (ri != rj)
                    {
                        parent[rj] = ri;
                    }
                }
            }
        }

        var map = new Dictionary<int, List<int>>();
        for (var i = 0; i < count; i++)
        {
            var root = Find(i);
            if (!map.TryGetValue(root, out var list))
            {
                list = [];
                map[root] = list;
            }

            list.Add(unitIndices[i]);
        }

        return [.. map.Values];
    }

    private static List<List<int>> ClusterCells(
        IReadOnlyList<int> unitIndices,
        Dictionary<int, int> unitToRow,
        Dictionary<int, int> unitToCol,
        TableNetDecodedPage decoded,
        float threshold)
    {
        var count = unitIndices.Count;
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

        for (var i = 0; i < count; i++)
        {
            for (var j = i + 1; j < count; j++)
            {
                var ui = unitIndices[i];
                var uj = unitIndices[j];
                var sameGridSlot = unitToRow[ui] == unitToRow[uj] && unitToCol[ui] == unitToCol[uj];
                var sameCellPred = decoded.GetPairProbability(TableNetPostprocessor.HeadSameCell, ui, uj) > threshold;

                if (sameGridSlot || sameCellPred)
                {
                    var ri = Find(i);
                    var rj = Find(j);
                    if (ri != rj)
                    {
                        parent[rj] = ri;
                    }
                }
            }
        }

        var map = new Dictionary<int, List<int>>();
        for (var i = 0; i < count; i++)
        {
            var root = Find(i);
            if (!map.TryGetValue(root, out var list))
            {
                list = [];
                map[root] = list;
            }

            list.Add(unitIndices[i]);
        }

        return [.. map.Values];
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

        return new BoundingBox(minX, minY, Math.Max(0d, maxX - minX), Math.Max(0d, maxY - minY));
    }
}
