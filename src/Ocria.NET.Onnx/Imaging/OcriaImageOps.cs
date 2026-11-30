// Ported from run-llama/liteparse (crates/liteparse/src/ocr/ocria/img.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

namespace Ocria.NET.Onnx.Imaging;

/// <summary>
/// Represents a 4-connected component of a binary segmentation mask.
/// </summary>
public sealed class ConnectedComponent
{
    /// <summary>
    /// Gets or sets the minimum X coordinate in mask cells.
    /// </summary>
    public int X0 { get; set; } = int.MaxValue;

    /// <summary>
    /// Gets or sets the minimum Y coordinate in mask cells.
    /// </summary>
    public int Y0 { get; set; } = int.MaxValue;

    /// <summary>
    /// Gets or sets the maximum X coordinate in mask cells.
    /// </summary>
    public int X1 { get; set; }

    /// <summary>
    /// Gets or sets the maximum Y coordinate in mask cells.
    /// </summary>
    public int Y1 { get; set; }

    /// <summary>
    /// Gets the list of (X, Y) mask coordinates belonging to this component.
    /// </summary>
    public List<(int X, int Y)> Pixels { get; } = [];
}

/// <summary>
/// Represents a minimum-area rotated bounding rectangle.
/// </summary>
/// <param name="CenterX">Center X coordinate.</param>
/// <param name="CenterY">Center Y coordinate.</param>
/// <param name="Width">Width along the primary axis.</param>
/// <param name="Height">Height along the normal axis.</param>
/// <param name="AngleDegrees">Primary axis angle in degrees.</param>
public readonly record struct RotatedRect(float CenterX, float CenterY, float Width, float Height, float AngleDegrees);

/// <summary>
/// Portable OpenCV-compatible image resampling, perspective warping, connected components, and minimum-area rectangle primitives
/// matching the OCRia-nano-1 reference pipeline.
/// </summary>
public static class OcriaImageOps
{
    private const int ResizeBits = 11;
    private const int ResizeOne = 1 << ResizeBits;
    private const int InterBits = 5;
    private const int InterTab = 1 << InterBits;
    private const int RemapScale = 1 << 15;

    private static readonly Lazy<int[][]> BicubicTable = new(BuildBicubicTable);

    /// <summary>
    /// Converts an RGB pixel buffer to grayscale using OpenCV's 14-bit fixed-point BT.601 weights.
    /// </summary>
    /// <param name="image">Input RGB or grayscale buffer.</param>
    /// <returns>A 1-channel grayscale <see cref="OcriaPixelBuffer"/>.</returns>
    public static OcriaPixelBuffer ToGray(OcriaPixelBuffer image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.Channels == 1)
        {
            return new OcriaPixelBuffer(image.Width, image.Height, 1, (byte[])image.Data.Clone());
        }

        var pixelCount = image.Width * image.Height;
        var gray = new byte[pixelCount];
        var src = image.Data;
        for (var i = 0; i < pixelCount; i++)
        {
            var s = i * 3;
            var v = (uint)((src[s] * 4899) + (src[s + 1] * 9617) + (src[s + 2] * 1868) + (1 << 13));
            gray[i] = (byte)(v >> 14);
        }

        return new OcriaPixelBuffer(image.Width, image.Height, 1, gray);
    }

    /// <summary>
    /// Rotates <paramref name="image"/> counter-clockwise by <paramref name="quarterTurnsCcw"/> quarter turns (matching <c>np.rot90</c>).
    /// </summary>
    /// <param name="image">Input buffer.</param>
    /// <param name="quarterTurnsCcw">Number of 90-degree counter-clockwise turns.</param>
    /// <returns>Rotated <see cref="OcriaPixelBuffer"/>.</returns>
    public static OcriaPixelBuffer Rot90CounterClockwise(OcriaPixelBuffer image, int quarterTurnsCcw)
    {
        ArgumentNullException.ThrowIfNull(image);
        var k = ((quarterTurnsCcw % 4) + 4) % 4;
        if (k == 0)
        {
            return new OcriaPixelBuffer(image.Width, image.Height, image.Channels, (byte[])image.Data.Clone());
        }

        var ch = image.Channels;
        if (k == 1)
        {
            var outW = image.Height;
            var outH = image.Width;
            var data = new byte[image.Data.Length];
            for (var i = 0; i < outH; i++)
            {
                for (var j = 0; j < outW; j++)
                {
                    var sx = image.Width - 1 - i;
                    var sy = j;
                    var dstOffset = ((i * outW) + j) * ch;
                    var srcOffset = ((sy * image.Width) + sx) * ch;
                    Buffer.BlockCopy(image.Data, srcOffset, data, dstOffset, ch);
                }
            }

            return new OcriaPixelBuffer(outW, outH, ch, data);
        }

        if (k == 2)
        {
            var data = new byte[image.Data.Length];
            for (var y = 0; y < image.Height; y++)
            {
                for (var x = 0; x < image.Width; x++)
                {
                    var dstOffset = ((y * image.Width) + x) * ch;
                    var srcOffset = (((image.Height - 1 - y) * image.Width) + (image.Width - 1 - x)) * ch;
                    Buffer.BlockCopy(image.Data, srcOffset, data, dstOffset, ch);
                }
            }

            return new OcriaPixelBuffer(image.Width, image.Height, ch, data);
        }

        return Rot90CounterClockwise(Rot90CounterClockwise(image, 1), 2);
    }

    /// <summary>
    /// Resizes <paramref name="image"/> using OpenCV-compatible bilinear interpolation (<c>INTER_LINEAR</c>).
    /// </summary>
    /// <param name="image">Input buffer.</param>
    /// <param name="targetWidth">Target width in pixels.</param>
    /// <param name="targetHeight">Target height in pixels.</param>
    /// <returns>Resized <see cref="OcriaPixelBuffer"/>.</returns>
    public static OcriaPixelBuffer ResizeLinear(OcriaPixelBuffer image, int targetWidth, int targetHeight)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (targetWidth == image.Width && targetHeight == image.Height)
        {
            return new OcriaPixelBuffer(image.Width, image.Height, image.Channels, (byte[])image.Data.Clone());
        }

        return ResizeLinearTaps(image, targetWidth, targetHeight, areaUpscale: false);
    }

    /// <summary>
    /// Resizes <paramref name="image"/> using OpenCV-compatible area interpolation (<c>INTER_AREA</c>).
    /// </summary>
    /// <param name="image">Input buffer.</param>
    /// <param name="targetWidth">Target width in pixels.</param>
    /// <param name="targetHeight">Target height in pixels.</param>
    /// <returns>Resized <see cref="OcriaPixelBuffer"/>.</returns>
    public static OcriaPixelBuffer ResizeArea(OcriaPixelBuffer image, int targetWidth, int targetHeight)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (targetWidth == image.Width && targetHeight == image.Height)
        {
            return new OcriaPixelBuffer(image.Width, image.Height, image.Channels, (byte[])image.Data.Clone());
        }

        var scaleX = (double)image.Width / targetWidth;
        var scaleY = (double)image.Height / targetHeight;
        if (scaleX < 1.0 || scaleY < 1.0)
        {
            return ResizeLinearTaps(image, targetWidth, targetHeight, areaUpscale: true);
        }

        var ch = image.Channels;
        var isx = Math.Round(scaleX);
        var isy = Math.Round(scaleY);
        if (Math.Abs(scaleX - isx) < double.Epsilon && Math.Abs(scaleY - isy) < double.Epsilon)
        {
            var kx = (int)isx;
            var ky = (int)isy;
            var area = (uint)(kx * ky);
            var outData = new byte[targetWidth * targetHeight * ch];
            for (var dy = 0; dy < targetHeight; dy++)
            {
                for (var dx = 0; dx < targetWidth; dx++)
                {
                    for (var c = 0; c < ch; c++)
                    {
                        uint sum = 0;
                        for (var yy = 0; yy < ky; yy++)
                        {
                            for (var xx = 0; xx < kx; xx++)
                            {
                                sum += image.At((dx * kx) + xx, (dy * ky) + yy, c);
                            }
                        }

                        var v = area == 4
                            ? (sum + 2) >> 2
                            : (uint)CvRound(sum * (double)(1.0f / area));
                        outData[(((dy * targetWidth) + dx) * ch) + c] = (byte)Math.Min(v, 255u);
                    }
                }
            }

            return new OcriaPixelBuffer(targetWidth, targetHeight, ch, outData);
        }

        var xTabs = BuildAreaTab(image.Width, targetWidth, scaleX);
        var flatX = new List<(int DstOffset, int SrcOffset, float Weight)>();
        for (var dx = 0; dx < xTabs.Length; dx++)
        {
            foreach (var (sx, alpha) in xTabs[dx])
            {
                flatX.Add((dx * ch, sx * ch, alpha));
            }
        }

        var yTabs = BuildAreaTab(image.Height, targetHeight, scaleY);
        var outBytes = new byte[targetWidth * targetHeight * ch];
        var srcRowLen = image.Width * ch;
        var dstRowLen = targetWidth * ch;
        var hBuf = new float[dstRowLen];
        var vSum = new float[dstRowLen];
        var cachedRow = -1;

        for (var dy = 0; dy < targetHeight; dy++)
        {
            Array.Clear(vSum);
            foreach (var (sy, beta) in yTabs[dy])
            {
                if (cachedRow != sy)
                {
                    Array.Clear(hBuf);
                    var rowBase = sy * srcRowLen;
                    for (var k = 0; k < flatX.Count; k++)
                    {
                        var (dOff, sOff, alpha) = flatX[k];
                        for (var c = 0; c < ch; c++)
                        {
                            hBuf[dOff + c] += image.Data[rowBase + sOff + c] * alpha;
                        }
                    }

                    cachedRow = sy;
                }

                for (var i = 0; i < dstRowLen; i++)
                {
                    vSum[i] += hBuf[i] * beta;
                }
            }

            var outBase = dy * dstRowLen;
            for (var i = 0; i < dstRowLen; i++)
            {
                outBytes[outBase + i] = (byte)Math.Clamp(CvRound(vSum[i]), 0, 255);
            }
        }

        return new OcriaPixelBuffer(targetWidth, targetHeight, ch, outBytes);
    }

    /// <summary>
    /// Computes the 3x3 perspective homography matrix mapping four source corners to four destination corners.
    /// </summary>
    /// <param name="src">Four source corners (length 4).</param>
    /// <param name="dst">Four destination corners (length 4).</param>
    /// <returns>Row-major 9-element homography matrix.</returns>
    public static double[] PerspectiveTransform((float X, float Y)[] src, (float X, float Y)[] dst)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(dst);

        var a = new double[8][];
        for (var i = 0; i < 4; i++)
        {
            double x = src[i].X;
            double y = src[i].Y;
            double u = dst[i].X;
            double v = dst[i].Y;
            a[i] = [x, y, 1.0, 0.0, 0.0, 0.0, -x * u, -y * u, u];
            a[i + 4] = [0.0, 0.0, 0.0, x, y, 1.0, -x * v, -y * v, v];
        }

        for (var col = 0; col < 8; col++)
        {
            var piv = col;
            var bestAbs = Math.Abs(a[col][col]);
            for (var r = col + 1; r < 8; r++)
            {
                var candidate = Math.Abs(a[r][col]);
                if (candidate > bestAbs)
                {
                    bestAbs = candidate;
                    piv = r;
                }
            }

            (a[col], a[piv]) = (a[piv], a[col]);
            var diag = a[col][col];
            if (Math.Abs(diag) < 1e-300)
            {
                continue;
            }

            for (var r = 0; r < 8; r++)
            {
                if (r == col)
                {
                    continue;
                }

                var factor = a[r][col] / diag;
                if (factor != 0.0)
                {
                    for (var k = col; k < 9; k++)
                    {
                        a[r][k] -= factor * a[col][k];
                    }
                }
            }
        }

        var m = new double[9];
        for (var i = 0; i < 8; i++)
        {
            m[i] = a[i][i] != 0.0 ? a[i][8] / a[i][i] : 0.0;
        }

        m[8] = 1.0;
        return m;
    }

    /// <summary>
    /// Applies bicubic perspective warping (<c>INTER_CUBIC</c>, <c>BORDER_REPLICATE</c>) matching OpenCV.
    /// </summary>
    /// <param name="image">Source image.</param>
    /// <param name="homography">3x3 forward homography matrix.</param>
    /// <param name="width">Output width in pixels.</param>
    /// <param name="height">Output height in pixels.</param>
    /// <returns>The warped <see cref="OcriaPixelBuffer"/>.</returns>
    public static OcriaPixelBuffer WarpPerspectiveCubic(OcriaPixelBuffer image, double[] homography, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(homography);

        var inv = Invert3x3(homography);
        var tab = BicubicTable.Value;
        var ch = image.Channels;
        var outData = new byte[width * height * ch];
        long sw = image.Width;
        long sh = image.Height;
        Span<int> cols = stackalloc int[4];
        Span<long> sums = stackalloc long[4];

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                double xf = x;
                double yf = y;
                var x0 = (inv[0] * xf) + (inv[1] * yf) + inv[2];
                var y0 = (inv[3] * xf) + (inv[4] * yf) + inv[5];
                var ww = (inv[6] * xf) + (inv[7] * yf) + inv[8];
                ww = ww != 0.0 ? InterTab / ww : 0.0;

                var fx = Math.Clamp(x0 * ww, int.MinValue, int.MaxValue);
                var fy = Math.Clamp(y0 * ww, int.MinValue, int.MaxValue);
                var xi = CvRound(fx);
                var yi = CvRound(fy);
                var sx = xi >> InterBits;
                var sy = yi >> InterBits;
                var tabIdx = (int)(((yi & (InterTab - 1)) * InterTab) + (xi & (InterTab - 1)));
                var wt = tab[tabIdx];

                var inside = sx >= 1 && sy >= 1 && sx + 2 < sw && sy + 2 < sh;
                for (var j = 0; j < 4; j++)
                {
                    cols[j] = inside
                        ? (int)(sx - 1 + j)
                        : (int)Math.Clamp(sx - 1 + j, 0, sw - 1);
                }

                sums.Clear();
                for (var i = 0; i < 4; i++)
                {
                    var yy = inside
                        ? (int)(sy - 1 + i)
                        : (int)Math.Clamp(sy - 1 + i, 0, sh - 1);
                    var rowBase = yy * image.Width * ch;
                    for (var j = 0; j < 4; j++)
                    {
                        long wv = wt[(i * 4) + j];
                        var pxBase = rowBase + (cols[j] * ch);
                        for (var c = 0; c < ch; c++)
                        {
                            sums[c] += image.Data[pxBase + c] * wv;
                        }
                    }
                }

                var outOffset = ((y * width) + x) * ch;
                for (var c = 0; c < ch; c++)
                {
                    outData[outOffset + c] = (byte)Math.Clamp((sums[c] + (1 << 14)) >> 15, 0, 255);
                }
            }
        }

        return new OcriaPixelBuffer(width, height, ch, outData);
    }

    /// <summary>
    /// Extracts 4-connected components from a row-major boolean mask.
    /// </summary>
    /// <param name="mask">Boolean mask of length <c>width * height</c>.</param>
    /// <param name="width">Mask width.</param>
    /// <param name="height">Mask height.</param>
    /// <returns>List of discovered <see cref="ConnectedComponent"/> instances.</returns>
    public static List<ConnectedComponent> Components4(bool[] mask, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(mask);

        var total = width * height;
        var seen = new bool[total];
        var result = new List<ConnectedComponent>();
        var stack = new Stack<int>();

        for (var start = 0; start < total; start++)
        {
            if (!mask[start] || seen[start])
            {
                continue;
            }

            seen[start] = true;
            stack.Push(start);
            var comp = new ConnectedComponent();

            while (stack.Count > 0)
            {
                var p = stack.Pop();
                var x = p % width;
                var y = p / width;
                if (x < comp.X0)
                {
                    comp.X0 = x;
                }

                if (y < comp.Y0)
                {
                    comp.Y0 = y;
                }

                if (x > comp.X1)
                {
                    comp.X1 = x;
                }

                if (y > comp.Y1)
                {
                    comp.Y1 = y;
                }

                comp.Pixels.Add((x, y));

                if (x > 0 && mask[p - 1] && !seen[p - 1])
                {
                    seen[p - 1] = true;
                    stack.Push(p - 1);
                }

                if (x + 1 < width && mask[p + 1] && !seen[p + 1])
                {
                    seen[p + 1] = true;
                    stack.Push(p + 1);
                }

                if (y > 0 && mask[p - width] && !seen[p - width])
                {
                    seen[p - width] = true;
                    stack.Push(p - width);
                }

                if (y + 1 < height && mask[p + width] && !seen[p + width])
                {
                    seen[p + width] = true;
                    stack.Push(p + width);
                }
            }

            result.Add(comp);
        }

        return result;
    }

    /// <summary>
    /// Computes the minimum-area enclosing rotated rectangle of a 2D point set via convex hull rotating edges.
    /// </summary>
    /// <param name="points">Input 2D points.</param>
    /// <returns>The minimum-area <see cref="RotatedRect"/>.</returns>
    public static RotatedRect MinAreaRect(IReadOnlyList<(float X, float Y)> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
        {
            return default;
        }

        var sorted = new List<(double X, double Y)>(points.Count);
        for (var i = 0; i < points.Count; i++)
        {
            sorted.Add((points[i].X, points[i].Y));
        }

        sorted.Sort(static (a, b) =>
        {
            var cmp = a.X.CompareTo(b.X);
            return cmp != 0 ? cmp : a.Y.CompareTo(b.Y);
        });

        var unique = new List<(double X, double Y)>(sorted.Count);
        foreach (var pt in sorted)
        {
            if (unique.Count == 0 || unique[^1] != pt)
            {
                unique.Add(pt);
            }
        }

        if (unique.Count == 1)
        {
            return new RotatedRect((float)unique[0].X, (float)unique[0].Y, 0f, 0f, 0f);
        }

        var hull = new List<(double X, double Y)>(unique.Count * 2);
        foreach (var q in unique)
        {
            while (hull.Count >= 2 && Cross(hull[^2], hull[^1], q) <= 0.0)
            {
                hull.RemoveAt(hull.Count - 1);
            }

            hull.Add(q);
        }

        var lower = hull.Count + 1;
        for (var i = unique.Count - 2; i >= 0; i--)
        {
            var q = unique[i];
            while (hull.Count >= lower && Cross(hull[^2], hull[^1], q) <= 0.0)
            {
                hull.RemoveAt(hull.Count - 1);
            }

            hull.Add(q);
        }

        hull.RemoveAt(hull.Count - 1);

        var bestArea = double.PositiveInfinity;
        var best = new RotatedRect((float)unique[0].X, (float)unique[0].Y, 0f, 0f, 0f);

        for (var i = 0; i < hull.Count; i++)
        {
            var a = hull[i];
            var b = hull[(i + 1) % hull.Count];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var len = Math.Sqrt((dx * dx) + (dy * dy));
            if (len == 0.0)
            {
                continue;
            }

            var ux = dx / len;
            var uy = dy / len;
            var vx = -uy;
            var vy = ux;
            var u0 = double.PositiveInfinity;
            var u1 = double.NegativeInfinity;
            var v0 = double.PositiveInfinity;
            var v1 = double.NegativeInfinity;

            for (var j = 0; j < hull.Count; j++)
            {
                var q = hull[j];
                var pu = (q.X * ux) + (q.Y * uy);
                var pv = (q.X * vx) + (q.Y * vy);
                if (pu < u0)
                {
                    u0 = pu;
                }

                if (pu > u1)
                {
                    u1 = pu;
                }

                if (pv < v0)
                {
                    v0 = pv;
                }

                if (pv > v1)
                {
                    v1 = pv;
                }
            }

            var area = (u1 - u0) * (v1 - v0);
            if (area < bestArea)
            {
                bestArea = area;
                var cu = (u0 + u1) * 0.5;
                var cv = (v0 + v1) * 0.5;
                best = new RotatedRect(
                    (float)((cu * ux) + (cv * vx)),
                    (float)((cu * uy) + (cv * vy)),
                    (float)(u1 - u0),
                    (float)(v1 - v0),
                    (float)(Math.Atan2(uy, ux) * (180.0 / Math.PI)));
            }
        }

        return best;
    }

    /// <summary>
    /// Computes the four corner vertices of a <see cref="RotatedRect"/> (matching <c>cv2.boxPoints</c>).
    /// </summary>
    /// <param name="rect">Rotated rectangle.</param>
    /// <returns>Array of four (X, Y) corners.</returns>
    public static (float X, float Y)[] BoxPoints(RotatedRect rect)
    {
        var rad = rect.AngleDegrees * (Math.PI / 180.0);
        var b = (float)(Math.Cos(rad) * 0.5);
        var c = (float)(Math.Sin(rad) * 0.5);
        var p0 = (rect.CenterX - (c * rect.Height) - (b * rect.Width), rect.CenterY + (b * rect.Height) - (c * rect.Width));
        var p1 = (rect.CenterX + (c * rect.Height) - (b * rect.Width), rect.CenterY - (b * rect.Height) - (c * rect.Width));
        var p2 = ((2.0f * rect.CenterX) - p0.Item1, (2.0f * rect.CenterY) - p0.Item2);
        var p3 = ((2.0f * rect.CenterX) - p1.Item1, (2.0f * rect.CenterY) - p1.Item2);
        return [p0, p1, p2, p3];
    }

    /// <summary>
    /// Round half to even (matching OpenCV <c>cvRound</c>).
    /// </summary>
    internal static long CvRound(double v) => (long)Math.Round(v, MidpointRounding.ToEven);

    private static int SatShort(float v) => (int)Math.Clamp(CvRound(v), short.MinValue, short.MaxValue);

    private static (int SrcIndex, int A0, int A1)[] BuildLinearTaps(int src, int dst, bool areaUpscale)
    {
        var invScale = (double)dst / src;
        var scale = 1.0 / invScale;
        var taps = new (int, int, int)[dst];

        for (var d = 0; d < dst; d++)
        {
            long sx;
            float f;
            if (areaUpscale)
            {
                sx = (long)Math.Floor(d * scale);
                f = (float)((d + 1) - ((sx + 1) * invScale));
                f = f <= 0.0f ? 0.0f : f - MathF.Floor(f);
            }
            else
            {
                var fx = (float)(((d + 0.5) * scale) - 0.5);
                var fl = MathF.Floor(fx);
                sx = (long)fl;
                f = fx - fl;
            }

            if (sx < 0)
            {
                sx = 0;
                f = 0.0f;
            }

            if (sx >= src - 1)
            {
                sx = src - 1;
                f = 0.0f;
            }

            var a0 = SatShort((1.0f - f) * ResizeOne);
            var a1 = SatShort(f * ResizeOne);
            taps[d] = ((int)sx, a0, a1);
        }

        return taps;
    }

    private static OcriaPixelBuffer ResizeLinearTaps(OcriaPixelBuffer image, int targetWidth, int targetHeight, bool areaUpscale)
    {
        var xt = BuildLinearTaps(image.Width, targetWidth, areaUpscale);
        var yt = BuildLinearTaps(image.Height, targetHeight, areaUpscale);
        var ch = image.Channels;

        var rows = new int[image.Height][];
        for (var y = 0; y < image.Height; y++)
        {
            var r = new int[targetWidth * ch];
            for (var dx = 0; dx < targetWidth; dx++)
            {
                var (sx, a0, a1) = xt[dx];
                for (var c = 0; c < ch; c++)
                {
                    int s0 = image.At(sx, y, c);
                    r[(dx * ch) + c] = sx + 1 < image.Width
                        ? (s0 * a0) + (image.At(sx + 1, y, c) * a1)
                        : s0 * ResizeOne;
                }
            }

            rows[y] = r;
        }

        var outData = new byte[targetWidth * targetHeight * ch];
        for (var dy = 0; dy < targetHeight; dy++)
        {
            var (sy, b0, b1) = yt[dy];
            var r0 = rows[sy];
            var r1 = rows[Math.Min(sy + 1, image.Height - 1)];
            var outBase = dy * targetWidth * ch;
            for (var i = 0; i < targetWidth * ch; i++)
            {
                var v = (((long)r0[i] * b0) + ((long)r1[i] * b1) + (1L << 21)) >> 22;
                outData[outBase + i] = (byte)Math.Clamp(v, 0, 255);
            }
        }

        return new OcriaPixelBuffer(targetWidth, targetHeight, ch, outData);
    }

    private static List<(int SrcIndex, float Weight)>[] BuildAreaTab(int src, int dst, double scale)
    {
        var tabs = new List<(int, float)>[dst];
        for (var d = 0; d < dst; d++)
        {
            var fsx1 = d * scale;
            var fsx2 = fsx1 + scale;
            var cell = Math.Min(scale, src - fsx1);
            var sx2 = Math.Min((long)Math.Floor(fsx2), src - 1);
            var sx1 = Math.Min((long)Math.Ceiling(fsx1), sx2);
            var list = new List<(int, float)>();

            if (sx1 - fsx1 > 1e-3)
            {
                list.Add(((int)(sx1 - 1), (float)((sx1 - fsx1) / cell)));
            }

            for (var sx = sx1; sx < sx2; sx++)
            {
                list.Add(((int)sx, (float)(1.0 / cell)));
            }

            if (fsx2 - sx2 > 1e-3)
            {
                list.Add(((int)sx2, (float)(Math.Min(Math.Min(fsx2 - sx2, 1.0), cell) / cell)));
            }

            tabs[d] = list;
        }

        return tabs;
    }

    private static double[] Invert3x3(double[] m)
    {
        var det = (m[0] * ((m[4] * m[8]) - (m[5] * m[7])))
                  - (m[1] * ((m[3] * m[8]) - (m[5] * m[6])))
                  + (m[2] * ((m[3] * m[7]) - (m[4] * m[6])));
        if (det == 0.0)
        {
            return new double[9];
        }

        var d = 1.0 / det;
        return
        [
            ((m[4] * m[8]) - (m[5] * m[7])) * d,
            ((m[2] * m[7]) - (m[1] * m[8])) * d,
            ((m[1] * m[5]) - (m[2] * m[4])) * d,
            ((m[5] * m[6]) - (m[3] * m[8])) * d,
            ((m[0] * m[8]) - (m[2] * m[6])) * d,
            ((m[2] * m[3]) - (m[0] * m[5])) * d,
            ((m[3] * m[7]) - (m[4] * m[6])) * d,
            ((m[1] * m[6]) - (m[0] * m[7])) * d,
            ((m[0] * m[4]) - (m[1] * m[3])) * d
        ];
    }

    private static float[] CubicCoeffs(float x)
    {
        const float a = -0.75f;
        var c0 = (((((a * (x + 1.0f)) - (5.0f * a)) * (x + 1.0f)) + (8.0f * a)) * (x + 1.0f)) - (4.0f * a);
        var c1 = (((((a + 2.0f) * x) - (a + 3.0f)) * x) * x) + 1.0f;
        var c2 = (((((a + 2.0f) * (1.0f - x)) - (a + 3.0f)) * (1.0f - x)) * (1.0f - x)) + 1.0f;
        return [c0, c1, c2, 1.0f - c0 - c1 - c2];
    }

    private static int[][] BuildBicubicTable()
    {
        var oneD = new float[InterTab][];
        for (var i = 0; i < InterTab; i++)
        {
            oneD[i] = CubicCoeffs((float)i / InterTab);
        }

        var tab = new int[InterTab * InterTab][];
        var idx = 0;
        for (var iy = 0; iy < InterTab; iy++)
        {
            for (var ix = 0; ix < InterTab; ix++)
            {
                var vy = oneD[iy];
                var vx = oneD[ix];
                var t = new int[16];
                var isum = 0;
                for (var i = 0; i < 4; i++)
                {
                    for (var j = 0; j < 4; j++)
                    {
                        var val = SatShort(vy[i] * vx[j] * RemapScale);
                        t[(i * 4) + j] = val;
                        isum += val;
                    }
                }

                if (isum != RemapScale)
                {
                    var diff = isum - RemapScale;
                    var minIdx = 10;
                    var maxIdx = 10;
                    for (var k1 = 2; k1 < 4; k1++)
                    {
                        for (var k2 = 2; k2 < 4; k2++)
                        {
                            var pos = (k1 * 4) + k2;
                            if (t[pos] < t[minIdx])
                            {
                                minIdx = pos;
                            }
                            else if (t[pos] > t[maxIdx])
                            {
                                maxIdx = pos;
                            }
                        }
                    }

                    if (diff < 0)
                    {
                        t[maxIdx] -= diff;
                    }
                    else
                    {
                        t[minIdx] -= diff;
                    }
                }

                tab[idx++] = t;
            }
        }

        return tab;
    }

    private static double Cross((double X, double Y) o, (double X, double Y) a, (double X, double Y) b) =>
        ((a.X - o.X) * (b.Y - o.Y)) - ((a.Y - o.Y) * (b.X - o.X));
}
