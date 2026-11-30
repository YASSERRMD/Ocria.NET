namespace Ocria.NET.Onnx.Imaging;

/// <summary>
/// Represents an 8-bit interleaved image buffer (1 channel = grayscale, 3 channels = RGB) used by OCRia ONNX stages.
/// </summary>
public sealed class OcriaPixelBuffer
{
    /// <summary>
    /// Initializes a new <see cref="OcriaPixelBuffer"/>.
    /// </summary>
    /// <param name="width">Width in pixels (must be positive).</param>
    /// <param name="height">Height in pixels (must be positive).</param>
    /// <param name="channels">Number of channels (1 for grayscale or 3 for RGB).</param>
    /// <param name="data">Interleaved pixel data of length <c>width * height * channels</c>.</param>
    public OcriaPixelBuffer(int width, int height, int channels, byte[] data)
    {
        if (width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "Width must be positive.");
        }

        if (height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "Height must be positive.");
        }

        if (channels is not (1 or 3))
        {
            throw new ArgumentOutOfRangeException(nameof(channels), channels, "Channels must be 1 (grayscale) or 3 (RGB).");
        }

        ArgumentNullException.ThrowIfNull(data);
        var expected = checked((long)width * height * channels);
        if (data.Length != expected)
        {
            throw new ArgumentException($"Buffer length {data.Length} does not match {expected}.", nameof(data));
        }

        Width = width;
        Height = height;
        Channels = channels;
        Data = data;
    }

    /// <summary>
    /// Gets the image width in pixels.
    /// </summary>
    public int Width { get; }

    /// <summary>
    /// Gets the image height in pixels.
    /// </summary>
    public int Height { get; }

    /// <summary>
    /// Gets the number of interleaved channels (1 or 3).
    /// </summary>
    public int Channels { get; }

    /// <summary>
    /// Gets the underlying tightly packed pixel array.
    /// </summary>
    public byte[] Data { get; }

    /// <summary>
    /// Reads the byte value at pixel (<paramref name="x"/>, <paramref name="y"/>) and channel <paramref name="channel"/>.
    /// </summary>
    /// <param name="x">Horizontal pixel coordinate.</param>
    /// <param name="y">Vertical pixel coordinate.</param>
    /// <param name="channel">Channel index.</param>
    /// <returns>The 8-bit sample value.</returns>
    public byte At(int x, int y, int channel) => Data[(((y * Width) + x) * Channels) + channel];
}
