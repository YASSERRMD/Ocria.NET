using SkiaSharp;

namespace Ocria.NET.Documents;

/// <summary>
/// Decodes PNG, JPEG, WebP, TIFF, and BMP images into white-composited RGB24 <see cref="RasterImage"/> buffers
/// while enforcing pixel ceilings prior to pixel allocation.
/// </summary>
public static class SkiaImageDecoder
{
    /// <summary>
    /// Decodes an encoded image payload into an RGB24 <see cref="RasterImage"/>.
    /// </summary>
    /// <param name="encodedBytes">Encoded image bytes.</param>
    /// <param name="maxImagePixels">Strict maximum allowed pixel count (<c>width * height</c>).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The decoded <see cref="RasterImage"/>.</returns>
    public static RasterImage Decode(
        ReadOnlyMemory<byte> encodedBytes,
        long maxImagePixels,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (maxImagePixels <= 0)
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "MaxImagePixels must be greater than zero.");
        }

        if (encodedBytes.IsEmpty)
        {
            throw new OcriaException(OcriaErrorCode.CorruptDocument, "Image payload is empty.");
        }

        using var skData = SKData.CreateCopy(encodedBytes.Span);
        using var codec = SKCodec.Create(skData);
        if (codec is null)
        {
            throw new OcriaException(OcriaErrorCode.CorruptDocument, "Failed to decode image header; input may be corrupt or unsupported.");
        }

        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0)
        {
            throw new OcriaException(OcriaErrorCode.CorruptDocument, "Image header declares non-positive dimensions.");
        }

        var pixelCount = (long)info.Width * info.Height;
        if (pixelCount > maxImagePixels)
        {
            throw new OcriaException(
                OcriaErrorCode.InputLimitExceeded,
                $"Image pixel count ({info.Width}x{info.Height} = {pixelCount}) exceeds MaxImagePixels ({maxImagePixels}).");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var rgbaInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var decoded = new SKBitmap(rgbaInfo);
        var result = codec.GetPixels(rgbaInfo, decoded.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            throw new OcriaException(OcriaErrorCode.CorruptDocument, $"Image pixel decoding failed ({result}).");
        }

        if (result == SKCodecResult.IncompleteInput)
        {
            throw new OcriaException(OcriaErrorCode.CorruptDocument, "Image stream is truncated or incomplete.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        using var oriented = ApplyEncodedOrigin(decoded, codec.EncodedOrigin);
        return FromBitmap(oriented);
    }

    internal static RasterImage FromBitmap(SKBitmap bitmap, double? dpiX = null, double? dpiY = null)
    {
        ArgumentNullException.ThrowIfNull(bitmap);

        var width = bitmap.Width;
        var height = bitmap.Height;
        if (width <= 0 || height <= 0)
        {
            throw new OcriaException(OcriaErrorCode.CorruptDocument, "Decoded bitmap has non-positive dimensions.");
        }

        SKBitmap? converted = null;
        try
        {
            var source = bitmap;
            if (bitmap.ColorType != SKColorType.Rgba8888 || bitmap.AlphaType == SKAlphaType.Premul)
            {
                converted = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
                using var canvas = new SKCanvas(converted);
                canvas.Clear(SKColors.White);
                using var skImage = SKImage.FromBitmap(bitmap);
                canvas.DrawImage(skImage, 0, 0, SKSamplingOptions.Default);
                source = converted;
            }

            var rgb = new byte[checked(width * height * 3)];
            var srcSpan = source.GetPixelSpan();
            var rowBytes = source.RowBytes;

            for (var y = 0; y < height; y++)
            {
                var rowOffset = y * rowBytes;
                var dstRow = y * width * 3;
                for (var x = 0; x < width; x++)
                {
                    var s = rowOffset + (x * 4);
                    var r = srcSpan[s];
                    var g = srcSpan[s + 1];
                    var b = srcSpan[s + 2];
                    var a = srcSpan[s + 3];

                    if (a < 255)
                    {
                        var inv = 255 - a;
                        r = (byte)(((r * a) + (255 * inv) + 127) / 255);
                        g = (byte)(((g * a) + (255 * inv) + 127) / 255);
                        b = (byte)(((b * a) + (255 * inv) + 127) / 255);
                    }

                    var d = dstRow + (x * 3);
                    rgb[d] = r;
                    rgb[d + 1] = g;
                    rgb[d + 2] = b;
                }
            }

            return new RasterImage(width, height, rgb, rotationDegrees: 0, dpiX: dpiX, dpiY: dpiY);
        }
        finally
        {
            converted?.Dispose();
        }
    }

    private static SKBitmap ApplyEncodedOrigin(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
        {
            return bitmap.Copy();
        }

        var swap = origin is SKEncodedOrigin.LeftTop
            or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom
            or SKEncodedOrigin.LeftBottom;

        var targetWidth = swap ? bitmap.Height : bitmap.Width;
        var targetHeight = swap ? bitmap.Width : bitmap.Height;

        var oriented = new SKBitmap(new SKImageInfo(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        using var canvas = new SKCanvas(oriented);
        canvas.Clear(SKColors.White);

        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Scale(-1, 1, targetWidth / 2f, 0);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, targetWidth / 2f, targetHeight / 2f);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Scale(1, -1, 0, targetHeight / 2f);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.Translate(targetWidth, 0);
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1, 0, bitmap.Height / 2f);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(targetWidth, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.Translate(0, targetHeight);
                canvas.RotateDegrees(270);
                canvas.Scale(1, -1, 0, bitmap.Height / 2f);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, targetHeight);
                canvas.RotateDegrees(270);
                break;
        }

        using var skImage = SKImage.FromBitmap(bitmap);
        canvas.DrawImage(skImage, 0, 0, SKSamplingOptions.Default);
        return oriented;
    }
}
