// Ported from run-llama/liteparse (crates/liteparse/src/ocr/ocria/det.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using Ocria.NET.Onnx.Imaging;

namespace Ocria.NET.Onnx.Detection;

/// <summary>
/// Decodes <c>det.onnx</c> probability maps into ordered, merged text-line <see cref="TextQuad"/> instances.
/// </summary>
public static class DetectorPostprocessor
{
    private const float ShrinkRatio = 0.3f;

    /// <summary>
    /// Decodes a raw detector probability map into sorted, collinear-merged line quads in original image coordinates.
    /// </summary>
    /// <param name="raw">Raw detector inference output.</param>
    /// <param name="threshold">Pixel probability threshold (0.55 for OCRia-nano-1 v1.0.0).</param>
    /// <param name="minScore">Minimum component mean probability score (0.6).</param>
    /// <param name="mergeRatio">Collinear box merge threshold in line heights (0.6; 0 disables merging).</param>
    /// <returns>Ordered list of detected <see cref="TextQuad"/> instances.</returns>
    public static IReadOnlyList<TextQuad> Decode(
        DetectorRawOutput raw,
        float threshold,
        float minScore = OcriaDetector.DefaultMinScore,
        float mergeRatio = OcriaDetector.DefaultMergeRatio)
    {
        ArgumentNullException.ThrowIfNull(raw);

        var pw = raw.MapWidth;
        var ph = raw.MapHeight;
        var prob = raw.Probabilities;
        var mask = new bool[prob.Length];
        for (var i = 0; i < prob.Length; i++)
        {
            mask[i] = prob[i] > threshold;
        }

        var boxes = new List<TextQuad>();
        var stride = raw.Stride;
        var sx = raw.PreparedInput.ScaleX;
        var sy = raw.PreparedInput.ScaleY;
        var maxW = (float)raw.PreparedInput.OriginalWidth;
        var maxH = (float)raw.PreparedInput.OriginalHeight;

        foreach (var comp in OcriaImageOps.Components4(mask, pw, ph))
        {
            if (comp.Pixels.Count < 2)
            {
                continue;
            }

            double sum = 0.0;
            for (var i = 0; i < comp.Pixels.Count; i++)
            {
                var (px, py) = comp.Pixels[i];
                sum += prob[(py * pw) + px];
            }

            var mean = (float)(sum / comp.Pixels.Count);
            if (mean < minScore)
            {
                continue;
            }

            var rows = comp.Y1 - comp.Y0 + 1;
            var spanMin = new int[rows];
            var spanMax = new int[rows];
            Array.Fill(spanMin, int.MaxValue);

            foreach (var (px, py) in comp.Pixels)
            {
                var rIdx = py - comp.Y0;
                if (px < spanMin[rIdx])
                {
                    spanMin[rIdx] = px;
                }

                if (px > spanMax[rIdx])
                {
                    spanMax[rIdx] = px;
                }
            }

            var pts = new List<(float X, float Y)>(rows * 4);
            for (var i = 0; i < rows; i++)
            {
                if (spanMin[i] == int.MaxValue)
                {
                    continue;
                }

                float y = comp.Y0 + i;
                float x0 = spanMin[i];
                float x1 = spanMax[i] + 1;
                pts.Add((x0 * stride, y * stride));
                pts.Add((x0 * stride, (y + 1.0f) * stride));
                pts.Add((x1 * stride, y * stride));
                pts.Add((x1 * stride, (y + 1.0f) * stride));
            }

            var rect = OcriaImageOps.MinAreaRect(pts);
            var modAngle = (((rect.AngleDegrees + 90.0f) % 180.0f) + 180.0f) % 180.0f;
            var widthIsHorizontal = MathF.Abs(modAngle - 90.0f) < 45.0f;
            var kernelH = widthIsHorizontal ? rect.Height : rect.Width;
            var lineH = kernelH / (1.0f - (2.0f * ShrinkRatio));
            var d = ShrinkRatio * lineH;

            var expanded = rect with
            {
                Width = rect.Width + (2.0f * d),
                Height = rect.Height + (2.0f * d)
            };

            var corners = OcriaImageOps.BoxPoints(expanded);
            for (var i = 0; i < 4; i++)
            {
                var ux = Math.Clamp((float)(corners[i].X / sx), 0f, maxW);
                var uy = Math.Clamp((float)(corners[i].Y / sy), 0f, maxH);
                corners[i] = (ux, uy);
            }

            boxes.Add(OrderQuad(corners));
        }

        if (mergeRatio > 0.0f && boxes.Count >= 2)
        {
            boxes = MergeCollinear(boxes, mergeRatio);
        }

        SortReading(boxes);
        return boxes;
    }

    /// <summary>
    /// Orders four arbitrary rectangle corners into [TopLeft, TopRight, BottomRight, BottomLeft] along the long axis.
    /// </summary>
    /// <param name="corners">Four unordered corners.</param>
    /// <returns>The canonically ordered <see cref="TextQuad"/>.</returns>
    public static TextQuad OrderQuad((float X, float Y)[] corners)
    {
        ArgumentNullException.ThrowIfNull(corners);

        var cx = (corners[0].X + corners[1].X + corners[2].X + corners[3].X) * 0.25f;
        var cy = (corners[0].Y + corners[1].Y + corners[2].Y + corners[3].Y) * 0.25f;
        var e1x = corners[1].X - corners[0].X;
        var e1y = corners[1].Y - corners[0].Y;
        var e2x = corners[2].X - corners[1].X;
        var e2y = corners[2].Y - corners[1].Y;

        var useE1 = Norm(e1x, e1y) >= Norm(e2x, e2y);
        var ux = useE1 ? e1x : e2x;
        var uy = useE1 ? e1y : e2y;
        var n = Norm(ux, uy) + 1e-6f;
        ux /= n;
        uy /= n;
        if (ux < 0.0f)
        {
            ux = -ux;
            uy = -uy;
        }

        var vx = -uy;
        var vy = ux;
        Span<float> a = stackalloc float[4];
        Span<float> b = stackalloc float[4];
        for (var i = 0; i < 4; i++)
        {
            a[i] = ((corners[i].X - cx) * ux) + ((corners[i].Y - cy) * uy);
            b[i] = ((corners[i].X - cx) * vx) + ((corners[i].Y - cy) * vy);
        }

        int tl = 0, tr = 0, br = 0, bl = 0;
        for (var i = 1; i < 4; i++)
        {
            if (a[i] + b[i] < a[tl] + b[tl])
            {
                tl = i;
            }

            if (a[i] - b[i] > a[tr] - b[tr])
            {
                tr = i;
            }

            if (a[i] + b[i] > a[br] + b[br])
            {
                br = i;
            }

            if (a[i] - b[i] < a[bl] - b[bl])
            {
                bl = i;
            }
        }

        return new TextQuad(corners[tl], corners[tr], corners[br], corners[bl]);
    }

    /// <summary>
    /// Joins near-horizontal collinear quads whose gap is within <paramref name="gapMultiplier"/> line heights.
    /// </summary>
    /// <param name="boxes">Input ordered quads.</param>
    /// <param name="gapMultiplier">Maximum horizontal gap in multiples of mean line height.</param>
    /// <returns>Merged list of <see cref="TextQuad"/> instances.</returns>
    public static List<TextQuad> MergeCollinear(IReadOnlyList<TextQuad> boxes, float gapMultiplier)
    {
        const float maxTilt = 0.35f;
        const float maxPerp = 0.35f;
        const float minHRatio = 0.6f;
        const float maxDAngle = 0.07f;

        var n = boxes.Count;
        if (n < 2)
        {
            return [.. boxes];
        }

        var centers = new (float X, float Y)[n];
        var u = new (float X, float Y)[n];
        var v = new (float X, float Y)[n];
        var len = new float[n];
        var hgt = new float[n];
        var flat = new bool[n];

        for (var i = 0; i < n; i++)
        {
            var q = boxes[i];
            centers[i] = (
                (q.TopLeft.X + q.TopRight.X + q.BottomRight.X + q.BottomLeft.X) * 0.25f,
                (q.TopLeft.Y + q.TopRight.Y + q.BottomRight.Y + q.BottomLeft.Y) * 0.25f);
            var dx = q.TopRight.X - q.TopLeft.X;
            var dy = q.TopRight.Y - q.TopLeft.Y;
            var l = MathF.Max(Norm(dx, dy), 1e-3f);
            u[i] = (dx / l, dy / l);
            v[i] = (-u[i].Y, u[i].X);
            len[i] = l;
            hgt[i] = MathF.Max(Norm(q.BottomLeft.X - q.TopLeft.X, q.BottomLeft.Y - q.TopLeft.Y), 1e-3f);
            flat[i] = MathF.Abs(u[i].Y) <= maxTilt && len[i] >= 0.5f * hgt[i];
        }

        var cosMin = 1.0f - (maxDAngle * maxDAngle * 0.5f);
        var right = new int[n];
        Array.Fill(right, -1);
        var leftBestGap = new float[n];
        Array.Fill(leftBestGap, float.PositiveInfinity);
        var leftBestIdx = new int[n];
        Array.Fill(leftBestIdx, -1);

        for (var a = 0; a < n; a++)
        {
            if (!flat[a])
            {
                continue;
            }

            var bestGap = float.PositiveInfinity;
            var bestB = -1;

            for (var b = 0; b < n; b++)
            {
                if (a == b || !flat[b])
                {
                    continue;
                }

                var dx = centers[b].X - centers[a].X;
                var dy = centers[b].Y - centers[a].Y;
                var along = (dx * u[a].X) + (dy * u[a].Y);
                var perp = MathF.Abs((dx * v[a].X) + (dy * v[a].Y));
                var hm = (hgt[a] + hgt[b]) * 0.5f;
                var g = along - ((len[a] + len[b]) * 0.5f);

                var ok = along > 0.0f
                         && MathF.Min(hgt[a], hgt[b]) / MathF.Max(hgt[a], hgt[b]) >= minHRatio
                         && MathF.Abs((u[a].X * u[b].X) + (u[a].Y * u[b].Y)) >= cosMin
                         && perp <= maxPerp * hm
                         && g <= gapMultiplier * hm
                         && g >= -0.5f * MathF.Min(len[a], len[b]);

                if (ok)
                {
                    if (g < bestGap)
                    {
                        bestGap = g;
                        bestB = b;
                    }

                    if (g < leftBestGap[b])
                    {
                        leftBestGap[b] = g;
                        leftBestIdx[b] = a;
                    }
                }
            }

            right[a] = bestB;
        }

        var nxt = new int[n];
        Array.Fill(nxt, -1);
        var hasPrev = new bool[n];
        for (var a = 0; a < n; a++)
        {
            var b = right[a];
            if (b >= 0 && leftBestIdx[b] == a)
            {
                nxt[a] = b;
                hasPrev[b] = true;
            }
        }

        var output = new List<TextQuad>(n);
        var seen = new bool[n];

        for (var a = 0; a < n; a++)
        {
            if (hasPrev[a] || seen[a])
            {
                continue;
            }

            var chain = new List<int> { a };
            seen[a] = true;
            while (true)
            {
                var next = nxt[chain[^1]];
                if (next < 0 || seen[next])
                {
                    break;
                }

                chain.Add(next);
                seen[next] = true;
            }

            if (chain.Count == 1)
            {
                output.Add(boxes[a]);
                continue;
            }

            var longest = chain[0];
            for (var i = 1; i < chain.Count; i++)
            {
                if (len[chain[i]] > len[longest])
                {
                    longest = chain[i];
                }
            }

            var pts = new List<(float X, float Y)>(chain.Count * 4);
            float sumX = 0f, sumY = 0f;
            foreach (var idx in chain)
            {
                var corners = boxes[idx].Corners;
                for (var c = 0; c < 4; c++)
                {
                    pts.Add(corners[c]);
                    sumX += corners[c].X;
                    sumY += corners[c].Y;
                }
            }

            var cx = sumX / pts.Count;
            var cy = sumY / pts.Count;
            var ua = u[longest];
            var va = v[longest];
            float a0 = float.PositiveInfinity, a1 = float.NegativeInfinity;
            float b0 = float.PositiveInfinity, b1 = float.NegativeInfinity;

            foreach (var p in pts)
            {
                var dx = p.X - cx;
                var dy = p.Y - cy;
                var pa = (dx * ua.X) + (dy * ua.Y);
                var pb = (dx * va.X) + (dy * va.Y);
                if (pa < a0)
                {
                    a0 = pa;
                }

                if (pa > a1)
                {
                    a1 = pa;
                }

                if (pb < b0)
                {
                    b0 = pb;
                }

                if (pb > b1)
                {
                    b1 = pb;
                }
            }

            (float X, float Y) At(float s, float t) =>
                (cx + (ua.X * s) + (va.X * t), cy + (ua.Y * s) + (va.Y * t));

            output.Add(OrderQuad([At(a0, b0), At(a1, b0), At(a1, b1), At(a0, b1)]));
        }

        for (var i = 0; i < n; i++)
        {
            if (!seen[i])
            {
                output.Add(boxes[i]);
            }
        }

        return output;
    }

    /// <summary>
    /// Sorts quads in reading-ish order: 8 px vertical row band, then left edge.
    /// </summary>
    /// <param name="boxes">List to sort in place.</param>
    public static void SortReading(List<TextQuad> boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);

        var indexed = boxes
            .Select(static (q, idx) => (Quad: q, Index: idx))
            .OrderBy(static x => Math.Round(MinY(x.Quad) / 8.0, MidpointRounding.ToEven))
            .ThenBy(static x => MinX(x.Quad))
            .ThenBy(static x => x.Index)
            .Select(static x => x.Quad)
            .ToList();

        boxes.Clear();
        boxes.AddRange(indexed);
    }

    private static float MinY(TextQuad q) =>
        MathF.Min(MathF.Min(q.TopLeft.Y, q.TopRight.Y), MathF.Min(q.BottomRight.Y, q.BottomLeft.Y));

    private static float MinX(TextQuad q) =>
        MathF.Min(MathF.Min(q.TopLeft.X, q.TopRight.X), MathF.Min(q.BottomRight.X, q.BottomLeft.X));

    private static float Norm(float x, float y) => MathF.Sqrt((x * x) + (y * y));
}
