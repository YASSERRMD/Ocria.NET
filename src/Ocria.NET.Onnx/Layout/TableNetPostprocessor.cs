namespace Ocria.NET.Onnx.Layout;

/// <summary>
/// Per-unit decoded probabilities from <c>tablenet.onnx</c>.
/// </summary>
public sealed record UnitLayoutPrediction
{
    /// <summary>
    /// Gets the zero-based unit index matching the input <see cref="TextItem"/> order.
    /// </summary>
    public required int UnitIndex { get; init; }

    /// <summary>
    /// Gets the sigmoid probability that this unit belongs to a table.
    /// </summary>
    public required float InTableProbability { get; init; }

    /// <summary>
    /// Gets the sigmoid probability that this unit is a table header cell.
    /// </summary>
    public required float HeaderProbability { get; init; }

    /// <summary>
    /// Gets the highest-probability upstream layout class index (0..12).
    /// </summary>
    public required int BestClassIndex { get; init; }

    /// <summary>
    /// Gets the mapped SDK <see cref="LayoutBlockKind"/>.
    /// </summary>
    public required LayoutBlockKind PredictedKind { get; init; }

    /// <summary>
    /// Gets the softmax probability of <see cref="BestClassIndex"/>.
    /// </summary>
    public required float BestClassProbability { get; init; }
}

/// <summary>
/// A connected cluster of unit indices predicted to belong to the same table.
/// </summary>
public sealed record TableCandidateCluster
{
    /// <summary>
    /// Gets the sorted unit indices belonging to this table cluster.
    /// </summary>
    public required IReadOnlyList<int> UnitIndices { get; init; }
}

/// <summary>
/// Decoded probabilities and table clusters extracted from <see cref="TableNetRawLogits"/>.
/// </summary>
public sealed record TableNetDecodedPage
{
    /// <summary>
    /// Gets per-unit predictions aligned 1:1 with the input units.
    /// </summary>
    public required IReadOnlyList<UnitLayoutPrediction> UnitPredictions { get; init; }

    /// <summary>
    /// Gets the connected table clusters discovered on the page.
    /// </summary>
    public required IReadOnlyList<TableCandidateCluster> TableClusters { get; init; }

    /// <summary>
    /// Gets the symmetrized pairwise probabilities indexed by <c>head * N * N + i * N + j</c>.
    /// Heads: 0=same_table, 1=same_row, 2=same_col, 3=same_cell, 4=same_block (if present).
    /// </summary>
    public required float[] SymmetrizedPairProbabilities { get; init; }

    /// <summary>
    /// Gets the number of pair heads present.
    /// </summary>
    public required int PairHeadCount { get; init; }

    /// <summary>
    /// Gets the number of units (<c>N</c>).
    /// </summary>
    public required int UnitCount { get; init; }

    /// <summary>
    /// Returns the symmetrized pairwise probability for (<paramref name="head"/>, <paramref name="i"/>, <paramref name="j"/>).
    /// </summary>
    /// <param name="head">Pair head index (0..PairHeadCount-1).</param>
    /// <param name="i">First unit index.</param>
    /// <param name="j">Second unit index.</param>
    /// <returns>Probability in [0, 1].</returns>
    public float GetPairProbability(int head, int i, int j) =>
        SymmetrizedPairProbabilities[(((head * UnitCount) + i) * UnitCount) + j];
}

/// <summary>
/// Converts raw <c>tablenet.onnx</c> logits into calibrated probabilities, layout class predictions, and table clusters.
/// </summary>
public static class TableNetPostprocessor
{
    /// <summary>
    /// Pair head index for same-table affinity.
    /// </summary>
    public const int HeadSameTable = 0;

    /// <summary>
    /// Pair head index for same-row affinity.
    /// </summary>
    public const int HeadSameRow = 1;

    /// <summary>
    /// Pair head index for same-column affinity.
    /// </summary>
    public const int HeadSameCol = 2;

    /// <summary>
    /// Pair head index for same-cell affinity.
    /// </summary>
    public const int HeadSameCell = 3;

    /// <summary>
    /// Optional fifth pair head index for same-layout-block affinity.
    /// </summary>
    public const int HeadSameBlock = 4;

    /// <summary>
    /// Decodes <see cref="TableNetRawLogits"/> into per-unit predictions, symmetrized pair probabilities, and connected table clusters.
    /// </summary>
    /// <param name="logits">Raw logits from <c>tablenet.onnx</c>.</param>
    /// <param name="tableThreshold">Sigmoid threshold for table membership and same-table links (default 0.5).</param>
    /// <returns>The decoded <see cref="TableNetDecodedPage"/>.</returns>
    public static TableNetDecodedPage Decode(TableNetRawLogits logits, float tableThreshold = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(logits);

        var n = logits.UnitCount;
        var pHeads = logits.PairHeadCount;
        var cCount = logits.ClassCount;
        var unitPreds = new UnitLayoutPrediction[n];

        for (var i = 0; i < n; i++)
        {
            var inTable = Sigmoid(logits.NodeLogits[i * 2]);
            var isHeader = Sigmoid(logits.NodeLogits[(i * 2) + 1]);

            var bestCls = 0;
            var bestProb = 0f;
            if (cCount > 0 && logits.ClassLogits.Length >= (i + 1) * cCount)
            {
                var probs = Softmax(logits.ClassLogits, i * cCount, cCount);
                for (var c = 0; c < probs.Length; c++)
                {
                    if (probs[c] > bestProb)
                    {
                        bestProb = probs[c];
                        bestCls = c;
                    }
                }
            }

            unitPreds[i] = new UnitLayoutPrediction
            {
                UnitIndex = i,
                InTableProbability = inTable,
                HeaderProbability = isHeader,
                BestClassIndex = bestCls,
                PredictedKind = TableNetModelContract.MapBlockClass(bestCls),
                BestClassProbability = bestProb
            };
        }

        var symPair = new float[pHeads * n * n];
        for (var h = 0; h < pHeads; h++)
        {
            var headBase = h * n * n;
            for (var i = 0; i < n; i++)
            {
                symPair[headBase + (i * n) + i] = 1f;
                for (var j = i + 1; j < n; j++)
                {
                    var avgLogit = 0.5f * (logits.PairLogits[headBase + (i * n) + j] + logits.PairLogits[headBase + (j * n) + i]);
                    var prob = Sigmoid(avgLogit);
                    symPair[headBase + (i * n) + j] = prob;
                    symPair[headBase + (j * n) + i] = prob;
                }
            }
        }

        var parent = Enumerable.Range(0, n).ToArray();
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

        for (var i = 0; i < n; i++)
        {
            if (unitPreds[i].InTableProbability <= tableThreshold)
            {
                continue;
            }

            for (var j = i + 1; j < n; j++)
            {
                if (unitPreds[j].InTableProbability <= tableThreshold)
                {
                    continue;
                }

                if (symPair[(i * n) + j] > tableThreshold)
                {
                    Union(i, j);
                }
            }
        }

        var groups = new Dictionary<int, List<int>>();
        for (var i = 0; i < n; i++)
        {
            if (unitPreds[i].InTableProbability <= tableThreshold)
            {
                continue;
            }

            var root = Find(i);
            if (!groups.TryGetValue(root, out var list))
            {
                list = [];
                groups[root] = list;
            }

            list.Add(i);
        }

        var clusters = groups.Values
            .Where(static g => g.Count >= 2)
            .OrderBy(static g => g[0])
            .Select(static g => new TableCandidateCluster { UnitIndices = g })
            .ToList();

        return new TableNetDecodedPage
        {
            UnitPredictions = unitPreds,
            TableClusters = clusters,
            SymmetrizedPairProbabilities = symPair,
            PairHeadCount = pHeads,
            UnitCount = n
        };
    }

    internal static float Sigmoid(float x) =>
        x >= 0f
            ? 1f / (1f + MathF.Exp(-x))
            : MathF.Exp(x) / (1f + MathF.Exp(x));

    private static float[] Softmax(float[] logits, int offset, int count)
    {
        var max = float.NegativeInfinity;
        for (var i = 0; i < count; i++)
        {
            if (logits[offset + i] > max)
            {
                max = logits[offset + i];
            }
        }

        var exp = new float[count];
        var sum = 0f;
        for (var i = 0; i < count; i++)
        {
            exp[i] = MathF.Exp(logits[offset + i] - max);
            sum += exp[i];
        }

        for (var i = 0; i < count; i++)
        {
            exp[i] /= MathF.Max(sum, 1e-12f);
        }

        return exp;
    }
}
