// Ported from run-llama/liteparse (crates/liteparse/src/table_model/features.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using Ocria.NET.Onnx.Imaging;

namespace Ocria.NET.Onnx.Layout;

/// <summary>
/// Detected horizontal and vertical ruling line segments on a page.
/// </summary>
public sealed record DetectedRulingLines
{
    /// <summary>
    /// Gets horizontal rules as <c>(Y, X0, X1)</c> in page coordinate units.
    /// </summary>
    public required IReadOnlyList<(float Y, float X0, float X1)> Horizontal { get; init; }

    /// <summary>
    /// Gets vertical rules as <c>(X, Y0, Y1)</c> in page coordinate units.
    /// </summary>
    public required IReadOnlyList<(float X, float Y0, float Y1)> Vertical { get; init; }
}

/// <summary>
/// Holds all six input tensors prepared for a single page execution of <c>tablenet.onnx</c>.
/// </summary>
public sealed record TableNetTensorInputs
{
    /// <summary>
    /// Gets the number of text units (<c>N</c>).
    /// </summary>
    public required int UnitCount { get; init; }

    /// <summary>
    /// Gets the flattened <c>feats</c> tensor of shape <c>[1, N, 68]</c>.
    /// </summary>
    public required float[] Feats { get; init; }

    /// <summary>
    /// Gets the <c>mask</c> tensor of shape <c>[1, N]</c> (all <see langword="true"/> for valid units).
    /// </summary>
    public required bool[] Mask { get; init; }

    /// <summary>
    /// Gets the flattened <c>pairf</c> ruling-line pair tensor of shape <c>[1, N, N, 2]</c>.
    /// </summary>
    public required float[] PairFeatures { get; init; }

    /// <summary>
    /// Gets the grey-ink <c>image</c> canvas tensor of shape <c>[1, 1, 1024, 1024]</c> where white = 0.0 and black = 1.0.
    /// </summary>
    public required float[] ImageCanvas { get; init; }

    /// <summary>
    /// Gets canvas-normalized unit boxes of shape <c>[1, N, 4]</c> (<c>[x0, y0, x1, y1]</c> fractions of the 1024x1024 canvas).
    /// </summary>
    public required float[] CanvasBoxes { get; init; }

    /// <summary>
    /// Gets the valid page extent on the 1024x1024 canvas as <c>[validWidth, validHeight]</c>.
    /// </summary>
    public required float[] ValidExtent { get; init; }
}

/// <summary>
/// Builds the 68-dimensional unit features, pairwise ruling-line features, and 1024x1024 image canvas for <c>tablenet.onnx</c>.
/// </summary>
public static class TableNetPreprocessor
{
    /// <summary>
    /// Maximum units submitted to <c>tablenet.onnx</c> (attention and pair matrices scale quadratically).
    /// </summary>
    public const int MaxUnits = 1500;

    private const int NumFourier = 8;
    private const int FeatureDim = TableNetModelContract.ExpectedFeatureDimension;
    private const int CanvasSide = TableNetModelContract.CanvasSide;
    private const byte DarkInkThreshold = 170;

    /// <summary>
    /// Prepares all six <c>tablenet.onnx</c> input tensors for the given page <paramref name="items"/> and optional raster <paramref name="pageImage"/>.
    /// </summary>
    /// <param name="items">Ordered text items on the page.</param>
    /// <param name="pageWidth">Page width in the same units as <paramref name="items"/> bounding boxes.</param>
    /// <param name="pageHeight">Page height in the same units as <paramref name="items"/> bounding boxes.</param>
    /// <param name="pageImage">Optional RGB/grayscale page raster used for ruling-line detection and the CNN image branch.</param>
    /// <returns>The prepared <see cref="TableNetTensorInputs"/>.</returns>
    public static TableNetTensorInputs Prepare(
        IReadOnlyList<TextItem> items,
        double pageWidth,
        double pageHeight,
        OcriaPixelBuffer? pageImage = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            throw new ArgumentException("At least one text item is required to build TableNet inputs.", nameof(items));
        }

        if (items.Count > MaxUnits)
        {
            throw new OcriaException(
                OcriaErrorCode.InputLimitExceeded,
                $"Page unit count ({items.Count}) exceeds TableNet maximum ({MaxUnits}).");
        }

        var wPg = (float)Math.Max(1.0, pageWidth);
        var hPg = (float)Math.Max(1.0, pageHeight);
        var n = items.Count;

        DetectedRulingLines? rules = null;
        float[] canvas;
        float validW;
        float validH;

        if (pageImage is not null)
        {
            var gray = OcriaImageOps.ToGray(pageImage);
            var scaleX = (float)(gray.Width / Math.Max(1.0, pageWidth));
            var scaleY = (float)(gray.Height / Math.Max(1.0, pageHeight));
            rules = DetectRulingLines(gray, scaleX, scaleY);
            (canvas, validW, validH) = BuildCanvas(gray);
        }
        else
        {
            canvas = new float[CanvasSide * CanvasSide];
            var maxSide = MathF.Max(wPg, hPg);
            validW = wPg / maxSide;
            validH = hPg / maxSide;
        }

        var boxes = new (float X0, float Y0, float X1, float Y1)[n];
        var heights = new float[n];
        var mids = new float[n];
        for (var i = 0; i < n; i++)
        {
            var b = items[i].Bounds;
            boxes[i] = ((float)b.X, (float)b.Y, (float)b.Right, (float)b.Bottom);
            heights[i] = MathF.Max(0.5f, (float)(b.Height / 1.4));
            mids[i] = (boxes[i].Y0 + boxes[i].Y1) * 0.5f;
        }

        var hm = Median(heights);
        if (hm <= 0f)
        {
            hm = 1f;
        }

        var unitRules = rules is not null ? ComputeUnitRuleFeatures(boxes, rules, heights) : null;
        var feats = new float[n * FeatureDim];

        for (var i = 0; i < n; i++)
        {
            var nRow = 0f;
            var gapL = 20f;
            var gapR = 20f;
            var lMax = float.NegativeInfinity;
            var rMin = float.PositiveInfinity;
            var hasL = false;
            var hasR = false;

            for (var j = 0; j < n; j++)
            {
                if (MathF.Abs(mids[j] - mids[i]) >= 0.5f * MathF.Max(heights[j], heights[i]))
                {
                    continue;
                }

                nRow += 1f;
                if (j == i)
                {
                    continue;
                }

                if (boxes[j].X1 <= boxes[i].X0 + (0.5f * heights[i]))
                {
                    hasL = true;
                    if (boxes[j].X1 > lMax)
                    {
                        lMax = boxes[j].X1;
                    }
                }

                if (boxes[j].X0 >= boxes[i].X1 - (0.5f * heights[i]))
                {
                    hasR = true;
                    if (boxes[j].X0 < rMin)
                    {
                        rMin = boxes[j].X0;
                    }
                }
            }

            if (hasL)
            {
                gapL = MathF.Min(20f, (boxes[i].X0 - lMax) / hm);
            }

            if (hasR)
            {
                gapR = MathF.Min(20f, (rMin - boxes[i].X1) / hm);
            }

            var cx = (boxes[i].X0 + boxes[i].X1) * 0.5f / wPg;
            var cy = (boxes[i].Y0 + boxes[i].Y1) * 0.5f / hPg;
            var text = items[i].NormalizedText;
            var len = (float)text.Length;
            var denom = MathF.Max(1f, len);

            var alphaCount = 0;
            var digitCount = 0;
            var upperCount = 0;
            foreach (var ch in text)
            {
                if (char.IsLetter(ch))
                {
                    alphaCount++;
                    if (char.IsUpper(ch))
                    {
                        upperCount++;
                    }
                }

                if (char.IsAsciiDigit(ch))
                {
                    digitCount++;
                }
            }

            var words = (float)text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
            var numeric = IsNumericText(text) ? 1f : 0f;
            var trimmedEnd = text.TrimEnd();
            var endPunct = trimmedEnd.Length > 0 && trimmedEnd[^1] is '.' or ':' or ';' or ',' ? 1f : 0f;

            var rowBase = i * FeatureDim;
            feats[rowBase + 0] = cx;
            feats[rowBase + 1] = cy;
            feats[rowBase + 2] = (boxes[i].X1 - boxes[i].X0) / wPg;
            feats[rowBase + 3] = (boxes[i].Y1 - boxes[i].Y0) / hPg;
            feats[rowBase + 4] = boxes[i].X0 / wPg;
            feats[rowBase + 5] = boxes[i].X1 / wPg;
            feats[rowBase + 6] = boxes[i].Y0 / hPg;
            feats[rowBase + 7] = boxes[i].Y1 / hPg;
            feats[rowBase + 8] = heights[i] / hm;
            feats[rowBase + 9] = MathF.Log(1f + len) / 5f;
            feats[rowBase + 10] = MathF.Log(1f + words) / 3f;
            feats[rowBase + 11] = digitCount / denom;
            feats[rowBase + 12] = alphaCount / denom;
            feats[rowBase + 13] = upperCount / MathF.Max(1f, alphaCount);
            feats[rowBase + 14] = numeric;
            feats[rowBase + 15] = endPunct;
            feats[rowBase + 16] = MathF.Log(1f + nRow) / 3f;
            feats[rowBase + 17] = gapL / 20f;
            feats[rowBase + 18] = gapR / 20f;
            feats[rowBase + 19] = 0f; // bold unknown
            feats[rowBase + 20] = 0f; // has_bold = false

            var k = 21;
            for (var q = 0; q < NumFourier; q++)
            {
                var fr = MathF.Pow(2f, q) * MathF.PI;
                feats[rowBase + k] = MathF.Sin(fr * cx);
                feats[rowBase + k + 1] = MathF.Cos(fr * cx);
                feats[rowBase + k + 2] = MathF.Sin(fr * cy);
                feats[rowBase + k + 3] = MathF.Cos(fr * cy);
                k += 4;
            }

            // 8 projection feature slots left 0 (absent)
            k += 8;

            if (unitRules is not null)
            {
                feats[rowBase + k] = unitRules[i].Above;
                feats[rowBase + k + 1] = unitRules[i].Below;
                feats[rowBase + k + 2] = unitRules[i].Left;
                feats[rowBase + k + 3] = unitRules[i].Right;
                feats[rowBase + k + 4] = 1f;
            }

            k += 5;
            feats[rowBase + k] = -1f;
            feats[rowBase + k + 1] = -1f;
        }

        var pairFeatures = rules is not null
            ? ComputePairRuleFeatures(boxes, rules)
            : new float[n * n * 2];

        var mask = new bool[n];
        Array.Fill(mask, true);

        var canvasBoxes = new float[n * 4];
        for (var i = 0; i < n; i++)
        {
            canvasBoxes[(i * 4) + 0] = Math.Clamp(boxes[i].X0 / wPg * validW, 0f, 1f);
            canvasBoxes[(i * 4) + 1] = Math.Clamp(boxes[i].Y0 / hPg * validH, 0f, 1f);
            canvasBoxes[(i * 4) + 2] = Math.Clamp(boxes[i].X1 / wPg * validW, 0f, 1f);
            canvasBoxes[(i * 4) + 3] = Math.Clamp(boxes[i].Y1 / hPg * validH, 0f, 1f);
        }

        return new TableNetTensorInputs
        {
            UnitCount = n,
            Feats = feats,
            Mask = mask,
            PairFeatures = pairFeatures,
            ImageCanvas = canvas,
            CanvasBoxes = canvasBoxes,
            ValidExtent = [validW, validH]
        };
    }

    /// <summary>
    /// Detects long horizontal and vertical dark-ink ruling lines from a grayscale raster image.
    /// </summary>
    /// <param name="gray">1-channel grayscale page image.</param>
    /// <param name="scaleX">Pixels per page-width unit.</param>
    /// <param name="scaleY">Pixels per page-height unit.</param>
    /// <returns>Detected ruling segments in page coordinate units.</returns>
    public static DetectedRulingLines DetectRulingLines(OcriaPixelBuffer gray, float scaleX, float scaleY)
    {
        ArgumentNullException.ThrowIfNull(gray);
        var w = gray.Width;
        var h = gray.Height;
        var data = gray.Data;
        var minH = Math.Max(15, (int)(w * 0.03f));
        var minV = Math.Max(15, (int)(h * 0.03f));
        var invX = 1f / MathF.Max(1e-6f, scaleX);
        var invY = 1f / MathF.Max(1e-6f, scaleY);

        var hRules = new List<(float Y, float X0, float X1)>();
        for (var y = 0; y < h; y++)
        {
            var rowBase = y * w;
            var x = 0;
            while (x < w)
            {
                if (data[rowBase + x] >= DarkInkThreshold)
                {
                    x++;
                    continue;
                }

                var start = x;
                while (x < w && data[rowBase + x] < DarkInkThreshold)
                {
                    x++;
                }

                if (x - start >= minH)
                {
                    MergeOrAddHorizontal(hRules, (y + 0.5f) * invY, start * invX, x * invX, 3.0f * invY);
                }
            }
        }

        var vRules = new List<(float X, float Y0, float Y1)>();
        for (var x = 0; x < w; x++)
        {
            var y = 0;
            while (y < h)
            {
                if (data[(y * w) + x] >= DarkInkThreshold)
                {
                    y++;
                    continue;
                }

                var start = y;
                while (y < h && data[(y * w) + x] < DarkInkThreshold)
                {
                    y++;
                }

                if (y - start >= minV)
                {
                    MergeOrAddVertical(vRules, (x + 0.5f) * invX, start * invY, y * invY, 3.0f * invX);
                }
            }
        }

        return new DetectedRulingLines { Horizontal = hRules, Vertical = vRules };
    }

    private static void MergeOrAddHorizontal(List<(float Y, float X0, float X1)> rules, float y, float x0, float x1, float yTol)
    {
        for (var i = rules.Count - 1; i >= 0; i--)
        {
            var r = rules[i];
            if (MathF.Abs(r.Y - y) <= yTol && r.X0 <= x1 + 2f && x0 <= r.X1 + 2f)
            {
                rules[i] = ((r.Y + y) * 0.5f, MathF.Min(r.X0, x0), MathF.Max(r.X1, x1));
                return;
            }
        }

        rules.Add((y, x0, x1));
    }

    private static void MergeOrAddVertical(List<(float X, float Y0, float Y1)> rules, float x, float y0, float y1, float xTol)
    {
        for (var i = rules.Count - 1; i >= 0; i--)
        {
            var r = rules[i];
            if (MathF.Abs(r.X - x) <= xTol && r.Y0 <= y1 + 2f && y0 <= r.Y1 + 2f)
            {
                rules[i] = ((r.X + x) * 0.5f, MathF.Min(r.Y0, y0), MathF.Max(r.Y1, y1));
                return;
            }
        }

        rules.Add((x, y0, y1));
    }

    private static (float[] Canvas, float ValidW, float ValidH) BuildCanvas(OcriaPixelBuffer gray)
    {
        var scale = (double)CanvasSide / Math.Max(gray.Width, gray.Height);
        var rw = Math.Clamp((int)Math.Round(gray.Width * scale, MidpointRounding.ToEven), 1, CanvasSide);
        var rh = Math.Clamp((int)Math.Round(gray.Height * scale, MidpointRounding.ToEven), 1, CanvasSide);
        var resized = scale < 1.0
            ? OcriaImageOps.ResizeArea(gray, rw, rh)
            : OcriaImageOps.ResizeLinear(gray, rw, rh);

        var canvas = new float[CanvasSide * CanvasSide];
        var src = resized.Data;
        for (var y = 0; y < rh; y++)
        {
            var srcRow = y * rw;
            var dstRow = y * CanvasSide;
            for (var x = 0; x < rw; x++)
            {
                canvas[dstRow + x] = (255f - src[srcRow + x]) / 255f;
            }
        }

        return (canvas, (float)rw / CanvasSide, (float)rh / CanvasSide);
    }

    private static (float Above, float Below, float Left, float Right)[] ComputeUnitRuleFeatures(
        (float X0, float Y0, float X1, float Y1)[] boxes,
        DetectedRulingLines rules,
        float[] heights)
    {
        var output = new (float Above, float Below, float Left, float Right)[boxes.Length];
        for (var i = 0; i < boxes.Length; i++)
        {
            var b = boxes[i];
            var hh = MathF.Max(0.5f, heights[i]);
            float above = 0f, below = 0f, left = 0f, right = 0f;

            foreach (var r in rules.Horizontal)
            {
                if (MathF.Min(b.X1, r.X1) - MathF.Max(b.X0, r.X0) <= 0f)
                {
                    continue;
                }

                var dAbove = b.Y0 - r.Y;
                var dBelow = r.Y - b.Y1;
                if (dAbove >= -0.3f * hh && dAbove < 1.5f * hh)
                {
                    above = 1f;
                }

                if (dBelow >= -0.3f * hh && dBelow < 1.5f * hh)
                {
                    below = 1f;
                }
            }

            foreach (var r in rules.Vertical)
            {
                if (MathF.Min(b.Y1, r.Y1) - MathF.Max(b.Y0, r.Y0) <= 0f)
                {
                    continue;
                }

                var dLeft = b.X0 - r.X;
                var dRight = r.X - b.X1;
                if (dLeft >= -0.3f * hh && dLeft < 2.0f * hh)
                {
                    left = 1f;
                }

                if (dRight >= -0.3f * hh && dRight < 2.0f * hh)
                {
                    right = 1f;
                }
            }

            output[i] = (above, below, left, right);
        }

        return output;
    }

    private static float[] ComputePairRuleFeatures(
        (float X0, float Y0, float X1, float Y1)[] boxes,
        DetectedRulingLines rules)
    {
        const float cap = 3.0f;
        var n = boxes.Length;
        var output = new float[n * n * 2];
        var cx = new float[n];
        var cy = new float[n];
        for (var i = 0; i < n; i++)
        {
            cx[i] = (boxes[i].X0 + boxes[i].X1) * 0.5f;
            cy[i] = (boxes[i].Y0 + boxes[i].Y1) * 0.5f;
        }

        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                if (rules.Horizontal.Count > 0)
                {
                    var lo = MathF.Min(cy[i], cy[j]);
                    var hi = MathF.Max(cy[i], cy[j]);
                    var count = 0;
                    foreach (var r in rules.Horizontal)
                    {
                        if (r.Y > lo && r.Y < hi &&
                            r.X0 <= boxes[i].X1 && r.X1 >= boxes[i].X0 &&
                            r.X0 <= boxes[j].X1 && r.X1 >= boxes[j].X0)
                        {
                            count++;
                        }
                    }

                    output[((i * n) + j) * 2] = MathF.Min(count, cap) / cap;
                }

                if (rules.Vertical.Count > 0)
                {
                    var lo = MathF.Min(cx[i], cx[j]);
                    var hi = MathF.Max(cx[i], cx[j]);
                    var count = 0;
                    foreach (var r in rules.Vertical)
                    {
                        if (r.X > lo && r.X < hi &&
                            r.Y0 <= boxes[i].Y1 && r.Y1 >= boxes[i].Y0 &&
                            r.Y0 <= boxes[j].Y1 && r.Y1 >= boxes[j].Y0)
                        {
                            count++;
                        }
                    }

                    output[(((i * n) + j) * 2) + 1] = MathF.Min(count, cap) / cap;
                }
            }
        }

        return output;
    }

    private static float Median(float[] values)
    {
        if (values.Length == 0)
        {
            return 0f;
        }

        var sorted = (float[])values.Clone();
        Array.Sort(sorted);
        var mid = sorted.Length / 2;
        return sorted.Length % 2 == 1
            ? sorted[mid]
            : (sorted[mid - 1] + sorted[mid]) * 0.5f;
    }

    private static bool IsNumericText(string text)
    {
        var i = 0;
        while (i < text.Length && (char.IsWhiteSpace(text[i]) || "([$€£¥+-–−±<>≤≥~".Contains(text[i])))
        {
            i++;
        }

        var start = i;
        while (i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] is '.' or ','))
        {
            i++;
        }

        if (i == start)
        {
            return false;
        }

        for (; i < text.Length; i++)
        {
            var ch = text[i];
            if (!("%)]*†‡§".Contains(ch) || char.IsAsciiLetter(ch)))
            {
                return false;
            }
        }

        return true;
    }
}
